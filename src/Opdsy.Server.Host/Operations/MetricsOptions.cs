using Microsoft.Extensions.Options;

namespace Opdsy.Server.Host.Operations;

public sealed class MetricsOptions
{
    public const string SectionName = "Opdsy:Metrics";
    public const string DefaultPath = "/metrics";
    public const int MinimumTokenLength = 16;

    public bool Enabled { get; set; }

    public string Path { get; set; } = DefaultPath;

    public string? Token { get; set; }
}

public sealed class MetricsOptionsValidator : IValidateOptions<MetricsOptions>
{
    private static readonly string[] ReservedPrefixes = ["/api", "/opds", "/admin", "/health", "/branding"];

    public ValidateOptionsResult Validate(string? name, MetricsOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (!options.Enabled)
        {
            return ValidateOptionsResult.Success;
        }

        var failures = new List<string>();
        if (options.Token is not { Length: >= MetricsOptions.MinimumTokenLength } || options.Token.Any(char.IsWhiteSpace))
        {
            failures.Add($"Opdsy:Metrics:Token must be at least {MetricsOptions.MinimumTokenLength} characters with no spaces when metrics are enabled.");
        }

        if (!options.Path.StartsWith('/') || options.Path.Length < 2 || options.Path.Any(c => char.IsWhiteSpace(c) || c is '?' or '#')
            || ReservedPrefixes.Any(p => options.Path.StartsWith(p, StringComparison.OrdinalIgnoreCase)))
        {
            failures.Add("Opdsy:Metrics:Path must start with '/' and must not use a path the server already serves.");
        }

        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }
}
