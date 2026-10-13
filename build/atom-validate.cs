using System.ComponentModel;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;

var dump = args.Length > 0 ? args[0] : "artifacts/atom";
var cache = args.Length > 1 ? args[1] : Path.Combine("tools", "cache");

if (!AtomValidation.JavaAvailable())
{
    await Console.Out.WriteLineAsync("SKIP: Java was not found, so the OPDS 1.2 Atom documents were not validated against the RFC 4287 RELAX NG schema. Install a Java runtime to run this step.");
    return 0;
}

var documents = Directory.Exists(dump) ? Directory.GetFiles(dump, "*.xml").Order(StringComparer.Ordinal).ToArray() : [];
if (documents.Length == 0)
{
    await Console.Error.WriteLineAsync($"No Atom documents found in {dump}; the conformance suite did not dump any.");
    return 1;
}

Directory.CreateDirectory(cache);
using var http = new HttpClient { Timeout = TimeSpan.FromMinutes(2) };
var jing = await AtomValidation.FetchAsync(http, cache, AtomValidation.Jing);
var rfc = await AtomValidation.FetchAsync(http, cache, AtomValidation.Rfc);
var schema = Path.Combine(cache, "atom.rnc");
await File.WriteAllTextAsync(schema, AtomValidation.ExtractSchema(await File.ReadAllLinesAsync(rfc)), new UTF8Encoding(false));

var exit = AtomValidation.Run("java", ["-jar", jing, "-c", schema, .. documents], out var output);
await Console.Out.WriteAsync(output);
if (exit != 0)
{
    await Console.Error.WriteLineAsync($"jing found RFC 4287 schema errors in the documents in {dump}.");
    return 1;
}

await Console.Out.WriteLineAsync($"{documents.Length} OPDS 1.2 Atom documents are valid against the RFC 4287 RELAX NG schema.");
return 0;

internal sealed record PinnedFile(string Name, Uri Source, string Sha256);

internal static class AtomValidation
{
    public static readonly PinnedFile Jing = new(
        "jing-20241231.jar",
        new Uri("https://repo1.maven.org/maven2/org/relaxng/jing/20241231/jing-20241231.jar"),
        "ea5e9026244d977e607d8b52212d6871498ece51939f9c49d0e7a77aad91133a");

    public static readonly PinnedFile Rfc = new(
        "rfc4287.txt",
        new Uri("https://www.rfc-editor.org/rfc/rfc4287.txt"),
        "3bd71d76289560c9e860151f39cebbdc402cfd8b788a62048d8dc42824f2d89c");

    public static bool JavaAvailable()
    {
        try
        {
            return Run("java", ["-version"], out _) == 0;
        }
        catch (Win32Exception)
        {
            return false;
        }
    }

    public static async Task<string> FetchAsync(HttpClient http, string cache, PinnedFile file)
    {
        var path = Path.Combine(cache, file.Name);
        if (File.Exists(path) && Hash(await File.ReadAllBytesAsync(path)) == file.Sha256)
        {
            return path;
        }

        await Console.Out.WriteLineAsync($"Fetching {file.Source}");
        byte[] data;
        try
        {
            data = await http.GetByteArrayAsync(file.Source);
        }
        catch (HttpRequestException ex)
        {
            throw new InvalidOperationException($"{file.Name} is not cached in {cache} and could not be fetched from {file.Source}: {ex.Message}", ex);
        }

        var actual = Hash(data);
        if (actual != file.Sha256)
        {
            throw new InvalidOperationException($"{file.Source} has SHA-256 {actual}, expected the pinned {file.Sha256}.");
        }

        await File.WriteAllBytesAsync(path, data);
        return path;
    }

    public static string ExtractSchema(IEnumerable<string> lines)
    {
        var schema = new StringBuilder();
        var inside = false;
        foreach (var raw in lines)
        {
            var line = raw.Replace("\f", string.Empty, StringComparison.Ordinal);
            inside |= line.StartsWith("   # -*- rnc -*-", StringComparison.Ordinal);
            if (inside && !line.StartsWith("Nottingham & Sayre", StringComparison.Ordinal) && !line.StartsWith("RFC 4287 ", StringComparison.Ordinal))
            {
                schema.Append(line).Append('\n');
            }

            inside &= !line.StartsWith("   # EOF", StringComparison.Ordinal);
        }

        return schema.Length == 0 ? throw new InvalidOperationException("The RELAX NG schema was not found in RFC 4287.") : schema.ToString();
    }

    public static int Run(string command, IEnumerable<string> arguments, out string output)
    {
        var start = new ProcessStartInfo(command) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        foreach (var argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        using var process = Process.Start(start)!;
        var error = process.StandardError.ReadToEndAsync();
        output = process.StandardOutput.ReadToEnd() + error.GetAwaiter().GetResult();
        process.WaitForExit();
        return process.ExitCode;
    }

    private static string Hash(byte[] data) => Convert.ToHexStringLower(SHA256.HashData(data));
}
