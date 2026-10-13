using System.ComponentModel.DataAnnotations;
using System.Net;
using Microsoft.Extensions.Options;
using Opdsy.Server.Auth.Users;

namespace Opdsy.Server.Auth;

public sealed class SecurityOptions
{
    public const string SectionName = "Opdsy:Security";

    public bool AllowInsecureLocalHttp { get; set; }

    public IList<string> LocalNetworks { get; } = [];

    public IList<string> TrustedProxies { get; } = [];

    [Range(1, 1000)]
    public int AccountFailureLimit { get; set; } = 5;

    [Range(1, 100000)]
    public int AddressFailureLimit { get; set; } = 20;

    [Range(1, 1440)]
    public int FailureWindowMinutes { get; set; } = 15;

    [Range(1, 1440)]
    public int LockoutMinutes { get; set; } = 15;

    [Range(1, 100000)]
    public int AuthenticationPermitsPerMinute { get; set; } = 30;

    [Range(1, 100000)]
    public int SearchPermitsPerMinute { get; set; } = 60;

    [Range(1, 100000)]
    public int PagePermitsPerMinute { get; set; } = 600;

    [Range(1, 100000)]
    public int AdminPermitsPerMinute { get; set; } = 600;
}

public sealed class SetupOptions
{
    public const string SectionName = "Opdsy:Setup";

    public string? AdminUser { get; set; }

    public string? AdminPassword { get; set; }

    internal bool IsConfigured => !string.IsNullOrEmpty(AdminUser) && !string.IsNullOrEmpty(AdminPassword);
}

public sealed class AuthenticationDocumentOptions
{
    [Required]
    [StringLength(200, MinimumLength = 1)]
    public string Title { get; set; } = "OPDSy Server";
}

internal sealed class SecurityOptionsValidator : IValidateOptions<SecurityOptions>
{
    public ValidateOptionsResult Validate(string? name, SecurityOptions options)
    {
        var failures = new List<string>();
        failures.AddRange(options.LocalNetworks
            .Where(n => !NetworkRanges.TryParse(n, out _))
            .Select(n => $"{SecurityOptions.SectionName}:{nameof(SecurityOptions.LocalNetworks)} contains an entry that is not an IP address or CIDR range: '{n}'."));
        failures.AddRange(options.TrustedProxies
            .Where(n => !NetworkRanges.TryParse(n, out _))
            .Select(n => $"{SecurityOptions.SectionName}:{nameof(SecurityOptions.TrustedProxies)} contains an entry that is not an IP address or CIDR range: '{n}'."));
        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }
}

internal sealed class SetupOptionsValidator : IValidateOptions<SetupOptions>
{
    public ValidateOptionsResult Validate(string? name, SetupOptions options)
    {
        var hasUser = !string.IsNullOrEmpty(options.AdminUser);
        var hasPassword = !string.IsNullOrEmpty(options.AdminPassword);
        if (!hasUser && !hasPassword)
        {
            return ValidateOptionsResult.Success;
        }

        if (hasUser != hasPassword)
        {
            return ValidateOptionsResult.Fail(
                $"{SetupOptions.SectionName}:{nameof(SetupOptions.AdminUser)} and {SetupOptions.SectionName}:{nameof(SetupOptions.AdminPassword)} must be set together.");
        }

        var failures = new List<string>();
        if (CredentialRules.ValidateUserName(options.AdminUser) is { } userError)
        {
            failures.Add($"{SetupOptions.SectionName}:{nameof(SetupOptions.AdminUser)} is invalid: {userError}");
        }

        if (CredentialRules.ValidatePassword(options.AdminPassword) is { } passwordError)
        {
            failures.Add($"{SetupOptions.SectionName}:{nameof(SetupOptions.AdminPassword)} is invalid: {passwordError}");
        }

        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }
}

internal static class NetworkRanges
{
    public static readonly IReadOnlyList<IPNetwork> DefaultLocalNetworks =
    [
        IPNetwork.Parse("127.0.0.0/8"),
        IPNetwork.Parse("::1/128"),
        IPNetwork.Parse("10.0.0.0/8"),
        IPNetwork.Parse("172.16.0.0/12"),
        IPNetwork.Parse("192.168.0.0/16"),
        IPNetwork.Parse("169.254.0.0/16"),
        IPNetwork.Parse("fc00::/7"),
        IPNetwork.Parse("fe80::/10"),
    ];

    public static bool TryParse(string? value, out IPNetwork network)
    {
        network = default;
        var text = value?.Trim();
        if (string.IsNullOrEmpty(text))
        {
            return false;
        }

        if (text.Contains('/', StringComparison.Ordinal))
        {
            return IPNetwork.TryParse(text, out network);
        }

        if (!IPAddress.TryParse(text, out var address))
        {
            return false;
        }

        address = Normalise(address);
        network = new IPNetwork(address, address.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork ? 32 : 128);
        return true;
    }

    public static IReadOnlyList<IPNetwork> ParseAll(IEnumerable<string> values) =>
        [.. values.Select(v => TryParse(v, out var n) ? (IPNetwork?)n : null).OfType<IPNetwork>()];

    public static IPAddress Normalise(IPAddress address) =>
        address.IsIPv4MappedToIPv6 ? address.MapToIPv4() : address;

    public static bool Contains(IReadOnlyList<IPNetwork> networks, IPAddress? address)
    {
        if (address is null)
        {
            return false;
        }

        var normalised = Normalise(address);
        return networks.Any(n => n.Contains(normalised));
    }
}
