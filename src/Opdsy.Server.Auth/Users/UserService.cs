using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Opdsy.Server.Auth.Audit;
using Opdsy.Server.Data;
using Opdsy.Server.Data.Entities;

namespace Opdsy.Server.Auth.Users;

public interface IUserService
{
    Task<IReadOnlyList<UserSummary>> ListAsync(CancellationToken cancellationToken);

    Task<ServiceResult<UserSummary>> CreateAsync(string? userName, string? password, string? role, AuditActor actor, CancellationToken cancellationToken);

    Task<ServiceResult<UserSummary>> UpdateAsync(int id, string? role, bool? disabled, string? displayName, AuditActor actor, CancellationToken cancellationToken);

    Task<ServiceResult<UserSummary>> SetPasswordAsync(int id, string? password, AuditActor actor, CancellationToken cancellationToken);

    Task<ServiceResult<UserSummary>> DeleteAsync(int id, AuditActor actor, CancellationToken cancellationToken);
}

internal sealed class UserService(OpdsyDbContext db, IPasswordHasher<User> hasher, TimeProvider time, IAuditLog audit) : IUserService
{
    public const string UserNotFound = "User not found.";
    public const string LastAdministrator = "At least one enabled administrator must remain.";

    public static UserSummary Summarise(User user) =>
        new(user.Id, user.UserName, user.IsAdmin ? AuthConstants.AdminRole : AuthConstants.ReaderRole, user.IsDisabled, user.CreatedAt, !user.IsAdmin && user.LimitedLibraryAccess, user.DisplayName);

    public async Task<IReadOnlyList<UserSummary>> ListAsync(CancellationToken cancellationToken)
    {
        var users = await db.Users.AsNoTracking().OrderBy(u => u.Id).ToListAsync(cancellationToken);
        return [.. users.Select(Summarise)];
    }

    public async Task<ServiceResult<UserSummary>> CreateAsync(
        string? userName,
        string? password,
        string? role,
        AuditActor actor,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(actor);
        var invalid = CredentialRules.ValidateUserName(userName) ?? CredentialRules.ValidatePassword(password);
        if (invalid is not null)
        {
            return ServiceResult.Invalid<UserSummary>(invalid);
        }

        var effectiveRole = string.IsNullOrEmpty(role) ? AuthConstants.ReaderRole : role;
        if (effectiveRole is not (AuthConstants.AdminRole or AuthConstants.ReaderRole))
        {
            return ServiceResult.Invalid<UserSummary>($"Role must be '{AuthConstants.AdminRole}' or '{AuthConstants.ReaderRole}'.");
        }

        var name = userName!.Trim();
        if (await db.Users.AnyAsync(u => u.UserName == name, cancellationToken))
        {
            return ServiceResult.Conflict<UserSummary>("A user with that name already exists.");
        }

        var user = new User
        {
            UserName = name,
            PasswordHash = string.Empty,
            IsAdmin = effectiveRole == AuthConstants.AdminRole,
            CreatedAt = time.GetUtcNow(),
        };
        user.PasswordHash = hasher.HashPassword(user, password!);
        db.Users.Add(user);
        await db.SaveChangesAsync(cancellationToken);
        await audit.WriteAsync(new AuditEntry(AuditEventTypes.UserCreated, actor, $"Created user {user.Id} '{user.UserName}' with role {effectiveRole}."), cancellationToken);
        return ServiceResult.Ok(Summarise(user));
    }

    public async Task<ServiceResult<UserSummary>> UpdateAsync(int id, string? role, bool? disabled, string? displayName, AuditActor actor, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(actor);
        if (ValidateUpdate(role, displayName) is { } invalid)
        {
            return ServiceResult.Invalid<UserSummary>(invalid);
        }

        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == id, cancellationToken);
        if (user is null)
        {
            return ServiceResult.NotFound<UserSummary>(UserNotFound);
        }

        var makeAdmin = role is null ? user.IsAdmin : role == AuthConstants.AdminRole;
        var makeDisabled = disabled ?? user.IsDisabled;
        var losesAdmin = user.IsAdmin && !user.IsDisabled && (!makeAdmin || makeDisabled);
        if (losesAdmin && actor.UserId == id)
        {
            return ServiceResult.Invalid<UserSummary>("You cannot remove your own administrator access or disable your own account.");
        }

        if (losesAdmin && !await HasOtherActiveAdminAsync(id, cancellationToken))
        {
            return ServiceResult.Conflict<UserSummary>(LastAdministrator);
        }

        user.IsAdmin = makeAdmin;
        user.IsDisabled = makeDisabled;
        if (displayName is not null)
        {
            user.DisplayName = CredentialRules.NormaliseDisplayName(displayName);
        }

        await db.SaveChangesAsync(cancellationToken);
        await audit.WriteAsync(new AuditEntry(AuditEventTypes.UserUpdated, actor, $"User {user.Id} '{user.UserName}' is now {(makeAdmin ? AuthConstants.AdminRole : AuthConstants.ReaderRole)}{(makeDisabled ? ", disabled" : "")}."), cancellationToken);
        return ServiceResult.Ok(Summarise(user));
    }

    public async Task<ServiceResult<UserSummary>> SetPasswordAsync(int id, string? password, AuditActor actor, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(actor);
        if (CredentialRules.ValidatePassword(password) is { } invalid)
        {
            return ServiceResult.Invalid<UserSummary>(invalid);
        }

        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == id, cancellationToken);
        if (user is null)
        {
            return ServiceResult.NotFound<UserSummary>(UserNotFound);
        }

        user.PasswordHash = hasher.HashPassword(user, password!);
        await db.SaveChangesAsync(cancellationToken);
        await audit.WriteAsync(new AuditEntry(AuditEventTypes.UserPasswordChanged, actor, $"Password changed for user {user.Id} '{user.UserName}'."), cancellationToken);
        return ServiceResult.Ok(Summarise(user));
    }

    public async Task<ServiceResult<UserSummary>> DeleteAsync(int id, AuditActor actor, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(actor);
        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == id, cancellationToken);
        if (user is null)
        {
            return ServiceResult.NotFound<UserSummary>(UserNotFound);
        }

        if (actor.UserId == id)
        {
            return ServiceResult.Invalid<UserSummary>("You cannot delete your own account.");
        }

        if (user.IsAdmin && !user.IsDisabled && !await HasOtherActiveAdminAsync(id, cancellationToken))
        {
            return ServiceResult.Conflict<UserSummary>(LastAdministrator);
        }

        db.Users.Remove(user);
        await db.SaveChangesAsync(cancellationToken);
        await audit.WriteAsync(new AuditEntry(AuditEventTypes.UserDeleted, actor, $"Deleted user {user.Id} '{user.UserName}'."), cancellationToken);
        return ServiceResult.Ok(Summarise(user));
    }

    private static string? ValidateUpdate(string? role, string? displayName) =>
        role is not (null or AuthConstants.AdminRole or AuthConstants.ReaderRole)
            ? $"Role must be '{AuthConstants.AdminRole}' or '{AuthConstants.ReaderRole}'."
            : CredentialRules.ValidateDisplayName(displayName);

    private Task<bool> HasOtherActiveAdminAsync(int id, CancellationToken cancellationToken) =>
        db.Users.AnyAsync(u => u.Id != id && u.IsAdmin && !u.IsDisabled, cancellationToken);
}
