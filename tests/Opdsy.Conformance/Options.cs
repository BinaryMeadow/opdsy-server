namespace Opdsy.Conformance;

internal sealed record Options(
    Uri BaseUrl,
    string? UserName,
    string? Password,
    string? JUnitPath,
    string SchemaCache,
    bool FetchOnly,
    IReadOnlyList<string> RequiredMediaTypes,
    string? AtomDump = null)
{
    public const string Usage = """
        Usage: opdsy-conformance --url <base url> [options]
               opdsy-conformance fetch-schemas [--schemas <dir>]

        Options:
          --url <url>          Base URL of the server under test.
          --user <name>        User name for HTTP Basic authentication.
          --password <value>   Password. Prefer the OPDSY_CONFORMANCE_PASSWORD environment variable.
          --junit <path>       Write results as JUnit XML.
          --schemas <dir>      Schema cache directory. Default: ~/.cache/opdsy-conformance/schemas.
          --require-media-types <list>
                               Comma-separated acquisition media types that must each be served by a publication.
          --atom-dump <dir>    Write every OPDS 1.2 Atom document fetched to this directory for RELAX NG validation.
        """;

    public static Options? Parse(IReadOnlyList<string> args)
    {
        var fetchOnly = args.Count > 0 && args[0] == "fetch-schemas";
        var values = ReadPairs(fetchOnly ? args.Skip(1).ToList() : args);
        if (values is null)
        {
            return null;
        }

        Uri? url = null;
        if (!fetchOnly && (!values.TryGetValue("--url", out var raw) || !Uri.TryCreate(raw, UriKind.Absolute, out url)))
        {
            return null;
        }

        return new Options(
            url ?? new Uri("http://localhost/"),
            values.GetValueOrDefault("--user"),
            values.GetValueOrDefault("--password") ?? Environment.GetEnvironmentVariable("OPDSY_CONFORMANCE_PASSWORD"),
            values.GetValueOrDefault("--junit"),
            values.GetValueOrDefault("--schemas") ?? DefaultSchemaCache(),
            fetchOnly,
            [.. (values.GetValueOrDefault("--require-media-types") ?? string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)],
            values.GetValueOrDefault("--atom-dump"));
    }

    private static Dictionary<string, string>? ReadPairs(IReadOnlyList<string> args)
    {
        if (args.Count % 2 != 0)
        {
            return null;
        }

        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        for (var i = 0; i < args.Count; i += 2)
        {
            if (!args[i].StartsWith("--", StringComparison.Ordinal))
            {
                return null;
            }

            values[args[i]] = args[i + 1];
        }

        return values;
    }

    private static string DefaultSchemaCache() =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".cache", "opdsy-conformance", "schemas");
}
