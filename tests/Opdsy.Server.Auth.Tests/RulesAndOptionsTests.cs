using System.Net;
using System.Text;
using Microsoft.Extensions.Options;
using Opdsy.Server.Auth.Credentials;
using Opdsy.Server.Auth.Http;
using Opdsy.Server.Auth.Users;
using Opdsy.Server.Testing;

namespace Opdsy.Server.Auth.Tests;

public sealed class RulesAndOptionsTests
{
    [Theory]
    [InlineData(null, false)]
    [InlineData("   ", false)]
    [InlineData("alice", true)]
    [InlineData("  alice  ", true)]
    [InlineData("al:ice", false)]
    [InlineData("al\nice", false)]
    public void User_names_are_validated(string? userName, bool valid) =>
        Assert.Equal(valid, CredentialRules.ValidateUserName(userName) is null);

    [Fact]
    public void Long_user_names_are_rejected() =>
        Assert.NotNull(CredentialRules.ValidateUserName(new string('a', 65)));

    [Theory]
    [InlineData(null, false)]
    [InlineData("short", false)]
    [InlineData("eleven char", false)]
    [InlineData("twelve chars", true)]
    [InlineData("with\ttab password", false)]
    public void Passwords_are_validated(string? password, bool valid) =>
        Assert.Equal(valid, CredentialRules.ValidatePassword(password) is null);

    [Fact]
    public void Long_passwords_are_rejected()
    {
        Assert.Null(CredentialRules.ValidatePassword(new string('p', 256)));
        Assert.NotNull(CredentialRules.ValidatePassword(new string('p', 257)));
    }

    [Theory]
    [InlineData(null, false)]
    [InlineData(" ", false)]
    [InlineData("Kobo Libra", true)]
    [InlineData("bad\u0007name", false)]
    public void App_password_names_are_validated(string? name, bool valid) =>
        Assert.Equal(valid, CredentialRules.ValidateAppPasswordName(name) is null);

    [Fact]
    public void Setup_options_must_be_set_together_and_never_echo_the_password()
    {
        var validator = new SetupOptionsValidator();

        Assert.True(validator.Validate(null, new SetupOptions()).Succeeded);
        Assert.True(validator.Validate(null, new SetupOptions { AdminUser = "admin", AdminPassword = "long enough password" }).Succeeded);
        Assert.True(validator.Validate(null, new SetupOptions { AdminUser = "admin" }).Failed);
        Assert.True(validator.Validate(null, new SetupOptions { AdminPassword = "long enough password" }).Failed);
        var weak = validator.Validate(null, new SetupOptions { AdminUser = "ad:min", AdminPassword = "weakpass" });
        Assert.True(weak.Failed);
        Assert.Equal(2, weak.Failures!.Count());
        Assert.DoesNotContain("weakpass", weak.FailureMessage, StringComparison.Ordinal);
    }

    [Fact]
    public void Security_options_reject_invalid_networks()
    {
        var validator = new SecurityOptionsValidator();
        var options = new SecurityOptions();
        options.LocalNetworks.Add("192.168.0.0/16");
        options.TrustedProxies.Add("10.0.0.1");
        Assert.True(validator.Validate(null, options).Succeeded);

        options.LocalNetworks.Add("not a network");
        options.TrustedProxies.Add("300.1.1.1");
        var result = validator.Validate(null, options);
        Assert.True(result.Failed);
        Assert.Equal(2, result.Failures!.Count());
    }

    [Theory]
    [InlineData("10.0.0.1", true)]
    [InlineData(" 10.0.0.0/8 ", true)]
    [InlineData("fd00::/8", true)]
    [InlineData("::1", true)]
    [InlineData("::ffff:10.0.0.1", true)]
    [InlineData("", false)]
    [InlineData(null, false)]
    [InlineData("10.0.0.0/33", false)]
    [InlineData("example.com", false)]
    public void Network_ranges_parse_addresses_and_cidr(string? value, bool valid) =>
        Assert.Equal(valid, NetworkRanges.TryParse(value, out _));

