using System.Security.Claims;
using Microsoft.AspNetCore.Http;

namespace Opdsy.Server.Auth.Users;

public enum ServiceErrorKind
{
    Invalid,
    NotFound,
    Conflict,
}

public sealed record ServiceError(ServiceErrorKind Kind, string Message);

public sealed record ServiceResult<T>(T? Value, ServiceError? Error)
{
    public bool Succeeded => Error is null;
}

public static class ServiceResult
{
    public static ServiceResult<T> Ok<T>(T value) => new(value, null);

    public static ServiceResult<T> Invalid<T>(string message) => new(default, new ServiceError(ServiceErrorKind.Invalid, message));

    public static ServiceResult<T> NotFound<T>(string message) => new(default, new ServiceError(ServiceErrorKind.NotFound, message));

    public static ServiceResult<T> Conflict<T>(string message) => new(default, new ServiceError(ServiceErrorKind.Conflict, message));
}

public sealed record AuditActor(int? UserId, string? UserName, string? RemoteAddress)
{
    public static AuditActor System { get; } = new(null, null, null);

    public static AuditActor From(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var user = context.User;
        var id = int.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out var parsed) ? parsed : (int?)null;
        return new AuditActor(id, id is null ? null : user.Identity?.Name, context.Connection.RemoteIpAddress?.ToString());
    }
}

public sealed record UserSummary(int Id, string UserName, string Role, bool IsDisabled, DateTimeOffset CreatedAt, bool LimitedLibraryAccess, string? DisplayName = null, bool HasPassword = true, string? Avatar = null);

public sealed record AppPasswordSummary(int Id, string Name, DateTimeOffset CreatedAt, DateTimeOffset? LastUsedAt, DateTimeOffset? RevokedAt);

public sealed record CreatedAppPassword(AppPasswordSummary AppPassword, string Password);

public sealed record LibraryAccessSummary(int LibraryId, string Name, bool Restricted, bool AllowAnonymous, IReadOnlyList<int> UserIds);

public sealed record UserLibraryAccessItem(int LibraryId, string Name, bool Restricted, bool AllowAnonymous, bool Granted, bool HasAccess);

public sealed record UserLibraryAccessSummary(int UserId, string UserName, bool IsAdmin, bool Limited, IReadOnlyList<UserLibraryAccessItem> Libraries);
