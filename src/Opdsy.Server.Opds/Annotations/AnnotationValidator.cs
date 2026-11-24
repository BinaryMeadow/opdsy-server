using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Opdsy.Server.Opds.Annotations;

internal sealed record AnnotationDocument(string Id, string Motivation, DateTimeOffset Created, DateTimeOffset Modified, string Scope, JsonObject Json);

internal static class AnnotationValidator
{
    public const int MaximumBytes = 32 * 1024;
    public const int MaximumNoteLength = 10_000;
    public const string Context = "http://www.w3.org/ns/anno.jsonld";
    public const string UrnPrefix = "urn:uuid:";

    private static readonly string[] Motivations = ["highlighting", "commenting", "bookmarking"];

    public static string IdFor(Guid id) => UrnPrefix + id.ToString("D", CultureInfo.InvariantCulture);

    public static string? TryParse(ReadOnlySpan<byte> body, Guid expectedId, out AnnotationDocument? document)
    {
        document = null;
        var error = ParseRoot(body, out var root) ?? ValidateHeader(root!, IdFor(expectedId));
        if (error is not null)
        {
            return error;
        }

        string? scope = null;
        string? motivation = null;
        error = ParseTimes(root!, out var created, out var modified) ?? ValidateTarget(root!, out scope) ?? ValidateBody(root!, out motivation);
        if (error is not null)
        {
            return error;
        }

        root!["id"] = IdFor(expectedId);
        root["motivation"] = motivation;
        root["created"] = Format(created);
        root["modified"] = Format(modified);
        document = new AnnotationDocument(IdFor(expectedId), motivation!, created, modified, scope!, root);
        return null;
    }

    private static string? ParseRoot(ReadOnlySpan<byte> bytes, out JsonObject? root)
    {
        root = null;
        try
        {
            root = JsonNode.Parse(bytes) as JsonObject;
            return root is null ? "The annotation must be a JSON object." : null;
        }
        catch (JsonException)
        {
            return "The annotation is not valid JSON.";
        }
    }

    private static string? ValidateHeader(JsonObject root, string id)
    {
        if (!HasContext(root["@context"]))
        {
            return $"@context must be {Context}.";
        }

        if (Text(root, "type") != "Annotation")
        {
            return "type must be Annotation.";
        }

        return string.Equals(Text(root, "id"), id, StringComparison.OrdinalIgnoreCase)
            ? null
            : $"id must be {id}, matching the request URL.";
    }

    private static string? ParseTimes(JsonObject root, out DateTimeOffset created, out DateTimeOffset modified)
    {
        modified = default;
        if (Time(root, "created") is not { } first)
        {
            created = default;
            return "created must be an ISO 8601 date and time.";
        }

        created = first;
        if (root["modified"] is null)
        {
            modified = first;
            return null;
        }

        if (Time(root, "modified") is not { } last)
        {
            return "modified must be an ISO 8601 date and time.";
        }

        modified = last;
        return null;
    }

    private static string? ValidateTarget(JsonObject root, out string? scope)
    {
        scope = null;
        if (root["target"] is not JsonObject target)
        {
            return "target must be an object.";
        }

        if (Text(target, "scope") is not { Length: > 0 and <= 512 } value)
        {
            return "target.scope must hold the publication identifier.";
        }

        scope = value;
        return target["selector"] is null or JsonArray ? null : "target.selector must be an array.";
    }

    private static string? ValidateBody(JsonObject root, out string? motivation)
    {
        motivation = null;
        var note = root["body"];
        if (note is not null && !IsTextualBody(note))
        {
            return $"body must be a TextualBody with a value of at most {MaximumNoteLength} characters.";
        }

        var value = Text(root, "motivation") ?? (note is null ? "highlighting" : "commenting");
        if (!Motivations.Contains(value))
        {
            return "motivation must be highlighting, commenting or bookmarking.";
        }

        motivation = value;
        return null;
    }

    public static string Format(DateTimeOffset value) => value.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture);

    private static bool IsTextualBody(JsonNode body) =>
        body is JsonObject note
        && Text(note, "type") == "TextualBody"
        && Text(note, "value") is { Length: <= MaximumNoteLength };

    private static bool HasContext(JsonNode? node) => node switch
    {
        JsonValue value => IsContext(value),
        JsonArray array => array.Any(item => item is JsonValue value && IsContext(value)),
        _ => false,
    };

    private static bool IsContext(JsonValue value) => value.TryGetValue<string>(out var text) && text == Context;

    private static string? Text(JsonObject node, string name) =>
        node[name] is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;

    private static DateTimeOffset? Time(JsonObject node, string name) =>
        Text(node, name) is { } text && DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var value)
            ? value.ToUniversalTime()
            : null;
}