    [Theory]
    [InlineData("127.0.0.1", true)]
    [InlineData("10.200.3.4", true)]
    [InlineData("172.16.0.1", true)]
    [InlineData("172.32.0.1", false)]
    [InlineData("192.168.10.1", true)]
    [InlineData("169.254.1.1", true)]
    [InlineData("::ffff:192.168.1.1", true)]
    [InlineData("::1", true)]
    [InlineData("fd12::1", true)]
    [InlineData("fe80::1", true)]
    [InlineData("8.8.8.8", false)]
    [InlineData("2001:db8::1", false)]
    public void Default_local_networks_cover_loopback_private_and_link_local(string address, bool local) =>
        Assert.Equal(local, NetworkRanges.Contains(NetworkRanges.DefaultLocalNetworks, IPAddress.Parse(address)));

    [Fact]
    public void Null_addresses_are_never_local() =>
        Assert.False(NetworkRanges.Contains(NetworkRanges.DefaultLocalNetworks, null));

    [Fact]
    public void Single_addresses_are_normalised_from_ipv4_mapped_form()
    {
        Assert.True(NetworkRanges.TryParse("::ffff:10.0.0.1", out var network));
        Assert.True(network.Contains(IPAddress.Parse("10.0.0.1")));
        Assert.Single(NetworkRanges.ParseAll(["10.0.0.1", "bad"]));
    }

    [Theory]
    [InlineData("alice:secret", true, "alice", "secret")]
    [InlineData("alice:pass:with:colons", true, "alice", "pass:with:colons")]
    [InlineData(":secret", false, "", "")]
    [InlineData("alice:", true, "alice", "")]
    [InlineData("alice", false, "", "")]
    public void Basic_credentials_are_decoded_strictly(string raw, bool valid, string user, string password)
    {
        var encoded = Convert.ToBase64String(Encoding.UTF8.GetBytes(raw));

        Assert.Equal(valid, BasicAuthenticationHandler.TryDecode(encoded, out var userName, out var decoded));
        if (valid)
        {
            Assert.Equal(user, userName);
            Assert.Equal(password, decoded);
        }
    }

    [Fact]
    public void Malformed_basic_payloads_are_rejected()
    {
        Assert.False(BasicAuthenticationHandler.TryDecode("", out _, out _));
        Assert.False(BasicAuthenticationHandler.TryDecode("not base64!", out _, out _));
        Assert.False(BasicAuthenticationHandler.TryDecode(Convert.ToBase64String([0x61, 0x3A, 0xFF, 0xFE]), out _, out _));
        Assert.False(BasicAuthenticationHandler.TryDecode(new string('A', 4100), out _, out _));
    }

    [Fact]
    public void Throttle_locks_an_account_from_one_address_after_the_limit_and_expires_with_time()
    {
        var time = new ManualTimeProvider();
        var throttle = new LoginThrottle(time, Options.Create(new SecurityOptions { AccountFailureLimit = 3, LockoutMinutes = 10 }));

        Assert.False(throttle.RecordFailure("Alice", "203.0.113.1"));
        Assert.False(throttle.RecordFailure("alice", "203.0.113.1"));
        Assert.Null(throttle.RetryAfter("alice", "203.0.113.1"));
        Assert.True(throttle.RecordFailure("ALICE", "203.0.113.1"));

        Assert.Equal(TimeSpan.FromMinutes(10), throttle.AccountRetryAfter("alice", "203.0.113.1"));
        Assert.Null(throttle.RetryAfter("alice", "198.51.100.1"));
        Assert.Null(throttle.RetryAfter("alice", null));
        time.Advance(TimeSpan.FromMinutes(4));
        Assert.Equal(TimeSpan.FromMinutes(6), throttle.RetryAfter("Alice", "203.0.113.1"));
        time.Advance(TimeSpan.FromMinutes(6));
        Assert.Null(throttle.RetryAfter("alice", "203.0.113.1"));
    }

    [Fact]
    public void Throttle_failures_for_an_account_from_other_addresses_do_not_add_up()
    {
        var time = new ManualTimeProvider();
        var throttle = new LoginThrottle(time, Options.Create(new SecurityOptions { AccountFailureLimit = 2, AddressFailureLimit = 100 }));

        Assert.False(throttle.RecordFailure("alice", "203.0.113.1"));
        Assert.False(throttle.RecordFailure("alice", "203.0.113.2"));
        Assert.False(throttle.RecordFailure("alice", "203.0.113.3"));

        Assert.Null(throttle.AccountRetryAfter("alice", "198.51.100.1"));
    }

