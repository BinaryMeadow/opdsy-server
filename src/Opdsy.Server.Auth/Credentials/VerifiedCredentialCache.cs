using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;

namespace Opdsy.Server.Auth.Credentials;

internal sealed record CachedCredential(int UserId, int? AppPasswordId, string HashSnapshot, DateTimeOffset ExpiresAt);

internal sealed class VerifiedCredentialCache(TimeProvider time)
{
    public static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(10);
    private const int Capacity = 4096;
    private readonly ConcurrentDictionary<string, CachedCredential> entries = new(StringComparer.Ordinal);
    private readonly byte[] secret = RandomNumberGenerator.GetBytes(32);

    public CachedCredential? Get(string userName, string password)
    {
        var key = Key(userName, password);
        if (!entries.TryGetValue(key, out var entry))
        {
            return null;
        }

        if (entry.ExpiresAt > time.GetUtcNow())
        {
            return entry;
        }

        entries.TryRemove(key, out _);
        return null;
    }

    public void Set(string userName, string password, int userId, int? appPasswordId, string hashSnapshot)
    {
        if (entries.Count >= Capacity)
        {
            entries.Clear();
        }

        entries[Key(userName, password)] = new CachedCredential(userId, appPasswordId, hashSnapshot, time.GetUtcNow() + Lifetime);
    }

    public void Remove(string userName, string password) => entries.TryRemove(Key(userName, password), out _);

    public static bool SameHash(string left, string right) =>
        CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(left), Encoding.UTF8.GetBytes(right));

    private string Key(string userName, string password)
    {
        var material = Encoding.UTF8.GetBytes(userName.ToUpperInvariant() + "\n" + password);
        try
        {
            return Convert.ToBase64String(HMACSHA256.HashData(secret, material));
        }
        finally
        {
            CryptographicOperations.ZeroMemory(material);
        }
    }
}
