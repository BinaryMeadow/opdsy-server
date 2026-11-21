using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Opdsy.Server.Auth.Users;
using Opdsy.Server.Data;
using Opdsy.Server.Data.Entities;

namespace Opdsy.Server.Auth.Credentials;

internal enum CredentialFailure
{
    None,
    UnknownUser,
    WrongPassword,
    Disabled,
}

internal sealed record CredentialResult(CredentialFailure Failure, User? User, int? AppPasswordId)
{
    public bool Succeeded => Failure == CredentialFailure.None;
}

internal sealed class DummyPasswordHash
{
    public DummyPasswordHash(IPasswordHasher<User> hasher)
    {
        ArgumentNullException.ThrowIfNull(hasher);
        User = new User { UserName = "unknown", PasswordHash = string.Empty };
        Hash = hasher.HashPassword(User, Convert.ToBase64String(System.Security.Cryptography.RandomNumberGenerator.GetBytes(24)));
    }

    public User User { get; }

    public string Hash { get; }
}

internal sealed class CredentialVerifier(
    OpdsyDbContext db,
    IPasswordHasher<User> hasher,
    VerifiedCredentialCache cache,
    DummyPasswordHash dummy,
    TimeProvider time)
{
    public async Task<CredentialResult> VerifyAsync(string userName, string password, bool allowPasswordless, CancellationToken cancellationToken)
    {
        var user = await db.Users.SingleOrDefaultAsync(u => u.UserName == userName, cancellationToken);
        if (user is null)
        {
            Verify(dummy.User, dummy.Hash, password);
            return new CredentialResult(CredentialFailure.UnknownUser, null, null);
        }

        if (password.Length == 0)
        {
            return VerifyPasswordless(user, allowPasswordless);
        }

        var result = await FromCacheAsync(user, userName, password, cancellationToken)
            ?? await VerifyMainPasswordAsync(user, userName, password, cancellationToken)
            ?? await VerifyAppPasswordAsync(user, userName, password, cancellationToken);

        if (result.Succeeded && user.IsDisabled)
        {
            cache.Remove(userName, password);
            return result with { Failure = CredentialFailure.Disabled };
        }

        return result;
    }

    private static CredentialResult VerifyPasswordless(User user, bool allowed)
    {
        if (!allowed || !CredentialRules.IsPasswordless(user))
        {
            return new CredentialResult(CredentialFailure.WrongPassword, user, null);
        }

        return new CredentialResult(user.IsDisabled ? CredentialFailure.Disabled : CredentialFailure.None, user, null);
    }

    private async Task<CredentialResult?> FromCacheAsync(User user, string userName, string password, CancellationToken cancellationToken)
    {
        var cached = cache.Get(userName, password);
        if (cached is null || cached.UserId != user.Id)
        {
            return null;
        }

        if (cached.AppPasswordId is null)
        {
            return VerifiedCredentialCache.SameHash(cached.HashSnapshot, user.PasswordHash)
                ? new CredentialResult(CredentialFailure.None, user, null)
                : Evict(userName, password);
        }

        var appPassword = await db.AppPasswords.AsNoTracking()
            .SingleOrDefaultAsync(a => a.Id == cached.AppPasswordId && a.UserId == user.Id && a.RevokedAt == null, cancellationToken);
        return appPassword is not null && VerifiedCredentialCache.SameHash(cached.HashSnapshot, appPassword.PasswordHash)
            ? new CredentialResult(CredentialFailure.None, user, appPassword.Id)
            : Evict(userName, password);
    }

    private PasswordVerificationResult Verify(User user, string hash, string password)
    {
        try
        {
            return hasher.VerifyHashedPassword(user, hash, password);
        }
        catch (FormatException)
        {
            return PasswordVerificationResult.Failed;
        }
    }

    private CredentialResult? Evict(string userName, string password)
    {
        cache.Remove(userName, password);
        return null;
    }

    private async Task<CredentialResult?> VerifyMainPasswordAsync(User user, string userName, string password, CancellationToken cancellationToken)
    {
        var outcome = Verify(user, user.PasswordHash, password);
        if (outcome == PasswordVerificationResult.Failed)
        {
            return null;
        }

        if (outcome == PasswordVerificationResult.SuccessRehashNeeded)
        {
            user.PasswordHash = hasher.HashPassword(user, password);
            await db.SaveChangesAsync(cancellationToken);
        }

        cache.Set(userName, password, user.Id, null, user.PasswordHash);
        return new CredentialResult(CredentialFailure.None, user, null);
    }

    private async Task<CredentialResult> VerifyAppPasswordAsync(User user, string userName, string password, CancellationToken cancellationToken)
    {
        var failed = new CredentialResult(CredentialFailure.WrongPassword, user, null);
        if (!AppPasswordService.LooksLikeAppPassword(password))
        {
            return failed;
        }

        var prefix = AppPasswordService.PrefixOf(password);
        var candidates = await db.AppPasswords
            .Where(a => a.UserId == user.Id && a.Prefix == prefix && a.RevokedAt == null)
            .ToListAsync(cancellationToken);
        foreach (var candidate in candidates)
        {
            if (Verify(user, candidate.PasswordHash, password) == PasswordVerificationResult.Failed)
            {
                continue;
            }

            candidate.LastUsedAt = time.GetUtcNow();
            await db.SaveChangesAsync(cancellationToken);
            cache.Set(userName, password, user.Id, candidate.Id, candidate.PasswordHash);
            return new CredentialResult(CredentialFailure.None, user, candidate.Id);
        }

        return failed;
    }
}