    [Fact]
    public void Throttle_failure_window_resets_and_success_clears_the_account()
    {
        var time = new ManualTimeProvider();
        var throttle = new LoginThrottle(time, Options.Create(new SecurityOptions { AccountFailureLimit = 2, FailureWindowMinutes = 5 }));

        Assert.False(throttle.RecordFailure("bob", null));
        time.Advance(TimeSpan.FromMinutes(6));
        Assert.False(throttle.RecordFailure("bob", null));
        throttle.RecordSuccess("bob", null);
        Assert.False(throttle.RecordFailure("bob", null));
        Assert.True(throttle.RecordFailure("bob", null));
    }

    [Fact]
    public void Throttle_locks_an_address_across_accounts()
    {
        var time = new ManualTimeProvider();
        var throttle = new LoginThrottle(time, Options.Create(new SecurityOptions { AccountFailureLimit = 100, AddressFailureLimit = 3, LockoutMinutes = 15 }));

        throttle.RecordFailure("a", "203.0.113.9");
        throttle.RecordFailure("b", "203.0.113.9");
        Assert.True(throttle.RecordFailure("c", "203.0.113.9"));

        Assert.Equal(TimeSpan.FromMinutes(15), throttle.RetryAfter("someone-else", "203.0.113.9"));
        Assert.Null(throttle.RetryAfter("someone-else", "203.0.113.10"));
    }

    [Fact]
    public void Throttle_reports_the_longer_of_account_and_address_lockouts()
    {
        var time = new ManualTimeProvider();
        var throttle = new LoginThrottle(time, Options.Create(new SecurityOptions { AccountFailureLimit = 1, AddressFailureLimit = 1, LockoutMinutes = 10 }));

        throttle.RecordFailure("a", null);
        time.Advance(TimeSpan.FromMinutes(5));
        throttle.RecordFailure("b", "203.0.113.9");

        Assert.Equal(TimeSpan.FromMinutes(10), throttle.RetryAfter("a", "203.0.113.9"));
        Assert.Equal(TimeSpan.FromMinutes(5), throttle.RetryAfter("a", null));
    }

    [Fact]
    public void Throttle_prunes_expired_entries_when_large()
    {
        var time = new ManualTimeProvider();
        var throttle = new LoginThrottle(time, Options.Create(new SecurityOptions { AccountFailureLimit = 1000, FailureWindowMinutes = 1 }));
        for (var i = 0; i < 10_001; i++)
        {
            throttle.RecordFailure("user" + i.ToString(System.Globalization.CultureInfo.InvariantCulture), null);
        }

        time.Advance(TimeSpan.FromMinutes(2));
        Assert.False(throttle.RecordFailure("fresh", null));
        Assert.Null(throttle.RetryAfter("user1", null));
    }

    [Fact]
    public void Verified_credential_cache_expires_and_is_case_insensitive_for_user_names()
    {
        var time = new ManualTimeProvider();
        var cache = new VerifiedCredentialCache(time);

        cache.Set("Alice", "secret", 1, null, "hash");
        Assert.Equal(1, cache.Get("alice", "secret")?.UserId);
        Assert.Null(cache.Get("alice", "Secret"));
        time.Advance(VerifiedCredentialCache.Lifetime);
        Assert.Null(cache.Get("alice", "secret"));

        cache.Set("bob", "pw", 2, 7, "hash");
        cache.Remove("bob", "pw");
        Assert.Null(cache.Get("bob", "pw"));
        Assert.True(VerifiedCredentialCache.SameHash("a", "a"));
        Assert.False(VerifiedCredentialCache.SameHash("a", "b"));
    }

    [Fact]
    public void Successful_sign_ins_are_recorded_once_per_interval()
    {
        var time = new ManualTimeProvider();
        var tracker = new SuccessfulSignInTracker(time);

        Assert.True(tracker.ShouldRecord(1, null, "10.0.0.1"));
        Assert.False(tracker.ShouldRecord(1, null, "10.0.0.1"));
        Assert.True(tracker.ShouldRecord(1, 5, "10.0.0.1"));
        Assert.True(tracker.ShouldRecord(1, null, "10.0.0.2"));
        time.Advance(SuccessfulSignInTracker.Interval);
        Assert.True(tracker.ShouldRecord(1, null, "10.0.0.1"));
    }

    [Fact]
    public void App_password_shape_is_recognised()
    {
        Assert.True(AppPasswordService.LooksLikeAppPassword(new string('x', AppPasswordService.TokenLength)));
        Assert.False(AppPasswordService.LooksLikeAppPassword("short"));
        Assert.Equal("abcdefgh", AppPasswordService.PrefixOf("abcdefghijklmnop"));
    }
}
