using System.Globalization;
using System.Security.Claims;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Opdsy.Server.Auth.Audit;
using Opdsy.Server.Auth.Credentials;
using Opdsy.Server.Auth.Http;
using Opdsy.Server.Auth.Sessions;
using Opdsy.Server.Auth.Users;
using Opdsy.Server.Auth.WebLibrary;
using Opdsy.Server.Data;
using Opdsy.Server.Data.Entities;

namespace Opdsy.Server.Auth.Endpoints;

public sealed record SessionRequest(string? UserName, string? Password, bool RememberMe = false);

public sealed record SessionStatus(bool Authenticated, string? UserName, string? Role, bool SetupRequired, bool WebLibrary, string? DisplayName = null, string? Avatar = null);

public sealed record AntiforgeryTokenResponse(string Token, string HeaderName);

internal static class SessionEndpoints
{
    public const string SignInRefused = "The user name or password is incorrect, or the account cannot sign in to the web interface.";
    public const string WebLibraryDisabled = "The web library is turned off on this server. Use an OPDS reading app to read, or ask an administrator.";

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

    private static async Task<IResult> StatusAsync(HttpContext context, ISetupService setup, WebLibraryState webLibrary, OpdsyDbContext db, CancellationToken ct)
    {
        context.Response.Headers.CacheControl = "no-store";
        var user = context.User;
        var role = user.Identity?.IsAuthenticated != true || user.FindFirstValue(AuthConstants.CredentialClaim) != "session"
            ? null
            : user.IsInRole(AuthConstants.AdminRole) ? AuthConstants.AdminRole : AuthConstants.ReaderRole;
        var profile = role is null ? null : await ProfileAsync(user, db, ct);
        return TypedResults.Ok(new SessionStatus(
            role is not null,
            role is null ? null : user.Identity!.Name,
            role,
            await setup.IsSetupRequiredAsync(ct),
            await webLibrary.IsEnabledAsync(ct),
            profile?.DisplayName,
            profile?.Avatar));
    }

    private static async Task<IResult> SignInAsync(SessionRequest? request, HttpContext context, CredentialVerifier verifier, LoginThrottle throttle, IAuditLog audit, WebLibraryState webLibrary, TransportPolicy transport, CancellationToken ct)
    {
        var userName = request?.UserName?.Trim() ?? string.Empty;
        var password = request?.Password ?? string.Empty;
        var address = context.Connection.RemoteIpAddress?.ToString();
        if (userName.Length == 0)
        {
            return TypedResults.Problem("A user name is required.", statusCode: StatusCodes.Status400BadRequest, title: "Bad request");
        }

        if (throttle.RetryAfter(userName, address) is { } retryAfter)
        {
            await AuthProblems.TooManyRequestsAsync(context, retryAfter, "Too many failed sign-in attempts. Try again later.");
            return TypedResults.Empty;
        }

        var result = await verifier.VerifyAsync(userName, password, transport.AllowsPasswordless(context), ct);
        if (!result.Succeeded || result.AppPasswordId is not null || result.User is null)
        {
            await RefuseAsync(result, userName, address, throttle, audit, ct);
            return TypedResults.Problem(SignInRefused, statusCode: StatusCodes.Status401Unauthorized, title: "Sign-in failed");
        }

        throttle.RecordSuccess(userName, address);
        return await StartAsync(context, result.User, request?.RememberMe == true, address, audit, webLibrary, ct);
    }

    private static async Task<IResult> StartAsync(HttpContext context, User user, bool remember, string? address, IAuditLog audit, WebLibraryState webLibrary, CancellationToken ct)
    {
        var actor = new AuditActor(user.Id, user.UserName, address);
        var enabled = await webLibrary.IsEnabledAsync(ct);
        if (!user.IsAdmin && !enabled)
        {
            await audit.WriteAsync(new AuditEntry(AuditEventTypes.SessionRefused, actor, "The web library is turned off."), ct);
            return TypedResults.Problem(WebLibraryDisabled, statusCode: StatusCodes.Status403Forbidden, title: "Web library turned off");
        }

        var role = user.IsAdmin ? AuthConstants.AdminRole : AuthConstants.ReaderRole;
        await context.SignInAsync(AuthConstants.CookieScheme, Principal(user, role), CookieSessionConfiguration.Properties(remember));
        await audit.WriteAsync(new AuditEntry(AuditEventTypes.SessionStarted, actor), ct);
        context.Response.Headers.CacheControl = "no-store";
        return TypedResults.Ok(new SessionStatus(true, user.UserName, role, false, enabled, user.DisplayName, user.Avatar));
    }

    private sealed record Profile(string? DisplayName, string? Avatar);

    private static async Task<Profile?> ProfileAsync(ClaimsPrincipal user, OpdsyDbContext db, CancellationToken ct) =>
        int.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), NumberStyles.Integer, CultureInfo.InvariantCulture, out var id)
            ? await db.Users.Where(u => u.Id == id).Select(u => new Profile(u.DisplayName, u.Avatar)).FirstOrDefaultAsync(ct)
            : null;

    private static async Task RefuseAsync(CredentialResult result, string userName, string? address, LoginThrottle throttle, IAuditLog audit, CancellationToken ct)
    {
        var locked = throttle.RecordFailure(userName, address);
        var actor = new AuditActor(result.User?.Id, result.User?.UserName, address);
        var reason = result.Succeeded ? "An app password was used." : result.Failure.ToString();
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

    private static ClaimsPrincipal Principal(User user, string role) => new(new ClaimsIdentity(
        [
            new Claim(ClaimTypes.NameIdentifier, user.Id.ToString(CultureInfo.InvariantCulture)),
            new Claim(ClaimTypes.Name, user.UserName),
            new Claim(ClaimTypes.Role, role),
            new Claim(AuthConstants.CredentialClaim, "session"),
            new Claim(AuthConstants.StampClaim, SessionStamp.For(user.PasswordHash)),
        ],
        AuthConstants.CookieScheme,
        ClaimTypes.Name,
        ClaimTypes.Role));
}
