using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

var check = args.Contains("--check");
var sbom = Arguments.Option(args, "--sbom");
var version = Arguments.Option(args, "--version") ?? "0.0.0";
var positional = Arguments.Positional(args);
var output = Arguments.At(positional, 0, "THIRD-PARTY-NOTICES.md");
var depsFile = Arguments.At(positional, 1, "src/Opdsy.Server.Host/bin/Release/net10.0/Opdsy.Server.Host.deps.json");
var npmLock = Arguments.At(positional, 2, "web/admin/package-lock.json");

if (!File.Exists(depsFile))
{
    Console.Error.WriteLine($"{depsFile} not found. Build the host in Release first.");
    return 2;
}

var nuget = Notices.NuGetPackages(depsFile);
var npm = Notices.NpmPackages(npmLock);
var unknown = nuget.Concat(npm).Where(p => p.Licence == Notices.Unknown).Select(p => $"{p.Name} {p.Version}").ToList();
if (unknown.Count > 0)
{
    Console.Error.WriteLine($"No licence found for: {string.Join(", ", unknown)}");
    return 1;
}

if (sbom is not null)
{
    File.WriteAllText(sbom, Sbom.Render(version, nuget, npm, DateTimeOffset.UtcNow), new UTF8Encoding(false));
    Console.WriteLine($"Wrote {sbom}.");
    return 0;
}

var text = Notices.Render(nuget, npm);
if (check)
{
    var current = File.Exists(output) ? File.ReadAllText(output).ReplaceLineEndings("\n") : "";
    if (current != text)
    {
        Console.Error.WriteLine($"{output} is out of date. Run: dotnet run build/third-party-notices.cs");
        return 1;
    }

    Console.WriteLine($"{output} is up to date ({nuget.Count} NuGet and {npm.Count} npm packages).");
    return 0;
}

File.WriteAllText(output, text, new UTF8Encoding(false));
Console.WriteLine($"Wrote {output} ({nuget.Count} NuGet and {npm.Count} npm packages).");
return 0;

internal static class Arguments
{
    private static readonly string[] Valued = ["--sbom", "--version"];

    public static string? Option(string[] args, string name)
    {
        var index = Array.IndexOf(args, name);
        return index >= 0 && index + 1 < args.Length ? args[index + 1] : null;
    }

    public static string[] Positional(string[] args) =>
        [.. args.Where((a, i) => !a.StartsWith("--", StringComparison.Ordinal) && (i == 0 || !Valued.Contains(args[i - 1])))];

    public static string At(string[] values, int index, string fallback) => index < values.Length ? values[index] : fallback;
}

internal sealed record Package(string Name, string Version, string Licence, string? Copyright, string Url);

internal static partial class Notices
{
    public const string Unknown = "UNKNOWN";

    public static List<Package> NuGetPackages(string depsFile)
    {
        using var deps = JsonDocument.Parse(File.ReadAllText(depsFile));
        var root = Environment.GetEnvironmentVariable("NUGET_PACKAGES") is { Length: > 0 } configured
            ? configured
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".nuget", "packages");
        var packages = new List<Package>();
        foreach (var library in deps.RootElement.GetProperty("libraries").EnumerateObject())
        {
            if (library.Value.GetProperty("type").GetString() != "package")
            {
                continue;
            }

            var parts = library.Name.Split('/');
            packages.Add(FromNuspec(root, parts[0], parts[1]));
        }

