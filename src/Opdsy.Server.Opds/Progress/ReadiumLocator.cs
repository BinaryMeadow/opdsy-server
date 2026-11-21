using System.Globalization;
using System.Text.Json;

namespace Opdsy.Server.Opds.Progress;

internal static class ReadiumLocator
{
    public static bool Applies(JsonElement root) =>
        !root.TryGetProperty("progression", out _)
        && root.TryGetProperty("locator", out var locator)
        && locator.ValueKind == JsonValueKind.Object;

    public static string? Read(JsonElement root, out double progression, out IReadOnlyList<string> references)
    {
        progression = 0;
        references = [];
        var locator = root.GetProperty("locator");
        if (!locator.TryGetProperty("locations", out var locations) || locations.ValueKind != JsonValueKind.Object
            || !locations.TryGetProperty("totalProgression", out var total) || total.ValueKind != JsonValueKind.Number
            || !total.TryGetDouble(out progression))
        {
            return "locator.locations.totalProgression is required and must be a number.";
        }

        if (!double.IsFinite(progression) || progression is < 0 or > 1)
        {
            return "locator.locations.totalProgression must be between 0 and 1.";
        }

        var href = locator.TryGetProperty("href", out var value) && value.ValueKind == JsonValueKind.String ? value.GetString()! : string.Empty;
        if (href.Length > ProgressionValidator.MaximumReferenceLength || !Uri.TryCreate(href, UriKind.RelativeOrAbsolute, out _))
        {
            return "locator.href must be a URI reference.";
        }

        references = PagePosition(locator, locations) is { } page
            ? ["#page=" + page.ToString(CultureInfo.InvariantCulture)]
            : href.Length > 0 ? [href] : [];
        return null;
    }

    public static byte[] Normalise(JsonElement root, double progression, IReadOnlyList<string> references, JsonWriterOptions options)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream, options))
        {
            writer.WriteStartObject();
            foreach (var property in root.EnumerateObject().Where(p => p.Name != "references"))
            {
                property.WriteTo(writer);
            }

            writer.WriteNumber("progression", progression);
            writer.WriteStartArray("references");
            foreach (var reference in references)
            {
                writer.WriteStringValue(reference);
            }

            writer.WriteEndArray();
            writer.WriteEndObject();
        }

        return stream.ToArray();
    }

    private static int? PagePosition(JsonElement locator, JsonElement locations)
    {
        var paged = locator.TryGetProperty("type", out var type) && type.ValueKind == JsonValueKind.String
            && (type.GetString()!.StartsWith("image/", StringComparison.OrdinalIgnoreCase)
                || string.Equals(type.GetString(), "application/pdf", StringComparison.OrdinalIgnoreCase));
        return paged && locations.TryGetProperty("position", out var position) && position.ValueKind == JsonValueKind.Number
            && position.TryGetInt32(out var page) && page > 0
            ? page
            : null;
    }
}
