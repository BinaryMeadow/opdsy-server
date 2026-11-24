using System.Globalization;
using System.Security.Claims;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Opdsy.Server.Auth.Http;
using Opdsy.Server.Auth.WebLibrary;
using Opdsy.Server.Data;

namespace Opdsy.Server.Auth.Sessions;

internal static class CookieSessionConfiguration
{
    public static readonly TimeSpan SessionLifetime = TimeSpan.FromHours(8);

    public static readonly TimeSpan RememberedLifetime = TimeSpan.FromDays(30);

    public static AuthenticationProperties Properties(bool remember) =>
        remember
            ? new AuthenticationProperties { IsPersistent = true, ExpiresUtc = DateTimeOffset.UtcNow.Add(RememberedLifetime) }
            : new AuthenticationProperties { IsPersistent = false };

    public static void ConfigureCookie(CookieAuthenticationOptions options)
    {
        options.Cookie.Name = AuthConstants.SessionCookieName;
        options.Cookie.HttpOnly = true;
        options.Cookie.SameSite = SameSiteMode.Strict;
        options.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
        options.Cookie.Path = "/";
        options.ExpireTimeSpan = SessionLifetime;
        options.SlidingExpiration = true;
        options.Events.OnRedirectToLogin = context =>
            AuthProblems.WriteAsync(context.HttpContext, StatusCodes.Status401Unauthorized, "Sign-in required", "Sign in to continue.");
        options.Events.OnRedirectToAccessDenied = context =>
            AuthProblems.WriteAsync(context.HttpContext, StatusCodes.Status403Forbidden, "Forbidden", "You do not have access to this resource.");
        options.Events.OnValidatePrincipal = ValidateAsync;
    }

    public static void ConfigureAntiforgery(AntiforgeryOptions options)
    {
        options.HeaderName = AuthConstants.AntiforgeryHeaderName;
        options.Cookie.Name = AuthConstants.AntiforgeryCookieName;
        options.Cookie.HttpOnly = true;
        options.Cookie.SameSite = SameSiteMode.Strict;
        options.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
        options.Cookie.Path = "/";
        options.SuppressXFrameOptionsHeader = true;
    }

    public static string SelectScheme(HttpContext context) =>
        context.Request.Headers.Authorization.Count == 0 && UsesSession(context.Request.Path)
            ? AuthConstants.CookieScheme
            : AuthConstants.Scheme;

    private static bool UsesSession(PathString path) =>
        path.StartsWithSegments(AuthConstants.ApiPrefix, StringComparison.OrdinalIgnoreCase)
        || path.StartsWithSegments(AuthConstants.OpenApiPrefix, StringComparison.OrdinalIgnoreCase)
        || path.StartsWithSegments(AuthConstants.ApiReferencePrefix, StringComparison.OrdinalIgnoreCase);

    private static async Task ValidateAsync(CookieValidatePrincipalContext context)
    {
        var principal = context.Principal;
        var id = int.TryParse(principal?.FindFirstValue(ClaimTypes.NameIdentifier), NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed) ? parsed : 0;
        var stamp = principal?.FindFirstValue(AuthConstants.StampClaim);
        var db = context.HttpContext.RequestServices.GetRequiredService<OpdsyDbContext>();
        var user = id == 0 ? null : await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == id, context.HttpContext.RequestAborted);
        var claimsAdmin = principal?.IsInRole(AuthConstants.AdminRole) == true;
        var valid = user is not null
            && !user.IsDisabled
            && stamp == SessionStamp.For(user.PasswordHash)
            && claimsAdmin == user.IsAdmin
            && (user.IsAdmin || await context.HttpContext.RequestServices.GetRequiredService<WebLibraryState>().IsEnabledAsync(context.HttpContext.RequestAborted));
        if (!valid)
        {
            context.RejectPrincipal();
            await context.HttpContext.SignOutAsync(AuthConstants.CookieScheme);
        }
    }
}
