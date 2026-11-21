using Microsoft.EntityFrameworkCore;
using Opdsy.Server.Auth.Users;
using Opdsy.Server.Data;
using Opdsy.Server.Data.Entities;

namespace Opdsy.Server.Auth.Transfer;

public sealed record AppPasswordRecord(string Name, string Prefix, string PasswordHash, DateTimeOffset CreatedAt, DateTimeOffset? LastUsedAt, DateTimeOffset? RevokedAt);

public sealed record UserRecord(
    string UserName,
    string PasswordHash,
    bool IsAdmin,
    bool IsDisabled,
    DateTimeOffset CreatedAt,
    IReadOnlyList<string> Libraries,
    IReadOnlyList<AppPasswordRecord> AppPasswords,
    bool LimitedLibraryAccess = false);

public sealed record UserImportResult(int Imported, IReadOnlyList<string> Skipped);

public sealed class UserTransfer(OpdsyDbContext db)
{
    public const int MaximumUsers = 10_000;
    public const int MaximumAppPasswordsPerUser = 100;
    private const int MinimumHashBytes = 13 + 16 + 32;

    public async Task<IReadOnlyList<UserRecord>> ExportAsync(CancellationToken cancellationToken)
    {
        var users = await db.Users.AsNoTracking()
            .Include(u => u.AppPasswords)
            .Include(u => u.LibraryAccess).ThenInclude(a => a.Library)
            .OrderBy(u => u.Id)
            .ToListAsync(cancellationToken);
        return [.. users.Select(u => new UserRecord(
            u.UserName,
            u.PasswordHash,
            u.IsAdmin,
            u.IsDisabled,
            u.CreatedAt,
            [.. u.LibraryAccess.Select(a => a.Library?.Name).OfType<string>().Order(StringComparer.Ordinal)],
            [.. u.AppPasswords.OrderBy(a => a.Id).Select(a => new AppPasswordRecord(a.Name, a.Prefix, a.PasswordHash, a.CreatedAt, a.LastUsedAt, a.RevokedAt))],
            u.LimitedLibraryAccess))];
    }

    public static IReadOnlyList<string> Validate(IReadOnlyList<UserRecord> users)
    {
        ArgumentNullException.ThrowIfNull(users);
        var errors = new List<string>();
        if (users.Count > MaximumUsers)
        {
            errors.Add($"The archive contains more than {MaximumUsers} users.");
            return errors;
        }

        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (var index = 0; index < users.Count; index++)
        {
            errors.AddRange(ValidateUser(users[index], index, names));
        }

        return errors;
    }

    public async Task<UserImportResult> ImportAsync(IReadOnlyList<UserRecord> users, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(users);
        var existing = (await db.Users.AsNoTracking().Select(u => u.UserName).ToListAsync(cancellationToken))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var libraries = await db.Libraries.AsNoTracking().ToDictionaryAsync(l => l.Name, l => l.Id, StringComparer.OrdinalIgnoreCase, cancellationToken);
        var skipped = new List<string>();
        var imported = 0;
        foreach (var record in users)
        {
            var name = record.UserName.Trim();
            if (!existing.Add(name))
            {
                skipped.Add(name);
                continue;
            }

            db.Users.Add(ToEntity(record, name, libraries));
            imported++;
        }

        await db.SaveChangesAsync(cancellationToken);
        return new UserImportResult(imported, skipped);
    }

    public static bool IsPasswordHash(string? hash)
    {
        if (string.IsNullOrEmpty(hash) || hash.Length > 1024)
        {
            return false;
        }

        var buffer = new byte[hash.Length];
        return Convert.TryFromBase64String(hash, buffer, out var length) && length >= MinimumHashBytes && buffer[0] == 0x01;
    }

    private static IEnumerable<string> ValidateUser(UserRecord? user, int index, HashSet<string> names)
    {
        if (user is null)
        {
            yield return $"User {index} is empty.";
            yield break;
        }

        var label = $"User {index}";
        if (CredentialRules.ValidateUserName(user.UserName) is { } invalidName)
        {
            yield return $"{label}: {invalidName}";
        }
        else if (!names.Add(user.UserName.Trim()))
        {
            yield return $"{label}: the user name appears more than once.";
        }

        if (!IsPasswordHash(user.PasswordHash) && !(user.PasswordHash?.Length == 0 && !user.IsAdmin))
        {
            yield return $"{label}: the password must be a supported password hash.";
        }

        foreach (var error in ValidateAppPasswords(user.AppPasswords, label))
        {
            yield return error;
        }

        if (user.Libraries is null || user.Libraries.Any(string.IsNullOrWhiteSpace))
        {
            yield return $"{label}: library names must not be empty.";
        }
    }

    private static IEnumerable<string> ValidateAppPasswords(IReadOnlyList<AppPasswordRecord>? appPasswords, string label)
    {
        if (appPasswords is null)
        {
            yield return $"{label}: the app password list is missing.";
            yield break;
        }

        if (appPasswords.Count > MaximumAppPasswordsPerUser)
        {
            yield return $"{label}: too many app passwords.";
            yield break;
        }

        foreach (var appPassword in appPasswords)
        {
            if (appPassword is null || CredentialRules.ValidateAppPasswordName(appPassword.Name) is not null
                || appPassword.Prefix is not { Length: AppPasswordService.PrefixLength } || !IsPasswordHash(appPassword.PasswordHash))
            {
                yield return $"{label}: an app password is invalid.";
            }
        }
    }

    private static User ToEntity(UserRecord record, string name, Dictionary<string, int> libraries)
    {
        var user = new User
        {
            UserName = name,
            PasswordHash = record.PasswordHash,
            IsAdmin = record.IsAdmin,
            IsDisabled = record.IsDisabled,
            LimitedLibraryAccess = !record.IsAdmin && record.LimitedLibraryAccess,
            CreatedAt = record.CreatedAt,
        };
        foreach (var appPassword in record.AppPasswords)
        {
            user.AppPasswords.Add(new AppPassword
            {
                Name = appPassword.Name.Trim(),
                Prefix = appPassword.Prefix,
                PasswordHash = appPassword.PasswordHash,
                CreatedAt = appPassword.CreatedAt,
                LastUsedAt = appPassword.LastUsedAt,
                RevokedAt = appPassword.RevokedAt,
            });
        }

        foreach (var library in record.Libraries.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (libraries.TryGetValue(library, out var libraryId))
            {
                user.LibraryAccess.Add(new LibraryUserAccess { LibraryId = libraryId });
            }
        }

        return user;
    }
}
