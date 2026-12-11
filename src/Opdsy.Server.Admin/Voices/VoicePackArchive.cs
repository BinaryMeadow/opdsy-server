using System.IO.Compression;
using System.Text.Json;

namespace Opdsy.Server.Admin.Voices;

internal static class VoicePackArchive
{
    public const string ManifestName = "manifest.json";
    private const long MaxEntryBytes = 400L * 1024 * 1024;
    private const long MaxExtractedBytes = 640L * 1024 * 1024;
    private const int BufferSize = 81920;

    private static readonly string[] RequiredFiles =
    [
        ManifestName,
        "models/flow_lm_main.onnx",
        "models/flow_lm_flow.onnx",
        "models/mimi_encoder.onnx",
        "models/mimi_decoder.onnx",
        "models/text_conditioner.onnx",
        "models/tokenizer.model",
    ];

    private static readonly string[] OptionalFiles = ["MODEL_LICENSE.txt", "ENGINE_LICENSE.txt", "NOTICE.md"];
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public static bool IsInstalled(string directory) =>
        RequiredFiles.All(file => File.Exists(Path.Join(directory, file)));

    public static PocketManifest? ReadManifest(string directory)
    {
        var path = Path.Join(directory, ManifestName);
        return File.Exists(path) ? Validate(JsonSerializer.Deserialize<PocketManifest>(File.ReadAllBytes(path), Json)) : null;
    }

    public static async Task<bool> ExtractAsync(string archive, string staging, CancellationToken cancellationToken)
    {
        await using var zip = await ZipFile.OpenReadAsync(archive, cancellationToken);
        var written = new HashSet<string>(StringComparer.Ordinal);
        long total = 0;
        foreach (var entry in zip.Entries)
        {
            var name = entry.FullName;
            if (!RequiredFiles.Contains(name, StringComparer.Ordinal) && !OptionalFiles.Contains(name, StringComparer.Ordinal))
            {
                continue;
            }

            total += entry.Length;
            if (entry.Length > MaxEntryBytes || total > MaxExtractedBytes || !written.Add(name))
            {
                return false;
            }

            if (EntryTarget(staging, name) is not { } target)
            {
                return false;
            }

            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            if (!await CopyAsync(entry, target, cancellationToken))
            {
                return false;
            }
        }

        return RequiredFiles.All(written.Contains) && ReadManifest(staging) is not null;
    }

    internal static string? EntryTarget(string staging, string name)
    {
        var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(staging)) + Path.DirectorySeparatorChar;
        var target = Path.GetFullPath(Path.Join(root, name.Replace('/', Path.DirectorySeparatorChar)));
        return target.StartsWith(root, StringComparison.Ordinal) ? target : null;
    }

    private static async Task<bool> CopyAsync(ZipArchiveEntry entry, string target, CancellationToken cancellationToken)
    {
        await using var source = await entry.OpenAsync(cancellationToken);
        await using var output = new FileStream(target, FileMode.CreateNew, FileAccess.Write, FileShare.None, BufferSize, useAsync: true);
        var buffer = new byte[BufferSize];
        long copied = 0;
        int read;
        while ((read = await source.ReadAsync(buffer, cancellationToken)) > 0)
        {
            copied += read;
            if (copied > entry.Length)
            {
                return false;
            }

            await output.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
        }

        return copied == entry.Length;
    }

    private static PocketManifest? Validate(PocketManifest? manifest) =>
        manifest is { Format: 1, Temperature: > 0 and <= 2, LsdSteps: >= 1 and <= 16, Threads: >= 1 and <= 16 }
        && string.Equals(manifest.Precision, "fp32", StringComparison.Ordinal)
            ? manifest
            : null;
}
