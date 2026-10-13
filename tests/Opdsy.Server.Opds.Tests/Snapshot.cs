using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Opdsy.Server.Opds.Tests;

internal static class Snapshot
{
    private const string AcceptVariable = "OPDSY_ACCEPT_SNAPSHOTS";

    private static readonly JsonSerializerOptions Indented = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public static Task MatchJsonAsync(string json, string name, [CallerFilePath] string sourceFile = "") =>
        MatchAsync(Normalise(json), name, "json", sourceFile);

    public static Task MatchXmlAsync(string xml, string name, [CallerFilePath] string sourceFile = "") =>
        MatchAsync(Lf(xml.Replace("http://localhost", "{origin}", StringComparison.Ordinal)).TrimEnd('\n') + "\n", name, "xml", sourceFile);

    private static async Task MatchAsync(string normalised, string name, string extension, string sourceFile)
    {
        var directory = Path.Combine(Path.GetDirectoryName(sourceFile)!, "Snapshots");
        var stem = Path.Combine(directory, $"{Path.GetFileNameWithoutExtension(sourceFile)}.{name}");
        var verified = stem + ".verified." + extension;
        var received = stem + ".received." + extension;
        if (File.Exists(verified) && string.Equals(Lf(await File.ReadAllTextAsync(verified)), normalised, StringComparison.Ordinal))
        {
            File.Delete(received);
            return;
        }

        Directory.CreateDirectory(directory);
        if (Environment.GetEnvironmentVariable(AcceptVariable) == "1")
        {
            await File.WriteAllTextAsync(verified, normalised, new UTF8Encoding(false));
            return;
        }

        await File.WriteAllTextAsync(received, normalised, new UTF8Encoding(false));
        Assert.Fail($"Snapshot {name} does not match {verified}. Review {received} and rename it to accept the change, or run with {AcceptVariable}=1.");
    }

    internal static string Normalise(string json)
    {
        var node = JsonNode.Parse(json) ?? throw new InvalidOperationException("Snapshot content must be JSON.");
        var text = node.ToJsonString(Indented).Replace("http://localhost", "{origin}", StringComparison.Ordinal);
        return Lf(text).TrimEnd('\n') + "\n";
    }

    private static string Lf(string value) => value.Replace("\r\n", "\n", StringComparison.Ordinal);
}
