using System.Buffers;
using System.Collections.Concurrent;
using System.Globalization;
using System.Security.Claims;
using System.Text;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Opdsy.Server.Auth.Audit;
using Opdsy.Server.Auth.Credentials;
using Opdsy.Server.Auth.Users;
using Opdsy.Server.Data.Entities;

namespace Opdsy.Server.Auth.Http;

internal sealed record LockoutFeature(TimeSpan RetryAfter);

internal sealed class SuccessfulSignInTracker(TimeProvider time)
{
    public static readonly TimeSpan Interval = TimeSpan.FromHours(1);
    private const int Capacity = 4096;
    private readonly ConcurrentDictionary<string, DateTimeOffset> recorded = new(StringComparer.Ordinal);

    public bool ShouldRecord(int userId, int? appPasswordId, string? address)
    {
        var now = time.GetUtcNow();
        var key = string.Create(CultureInfo.InvariantCulture, $"{userId}|{appPasswordId}|{address}");
        if (recorded.TryGetValue(key, out var last) && now - last < Interval)
        {
            return false;
        }

        if (recorded.Count >= Capacity)
        {
            recorded.Clear();
        }

        recorded[key] = now;
        return true;
    }
}

internal sealed class BasicAuthenticationHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory loggerFactory,
    UrlEncoder encoder,
    CredentialVerifier verifier,
    LoginThrottle throttle,
    SuccessfulSignInTracker signIns,
    IAuditLog audit,
    AuthenticationDocumentWriter document,
    TransportPolicy transport) : AuthenticationHandler<AuthenticationSchemeOptions>(options, loggerFactory, encoder)
{
    private const string Prefix = "Basic ";
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);

    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        string? header = Request.Headers.Authorization;
        if (string.IsNullOrEmpty(header) || !header.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase))
        {
            return AuthenticateResult.NoResult();
        }

        if (!TryDecode(header.AsSpan(Prefix.Length).Trim(), out var userName, out var password))
        {
            return AuthenticateResult.Fail("Malformed Basic credentials.");
        }

        var address = Context.Connection.RemoteIpAddress?.ToString();
        if (throttle.AddressRetryAfter(address) is { } addressRetry)
        {
            return Locked(addressRetry);
        }

        var accountRetry = throttle.AccountRetryAfter(userName, address);
        if (accountRetry is { } blocked && !AppPasswordService.LooksLikeAppPassword(password))
        {
            return Locked(blocked);
        }

        var result = await verifier.VerifyAsync(userName, password, transport.AllowsPasswordless(Context), Context.RequestAborted);
        if (accountRetry is { } retry && (!result.Succeeded || result.AppPasswordId is null))
        {
            if (!result.Succeeded)
            {
                await FailAsync(result, userName, address);
            }

            return Locked(retry);
        }

        return result.Succeeded
            ? await SucceedAsync(result, userName, address)
            : await FailAsync(result, userName, address);
    }

    private AuthenticateResult Locked(TimeSpan retryAfter)
    {
        Context.Features.Set(new LockoutFeature(retryAfter));
        return AuthenticateResult.Fail("Too many failed attempts.");
    }

    private async Task<AuthenticateResult> SucceedAsync(CredentialResult result, string userName, string? address)
    {
        var user = result.User!;
        if (result.AppPasswordId is null)
        {
            throttle.RecordSuccess(userName, address);
        }

        if (signIns.ShouldRecord(user.Id, result.AppPasswordId, address))
        {
            var detail = result.AppPasswordId is { } id ? $"App password {id}." : SignInDetail(user);
            await audit.WriteAsync(new AuditEntry(AuditEventTypes.AuthenticationSucceeded, new AuditActor(user.Id, user.UserName, address), detail), Context.RequestAborted);
        }

        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, user.Id.ToString(CultureInfo.InvariantCulture)),
            new(ClaimTypes.Name, user.UserName),
            new(ClaimTypes.Role, user.IsAdmin ? AuthConstants.AdminRole : AuthConstants.ReaderRole),
            new(AuthConstants.CredentialClaim, result.AppPasswordId is { } appId ? appId.ToString(CultureInfo.InvariantCulture) : "password"),
        };
        var principal = new ClaimsPrincipal(new ClaimsIdentity(claims, Scheme.Name));
        return AuthenticateResult.Success(new AuthenticationTicket(principal, Scheme.Name));
    }

    private static string SignInDetail(User user) =>
        CredentialRules.IsPasswordless(user) ? "No password, from the local network." : "Password.";

    private async Task<AuthenticateResult> FailAsync(CredentialResult result, string userName, string? address)
    {
        var locked = throttle.RecordFailure(userName, address);
        var actor = new AuditActor(result.User?.Id, result.User?.UserName, address);
        var reason = result.Failure switch
        {
            CredentialFailure.UnknownUser => "Unknown user.",
            CredentialFailure.Disabled => "Account disabled.",
            _ => "Wrong password.",
        };
        await audit.WriteAsync(new AuditEntry(AuditEventTypes.AuthenticationFailed, actor, reason), Context.RequestAborted);
        if (locked)
        {
            await audit.WriteAsync(new AuditEntry(AuditEventTypes.AuthenticationLockedOut, actor, "Failure limit reached for the account or address."), Context.RequestAborted);
        }

        return AuthenticateResult.Fail("Invalid credentials.");
    }

    protected override Task HandleChallengeAsync(AuthenticationProperties properties)
    {
        if (Context.Features.Get<LockoutFeature>() is { } lockout)
        {
            return AuthProblems.TooManyRequestsAsync(Context, lockout.RetryAfter, "Too many failed sign-in attempts. Try again later.");
        }

        return transport.IsAcceptable(Context) ? document.WriteChallengeAsync(Context) : AuthProblems.HttpsRequiredAsync(Context);
    }

    protected override Task HandleForbiddenAsync(AuthenticationProperties properties) =>
        AuthProblems.WriteAsync(Context, StatusCodes.Status403Forbidden, "Forbidden", "You do not have access to this resource.");

    internal static bool TryDecode(ReadOnlySpan<char> encoded, out string userName, out string password)
    {
        userName = string.Empty;
        password = string.Empty;
        if (encoded.IsEmpty || encoded.Length > 4096)
        {
            return false;
        }

        var buffer = ArrayPool<byte>.Shared.Rent(encoded.Length);
        try
        {
            if (!Convert.TryFromBase64Chars(encoded, buffer, out var written))
            {
                return false;
            }

            string decoded;
            try
            {
                decoded = StrictUtf8.GetString(buffer, 0, written);
            }
            catch (DecoderFallbackException)
            {
                return false;
            }

            var separator = decoded.IndexOf(':', StringComparison.Ordinal);
            if (separator <= 0)
            {
                return false;
            }

            userName = decoded[..separator];
            password = decoded[(separator + 1)..];
            return true;
        }
        finally
        {
            Array.Clear(buffer);
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }
}
