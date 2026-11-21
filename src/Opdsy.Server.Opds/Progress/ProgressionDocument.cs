using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Opdsy.Server.Opds.Progress;

internal sealed record ProgressionDocument(DateTimeOffset Modified, double Progression, IReadOnlyList<string> References, byte[] Json);

internal static partial class ProgressionValidator
{
    public const int MaximumBytes = 16 * 1024;
    public const int MaximumReferences = 32;
    public const int MaximumReferenceLength = 2048;
    public const int MaximumTextLength = 1024;

    private static readonly JsonDocumentOptions ParseOptions = new() { MaxDepth = 32, AllowDuplicateProperties = false };

    private static readonly JsonWriterOptions WriteOptions = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    public static string? TryParse(ReadOnlyMemory<byte> body, out ProgressionDocument? document)
    {
        document = null;
        JsonDocument parsed;
        try
        {
            parsed = JsonDocument.Parse(body, ParseOptions);
        }
        catch (JsonException)
        {
            return "The body is not a valid JSON document.";
        }

        using (parsed)
        {
            var root = parsed.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return "The body must be a JSON object.";
            }

            var progression = 0d;
            IReadOnlyList<string> references = [];
            var locator = ReadiumLocator.Applies(root);
            var error = ReadModified(root, out var modified)
                ?? ValidateDevice(root, requireUri: !locator)
                ?? (locator ? ReadiumLocator.Read(root, out progression, out references) : ReadProgression(root, out progression))
                ?? ValidateTitle(root)
                ?? (locator ? null : ReadReferences(root, out references));
            if (error is not null)
            {
                return error;
            }

            var json = locator ? ReadiumLocator.Normalise(root, progression, references, WriteOptions) : Compact(root);
            document = new ProgressionDocument(modified, progression, references, json);
            return null;
        }
    }

    internal static bool TryParseDate(string value, out DateTimeOffset parsed)
    {
        parsed = default;
        var match = DateTimePattern().Match(value);
        if (!match.Success)
        {
            return false;
        }

        var fraction = match.Groups["fraction"].Value;
        var normalised = match.Groups["stamp"].Value.ToUpperInvariant()
            + (fraction.Length > 0 ? "." + fraction[..Math.Min(fraction.Length, 7)] : string.Empty)
            + match.Groups["zone"].Value.ToUpperInvariant();
        return DateTimeOffset.TryParseExact(
            normalised,
            ["yyyy-MM-dd'T'HH:mm:ssK", "yyyy-MM-dd'T'HH:mm:ss.FFFFFFFK"],
            CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal,
            out parsed);
    }

    private static string? ReadModified(JsonElement root, out DateTimeOffset modified)
    {
        modified = default;
        if (!root.TryGetProperty("modified", out var value) || value.ValueKind != JsonValueKind.String)
        {
            return "modified is required and must be a date-time string.";
        }

        return TryParseDate(value.GetString()!, out modified) ? null : "modified must be an RFC 3339 date-time with a time zone.";
    }

    private static string? ValidateDevice(JsonElement root, bool requireUri)
    {
        if (!root.TryGetProperty("device", out var device) || device.ValueKind != JsonValueKind.Object)
        {
            return "device is required and must be an object.";
        }

        if (!device.TryGetProperty("id", out var id) || id.ValueKind != JsonValueKind.String
            || id.GetString() is not { Length: > 0 and <= MaximumReferenceLength } identifier
            || (requireUri && !Uri.TryCreate(identifier, UriKind.Absolute, out _)))
        {
            return requireUri ? "device.id is required and must be an absolute URI." : "device.id is required.";
        }

        if (!device.TryGetProperty("name", out var name) || name.ValueKind != JsonValueKind.String
            || name.GetString() is not { Length: > 0 and <= MaximumTextLength })
        {
            return "device.name is required and must be a non-empty string.";
        }

        return null;
    }

    private static string? ReadProgression(JsonElement root, out double progression)
    {
        progression = 0;
        if (!root.TryGetProperty("progression", out var value) || value.ValueKind != JsonValueKind.Number || !value.TryGetDouble(out progression))
        {
            return "progression is required and must be a number.";
        }

        return double.IsFinite(progression) && progression is >= 0 and <= 1 ? null : "progression must be between 0 and 1.";
    }

    private static string? ValidateTitle(JsonElement root)
    {
        if (!root.TryGetProperty("title", out var title))
        {
            return null;
        }

        return title.ValueKind == JsonValueKind.String && title.GetString()!.Length <= MaximumTextLength
            ? null
            : "title must be a string.";
    }

    private static string? ReadReferences(JsonElement root, out IReadOnlyList<string> references)
    {
        references = [];
        if (!root.TryGetProperty("references", out var value))
        {
            return null;
        }

        if (value.ValueKind != JsonValueKind.Array || value.GetArrayLength() > MaximumReferences)
        {
            return $"references must be an array of at most {MaximumReferences.ToString(CultureInfo.InvariantCulture)} URI references.";
        }

        var list = new List<string>();
        foreach (var item in value.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.String || item.GetString() is not { Length: <= MaximumReferenceLength } reference
                || !Uri.TryCreate(reference, UriKind.RelativeOrAbsolute, out _))
            {
                return "Each item in references must be a URI reference.";
            }

            list.Add(reference);
        }

        references = list;
        return null;
    }

    private static byte[] Compact(JsonElement root)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream, WriteOptions))
        {
            root.WriteTo(writer);
        }

        return stream.ToArray();
    }

    [GeneratedRegex(@"^(?<stamp>[0-9]{4}-[0-9]{2}-[0-9]{2}[Tt][0-9]{2}:[0-9]{2}:[0-9]{2})(?:\.(?<fraction>[0-9]{1,9}))?(?<zone>[Zz]|[+-][0-9]{2}:[0-9]{2})$", RegexOptions.CultureInvariant, 1000)]
    private static partial Regex DateTimePattern();
}
