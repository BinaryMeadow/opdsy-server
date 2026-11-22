using System.Collections.Concurrent;
using Microsoft.Extensions.Options;

namespace Opdsy.Server.Auth.Credentials;

internal sealed class LoginThrottle(TimeProvider time, IOptions<SecurityOptions> options)
{
    private const int PruneThreshold = 10_000;
    private readonly ConcurrentDictionary<string, FailureState> accounts = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, FailureState> addresses = new(StringComparer.Ordinal);

    private TimeSpan Window => TimeSpan.FromMinutes(options.Value.FailureWindowMinutes);

    private TimeSpan Lockout => TimeSpan.FromMinutes(options.Value.LockoutMinutes);

    public static string AccountKey(string userName, string? address) => userName.ToUpperInvariant() + "|" + address;

    public TimeSpan? AddressRetryAfter(string? address) => address is null ? null : Remaining(addresses, address, time.GetUtcNow());

    public TimeSpan? AccountRetryAfter(string userName, string? address) => Remaining(accounts, AccountKey(userName, address), time.GetUtcNow());

    public TimeSpan? RetryAfter(string userName, string? address)
    {
        var account = AccountRetryAfter(userName, address);
        var remote = AddressRetryAfter(address);
        return (account, remote) switch
        {
            (null, null) => null,
            ({ } a, null) => a,
            (null, { } r) => r,
            ({ } a, { } r) => a > r ? a : r,
        };
    }

    public bool RecordFailure(string userName, string? address)
    {
        var now = time.GetUtcNow();
        var locked = Record(accounts, AccountKey(userName, address), options.Value.AccountFailureLimit, now);
        if (address is not null)
        {
            locked |= Record(addresses, address, options.Value.AddressFailureLimit, now);
        }

        return locked;
    }

    public void RecordSuccess(string userName, string? address) => accounts.TryRemove(AccountKey(userName, address), out _);

    private static TimeSpan? Remaining(ConcurrentDictionary<string, FailureState> states, string key, DateTimeOffset now)
    {
        if (!states.TryGetValue(key, out var state))
        {
            return null;
        }

        lock (state)
        {
            return state.LockedUntil is { } until && until > now ? until - now : null;
        }
    }

    private bool Record(ConcurrentDictionary<string, FailureState> states, string key, int limit, DateTimeOffset now)
    {
        if (states.Count >= PruneThreshold)
        {
            Prune(states, now);
        }

        var state = states.GetOrAdd(key, _ => new FailureState { WindowStart = now });
        lock (state)
        {
            if (now - state.WindowStart >= Window)
            {
                state.WindowStart = now;
                state.Failures = 0;
            }

            state.Failures++;
            if (state.Failures < limit)
            {
                return false;
            }

            state.Failures = 0;
            state.WindowStart = now;
            state.LockedUntil = now + Lockout;
            return true;
        }
    }

    private void Prune(ConcurrentDictionary<string, FailureState> states, DateTimeOffset now)
    {
        foreach (var (key, state) in states)
        {
            bool expired;
            lock (state)
            {
                expired = now - state.WindowStart >= Window && (state.LockedUntil is null || state.LockedUntil <= now);
            }

            if (expired)
            {
                states.TryRemove(key, out _);
            }
        }
    }

    private sealed class FailureState
    {
        public DateTimeOffset WindowStart { get; set; }

        public int Failures { get; set; }

        public DateTimeOffset? LockedUntil { get; set; }
    }
}