        return [.. packages.OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase)];
    }

    public static List<Package> NpmPackages(string lockFile)
    {
        using var document = JsonDocument.Parse(File.ReadAllText(lockFile));
        var modules = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(lockFile))!, "node_modules");
        var packages = new List<Package>();
        foreach (var entry in document.RootElement.GetProperty("packages").EnumerateObject())
        {
            if (entry.Name.Length == 0 || (entry.Value.TryGetProperty("dev", out var dev) && dev.GetBoolean()))
            {
                continue;
            }

            var name = entry.Name[(entry.Name.LastIndexOf("node_modules/", StringComparison.Ordinal) + "node_modules/".Length)..];
            var version = entry.Value.TryGetProperty("version", out var v) ? v.GetString() ?? "" : "";
            var licence = entry.Value.TryGetProperty("license", out var l) ? l.GetString() ?? Unknown : Unknown;
            var copyright = CopyrightFromFiles(Path.Combine(modules, entry.Name["node_modules/".Length..]));
            packages.Add(new Package(name, version, licence, copyright, $"https://www.npmjs.com/package/{name}/v/{version}"));
        }

        return [.. packages.DistinctBy(p => (p.Name, p.Version)).OrderBy(p => p.Name, StringComparer.Ordinal)];
    }

    public static string Render(IReadOnlyList<Package> nuget, IReadOnlyList<Package> npm)
    {
        var text = new StringBuilder();
        text.Append("# Third-party notices\n\n");
        text.Append("OPDSy Server includes the third-party packages listed below. Each is used under the licence shown; the licence texts are available from the linked package pages and inside each package. This file is generated by `dotnet run build/third-party-notices.cs` from the host build's dependency manifest and the admin UI's lock file, and the quality gate fails when it is out of date.\n\n");
        text.Append("The .NET runtime and ASP.NET Core shared frameworks are licensed by the .NET Foundation and Microsoft under the MIT licence.\n\n");
        Section(text, "NuGet packages", nuget);
        Section(text, "npm packages in the admin UI", npm);
        return text.ToString().TrimEnd('\n') + "\n";
    }

    private static void Section(StringBuilder text, string title, IReadOnlyList<Package> packages)
    {
        text.Append("## ").Append(title).Append("\n\n");
        foreach (var package in packages)
        {
            text.Append("- [").Append(package.Name).Append(' ').Append(package.Version).Append("](").Append(package.Url).Append("): ").Append(package.Licence);
            if (package.Copyright is { Length: > 0 } copyright)
            {
                text.Append(". ").Append(Escape(copyright));
            }

            text.Append('\n');
        }

        text.Append('\n');
    }

    private static Package FromNuspec(string root, string id, string version)
    {
        var directory = Path.Combine(root, id.ToLowerInvariant(), version.ToLowerInvariant());
        var url = $"https://www.nuget.org/packages/{id}/{version}";
        var nuspec = Directory.Exists(directory) ? Directory.GetFiles(directory, "*.nuspec").FirstOrDefault() : null;
        if (nuspec is null)
        {
            return new Package(id, version, Unknown, null, url);
        }

        var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null };
        using var reader = XmlReader.Create(nuspec, settings);
        var metadata = XDocument.Load(reader).Root!.Elements().First(e => e.Name.LocalName == "metadata");
        string? Value(string name) => metadata.Elements().FirstOrDefault(e => e.Name.LocalName == name)?.Value.Trim();
        var license = metadata.Elements().FirstOrDefault(e => e.Name.LocalName == "license");
        var licence = license switch
        {
            { } element when (string?)element.Attribute("type") == "expression" => element.Value.Trim(),
            { } element when (string?)element.Attribute("type") == "file" => $"see {element.Value.Trim()} in the package",
            _ => Value("licenseUrl") is { Length: > 0 } licenseUrl ? $"see {licenseUrl}" : Unknown,
        };
        var copyright = Value("copyright") is { Length: > 0 } stated ? stated : CopyrightFromFiles(directory);
        return new Package(id, version, licence, copyright, url);
    }

    private static string? CopyrightFromFiles(string directory)
    {
        if (!Directory.Exists(directory))
        {
            return null;
        }

        foreach (var file in Directory.GetFiles(directory).Where(f => Path.GetFileName(f).StartsWith("LICEN", StringComparison.OrdinalIgnoreCase)).Order(StringComparer.Ordinal))
        {
            var line = File.ReadLines(file).Select(l => l.Trim()).FirstOrDefault(l => CopyrightLine().IsMatch(l));
            if (line is not null)
            {
                return line;
            }
        }

        return null;
    }

    private static string Escape(string value) =>
        MarkdownSpecial().Replace(Whitespace().Replace(Bracketed().Replace(value, ""), " ").Trim(), m => "\\" + m.Value)
            .Replace('\u2013', '-').Replace('\u2014', '-');

    [GeneratedRegex(@"^(Copyright|\(c\)|©)\s", RegexOptions.IgnoreCase)]
    private static partial Regex CopyrightLine();

    [GeneratedRegex(@"[\\`*_\[\]<>|#]")]
    private static partial Regex MarkdownSpecial();

    [GeneratedRegex(@"\s*<[^>]*>")]
    private static partial Regex Bracketed();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Whitespace();
}

