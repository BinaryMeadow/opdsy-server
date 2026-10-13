using System.Globalization;
using System.Security.Claims;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using Opdsy.Server.Auth.Audit;
using Opdsy.Server.Auth.Credentials;
using Opdsy.Server.Auth.Http;
using Opdsy.Server.Auth.Sessions;
using Opdsy.Server.Auth.Users;
using Opdsy.Server.Data.Entities;

namespace Opdsy.Server.Auth.Endpoints;

public sealed record SessionRequest(string? UserName, string? Password);

public sealed record SessionStatus(bool Authenticated, string? UserName, string? Role, bool SetupRequired);

public sealed record AntiforgeryTokenResponse(string Token, string HeaderName);

internal static class SessionEndpoints
{
    public const string SignInRefused = "The user name or password is incorrect, or the account cannot sign in to the admin interface.";

    public static void Map(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/api/antiforgery", Token).AllowAnonymous().WithMetadata(SecureTransportMetadata.Instance);
        var session = endpoints.MapGroup("/api/session").AllowAnonymous().RequireRateLimiting(RateLimitPolicies.Authentication);
        session.MapGet("/", StatusAsync);
        session.MapPost("/", SignInAsync).WithMetadata(SecureTransportMetadata.Instance);
        session.MapDelete("/", SignOutAsync);
    }

    private static Ok<AntiforgeryTokenResponse> Token(HttpContext context, IAntiforgery antiforgery)
    {
        var tokens = antiforgery.GetAndStoreTokens(context);
        context.Response.Headers.CacheControl = "no-store";
        return TypedResults.Ok(new AntiforgeryTokenResponse(tokens.RequestToken ?? string.Empty, AuthConstants.AntiforgeryHeaderName));
    }

    private static async Task<IResult> StatusAsync(HttpContext context, ISetupService setup, CancellationToken ct)
    {
        context.Response.Headers.CacheControl = "no-store";
        var user = context.User;
        var authenticated = user.Identity?.IsAuthenticated == true && user.IsInRole(AuthConstants.AdminRole);
        return TypedResults.Ok(new SessionStatus(
            authenticated,
            authenticated ? user.Identity!.Name : null,
            authenticated ? AuthConstants.AdminRole : null,
            await setup.IsSetupRequiredAsync(ct)));
    }

    private static async Task<IResult> SignInAsync(SessionRequest? request, HttpContext context, CredentialVerifier verifier, LoginThrottle throttle, IAuditLog audit, CancellationToken ct)
    {
        var userName = request?.UserName?.Trim() ?? string.Empty;
        var password = request?.Password ?? string.Empty;
        var address = context.Connection.RemoteIpAddress?.ToString();
        if (userName.Length == 0 || password.Length == 0)
        {
            return TypedResults.Problem("A user name and password are required.", statusCode: StatusCodes.Status400BadRequest, title: "Bad request");
        }

        if (throttle.RetryAfter(userName, address) is { } retryAfter)
        {
            await AuthProblems.TooManyRequestsAsync(context, retryAfter, "Too many failed sign-in attempts. Try again later.");
            return TypedResults.Empty;
        }

        var result = await verifier.VerifyAsync(userName, password, ct);
        if (!result.Succeeded || result.AppPasswordId is not null || result.User is not { IsAdmin: true })
        {
            await RefuseAsync(result, userName, address, throttle, audit, ct);
            return TypedResults.Problem(SignInRefused, statusCode: StatusCodes.Status401Unauthorized, title: "Sign-in failed");
        }

        throttle.RecordSuccess(userName);
        await context.SignInAsync(AuthConstants.CookieScheme, Principal(result.User), new AuthenticationProperties { IsPersistent = false });
        await audit.WriteAsync(new AuditEntry(AuditEventTypes.SessionStarted, new AuditActor(result.User.Id, result.User.UserName, address)), ct);
        context.Response.Headers.CacheControl = "no-store";
        return TypedResults.Ok(new SessionStatus(true, result.User.UserName, AuthConstants.AdminRole, false));
    }

    private static async Task RefuseAsync(CredentialResult result, string userName, string? address, LoginThrottle throttle, IAuditLog audit, CancellationToken ct)
    {
        var locked = throttle.RecordFailure(userName, address);
        var actor = new AuditActor(result.User?.Id, result.User?.UserName, address);
        var reason = result.Succeeded ? "Not an administrator or an app password was used." : result.Failure.ToString();
        await audit.WriteAsync(new AuditEntry(AuditEventTypes.SessionRefused, actor, reason), ct);
        if (locked)
        {
            await audit.WriteAsync(new AuditEntry(AuditEventTypes.AuthenticationLockedOut, actor, "Failure limit reached for the account or address."), ct);
        }
    }

    private static async Task<IResult> SignOutAsync(HttpContext context, IAuditLog audit, CancellationToken ct)
    {
        if (context.User.Identity?.IsAuthenticated == true)
        {
            await audit.WriteAsync(new AuditEntry(AuditEventTypes.SessionEnded, AuditActor.From(context)), ct);
        }

        await context.SignOutAsync(AuthConstants.CookieScheme);
        return TypedResults.NoContent();
    }

    private static ClaimsPrincipal Principal(User user) => new(new ClaimsIdentity(
        [
            new Claim(ClaimTypes.NameIdentifier, user.Id.ToString(CultureInfo.InvariantCulture)),
            new Claim(ClaimTypes.Name, user.UserName),
            new Claim(ClaimTypes.Role, AuthConstants.AdminRole),
            new Claim(AuthConstants.CredentialClaim, "session"),
            new Claim(AuthConstants.StampClaim, SessionStamp.For(user.PasswordHash)),
        ],
        AuthConstants.CookieScheme,
        ClaimTypes.Name,
        ClaimTypes.Role));
}
