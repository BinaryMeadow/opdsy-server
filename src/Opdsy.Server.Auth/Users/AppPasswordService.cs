using System.Security.Cryptography;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Opdsy.Server.Auth.Audit;
using Opdsy.Server.Data;
using Opdsy.Server.Data.Entities;

namespace Opdsy.Server.Auth.Users;

public interface IAppPasswordService
{
    Task<ServiceResult<IReadOnlyList<AppPasswordSummary>>> ListAsync(int userId, CancellationToken cancellationToken);

    Task<ServiceResult<CreatedAppPassword>> CreateAsync(int userId, string? name, AuditActor actor, CancellationToken cancellationToken);

    Task<ServiceResult<AppPasswordSummary>> RevokeAsync(int userId, int appPasswordId, AuditActor actor, CancellationToken cancellationToken);
}

internal sealed class AppPasswordService(OpdsyDbContext db, IPasswordHasher<User> hasher, TimeProvider time, IAuditLog audit) : IAppPasswordService
{
    public const int MaximumActivePerUser = 25;
    public const int TokenLength = 32;
    public const int PrefixLength = 8;
    private const string UserNotFound = "The user does not exist.";

    public static bool LooksLikeAppPassword(string password) => password.Length == TokenLength;

    public static string PrefixOf(string password) => password[..PrefixLength];

    public async Task<ServiceResult<IReadOnlyList<AppPasswordSummary>>> ListAsync(int userId, CancellationToken cancellationToken)
    {
        if (!await db.Users.AnyAsync(u => u.Id == userId, cancellationToken))
        {
            return ServiceResult.NotFound<IReadOnlyList<AppPasswordSummary>>(UserNotFound);
        }

        var items = await db.AppPasswords.AsNoTracking().Where(a => a.UserId == userId).OrderBy(a => a.Id).ToListAsync(cancellationToken);
        return ServiceResult.Ok<IReadOnlyList<AppPasswordSummary>>([.. items.Select(Summarise)]);
    }

    public async Task<ServiceResult<CreatedAppPassword>> CreateAsync(int userId, string? name, AuditActor actor, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(actor);
        if (CredentialRules.ValidateAppPasswordName(name) is { } invalid)
        {
            return ServiceResult.Invalid<CreatedAppPassword>(invalid);
        }

        var user = await db.Users.SingleOrDefaultAsync(u => u.Id == userId, cancellationToken);
        if (user is null)
        {
            return ServiceResult.NotFound<CreatedAppPassword>(UserNotFound);
        }

        if (await db.AppPasswords.CountAsync(a => a.UserId == userId && a.RevokedAt == null, cancellationToken) >= MaximumActivePerUser)
        {
            return ServiceResult.Conflict<CreatedAppPassword>($"A user may have at most {MaximumActivePerUser} active app passwords.");
        }

        var token = WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(24));
        var appPassword = new AppPassword
        {
            UserId = userId,
            Name = name!.Trim(),
            Prefix = PrefixOf(token),
            PasswordHash = hasher.HashPassword(user, token),
            CreatedAt = time.GetUtcNow(),
        };
        db.AppPasswords.Add(appPassword);
        await db.SaveChangesAsync(cancellationToken);
        await audit.WriteAsync(
            new AuditEntry(AuditEventTypes.AppPasswordCreated, actor, $"Created app password {appPassword.Id} '{appPassword.Name}' for user {userId}."),
            cancellationToken);
        return ServiceResult.Ok<CreatedAppPassword>(new CreatedAppPassword(Summarise(appPassword), token));
    }

    public async Task<ServiceResult<AppPasswordSummary>> RevokeAsync(int userId, int appPasswordId, AuditActor actor, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(actor);
        var appPassword = await db.AppPasswords.SingleOrDefaultAsync(a => a.Id == appPasswordId && a.UserId == userId, cancellationToken);
        if (appPassword is null)
        {
            return ServiceResult.NotFound<AppPasswordSummary>("The app password does not exist.");
        }

        if (appPassword.RevokedAt is null)
        {
            appPassword.RevokedAt = time.GetUtcNow();
            await db.SaveChangesAsync(cancellationToken);
            await audit.WriteAsync(
                new AuditEntry(AuditEventTypes.AppPasswordRevoked, actor, $"Revoked app password {appPassword.Id} '{appPassword.Name}' for user {userId}."),
                cancellationToken);
        }

        return ServiceResult.Ok<AppPasswordSummary>(Summarise(appPassword));
    }

    private static AppPasswordSummary Summarise(AppPassword a) => new(a.Id, a.Name, a.CreatedAt, a.LastUsedAt, a.RevokedAt);
}