internal static class Sbom
{
    public static string Render(string version, IReadOnlyList<Package> nuget, IReadOnlyList<Package> npm, DateTimeOffset created)
    {
        var buffer = new MemoryStream();
        using (var json = new Utf8JsonWriter(buffer, new JsonWriterOptions { Indented = true }))
        {
            json.WriteStartObject();
            json.WriteString("spdxVersion", "SPDX-2.3");
            json.WriteString("dataLicense", "CC0-1.0");
            json.WriteString("SPDXID", "SPDXRef-DOCUMENT");
            json.WriteString("name", $"opdsy-server-{version}");
            json.WriteString("documentNamespace", $"https://github.com/BinaryMeadow/opdsy-server/spdx/{version}/{Guid.NewGuid()}");
            json.WriteStartObject("creationInfo");
            json.WriteString("created", created.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", System.Globalization.CultureInfo.InvariantCulture));
            json.WriteStartArray("creators");
            json.WriteStringValue("Tool: opdsy-server build/third-party-notices.cs");
            json.WriteEndArray();
            json.WriteEndObject();
            json.WriteStartArray("packages");
            WritePackage(json, "SPDXRef-opdsy-server", "opdsy-server", version, "Apache-2.0", $"pkg:github/BinaryMeadow/opdsy-server@{version}");
            foreach (var package in nuget)
            {
                WritePackage(json, Id("nuget", package), package.Name, package.Version, package.Licence, $"pkg:nuget/{package.Name}@{package.Version}");
            }

            foreach (var package in npm)
            {
                WritePackage(json, Id("npm", package), package.Name, package.Version, package.Licence, $"pkg:npm/{Uri.EscapeDataString(package.Name).Replace("%2F", "/", StringComparison.Ordinal)}@{package.Version}");
            }

            json.WriteEndArray();
            json.WriteStartArray("relationships");
            WriteRelationship(json, "SPDXRef-DOCUMENT", "DESCRIBES", "SPDXRef-opdsy-server");
            foreach (var package in nuget)
            {
                WriteRelationship(json, "SPDXRef-opdsy-server", "DEPENDS_ON", Id("nuget", package));
            }

            foreach (var package in npm)
            {
                WriteRelationship(json, "SPDXRef-opdsy-server", "DEPENDS_ON", Id("npm", package));
            }

            json.WriteEndArray();
            json.WriteEndObject();
        }

        return Encoding.UTF8.GetString(buffer.ToArray()) + "\n";
    }

    private static string Id(string ecosystem, Package package) =>
        $"SPDXRef-{ecosystem}-{Regex.Replace($"{package.Name}-{package.Version}", "[^A-Za-z0-9.-]", "-")}";

    private static void WritePackage(Utf8JsonWriter json, string id, string name, string version, string licence, string purl)
    {
        json.WriteStartObject();
        json.WriteString("SPDXID", id);
        json.WriteString("name", name);
        json.WriteString("versionInfo", version);
        json.WriteString("downloadLocation", "NOASSERTION");
        json.WriteBoolean("filesAnalyzed", false);
        json.WriteString("licenseConcluded", "NOASSERTION");
        json.WriteString("licenseDeclared", licence.StartsWith("see ", StringComparison.Ordinal) ? "NOASSERTION" : licence);
        json.WriteStartArray("externalRefs");
        json.WriteStartObject();
        json.WriteString("referenceCategory", "PACKAGE-MANAGER");
        json.WriteString("referenceType", "purl");
        json.WriteString("referenceLocator", purl);
        json.WriteEndObject();
        json.WriteEndArray();
        json.WriteEndObject();
    }

    private static void WriteRelationship(Utf8JsonWriter json, string from, string type, string to)
    {
        json.WriteStartObject();
        json.WriteString("spdxElementId", from);
        json.WriteString("relationshipType", type);
        json.WriteString("relatedSpdxElement", to);
        json.WriteEndObject();
    }
}
