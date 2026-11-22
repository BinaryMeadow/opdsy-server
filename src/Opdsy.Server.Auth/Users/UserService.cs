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

    Task<ServiceResult<UserSummary>> UpdateAsync(int id, string? role, bool? disabled, string? displayName, string? avatar, AuditActor actor, CancellationToken cancellationToken);

    Task<ServiceResult<UserSummary>> SetPasswordAsync(int id, string? password, AuditActor actor, CancellationToken cancellationToken);

    Task<ServiceResult<UserSummary>> RemovePasswordAsync(int id, AuditActor actor, CancellationToken cancellationToken);

    Task<ServiceResult<UserSummary>> DeleteAsync(int id, AuditActor actor, CancellationToken cancellationToken);
}

internal sealed class UserService(OpdsyDbContext db, IPasswordHasher<User> hasher, TimeProvider time, IAuditLog audit) : IUserService
{
    public const string UserNotFound = "User not found.";
    public const string LastAdministrator = "At least one enabled administrator must remain.";
    public const string AdministratorsNeedPasswords = "Administrators must have a password.";

    public static UserSummary Summarise(User user) =>
        new(user.Id, user.UserName, user.IsAdmin ? AuthConstants.AdminRole : AuthConstants.ReaderRole, user.IsDisabled, user.CreatedAt, !user.IsAdmin && user.LimitedLibraryAccess, user.DisplayName, user.PasswordHash.Length > 0, user.Avatar);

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
        var effectiveRole = string.IsNullOrEmpty(role) ? AuthConstants.ReaderRole : role;
        var passwordless = string.IsNullOrEmpty(password);
        if (ValidateCreate(userName, password, effectiveRole, passwordless) is { } invalid)
        {
            return ServiceResult.Invalid<UserSummary>(invalid);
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
        user.PasswordHash = passwordless ? string.Empty : hasher.HashPassword(user, password!);
        db.Users.Add(user);
        await db.SaveChangesAsync(cancellationToken);
        await audit.WriteAsync(new AuditEntry(AuditEventTypes.UserCreated, actor, $"Created user {user.Id} '{user.UserName}' with role {effectiveRole}{(passwordless ? " and no password" : "")}."), cancellationToken);
        return ServiceResult.Ok(Summarise(user));
    }

    public async Task<ServiceResult<UserSummary>> UpdateAsync(int id, string? role, bool? disabled, string? displayName, string? avatar, AuditActor actor, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(actor);
        if ((ValidateUpdate(role, displayName) ?? CredentialRules.ValidateAvatar(avatar)) is { } invalid)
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
        if (await RefuseRoleChangeAsync(user, makeAdmin, makeDisabled, actor, cancellationToken) is { } refused)
        {
            return refused;
        }

        user.IsAdmin = makeAdmin;
        user.IsDisabled = makeDisabled;
        if (displayName is not null)
        {
            user.DisplayName = CredentialRules.NormaliseDisplayName(displayName);
        }

        if (avatar is not null)
        {
            user.Avatar = CredentialRules.NormaliseAvatar(avatar);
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

    public async Task<ServiceResult<UserSummary>> RemovePasswordAsync(int id, AuditActor actor, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(actor);
        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == id, cancellationToken);
        if (user is null)
        {
            return ServiceResult.NotFound<UserSummary>(UserNotFound);
        }

        if (user.IsAdmin)
        {
            return ServiceResult.Invalid<UserSummary>(AdministratorsNeedPasswords);
        }

        user.PasswordHash = string.Empty;
        await db.SaveChangesAsync(cancellationToken);
        await audit.WriteAsync(new AuditEntry(AuditEventTypes.UserPasswordChanged, actor, $"Password removed for user {user.Id} '{user.UserName}'."), cancellationToken);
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

    private async Task<ServiceResult<UserSummary>?> RefuseRoleChangeAsync(User user, bool makeAdmin, bool makeDisabled, AuditActor actor, CancellationToken cancellationToken)
    {
        if (makeAdmin && user.PasswordHash.Length == 0)
        {
            return ServiceResult.Invalid<UserSummary>(AdministratorsNeedPasswords);
        }

        var losesAdmin = user.IsAdmin && !user.IsDisabled && (!makeAdmin || makeDisabled);
        if (losesAdmin && actor.UserId == user.Id)
        {
            return ServiceResult.Invalid<UserSummary>("You cannot remove your own administrator access or disable your own account.");
        }

        return losesAdmin && !await HasOtherActiveAdminAsync(user.Id, cancellationToken)
            ? ServiceResult.Conflict<UserSummary>(LastAdministrator)
            : null;
    }

    private static string? ValidateCreate(string? userName, string? password, string role, bool passwordless)
    {
        if (CredentialRules.ValidateUserName(userName) is { } invalidName)
        {
            return invalidName;
        }

        if (role is not (AuthConstants.AdminRole or AuthConstants.ReaderRole))
        {
            return $"Role must be '{AuthConstants.AdminRole}' or '{AuthConstants.ReaderRole}'.";
        }

        if (passwordless)
        {
            return role == AuthConstants.AdminRole ? AdministratorsNeedPasswords : null;
        }

        return CredentialRules.ValidatePassword(password);
    }
}
