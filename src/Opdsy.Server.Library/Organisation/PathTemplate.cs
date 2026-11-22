using System.Diagnostics.CodeAnalysis;
using System.Text;

namespace Opdsy.Server.Library.Organisation;

public sealed class PathTemplate
{
    public const int MaxLength = 500;
    public const int MaxSegments = 10;
    public const int MaxFallbacks = 10;

    public static readonly IReadOnlyList<string> Placeholders = ["author", "series", "title", "year", "language", "format"];

    private readonly IReadOnlyList<IReadOnlyList<Token>> segments;
    private readonly bool isFileTemplate;
    private IReadOnlyList<PathTemplate> fallbacks = [];

    private PathTemplate(string text, IReadOnlyList<IReadOnlyList<Token>> segments, bool isFileTemplate)
    {
        Text = text;
        this.segments = segments;
        this.isFileTemplate = isFileTemplate;
    }

    public string Text { get; }

    public IReadOnlyList<PathTemplate> Fallbacks => fallbacks;

    public PathTemplate WithFallbacks(IEnumerable<PathTemplate> alternatives)
    {
        ArgumentNullException.ThrowIfNull(alternatives);
        return new PathTemplate(Text, segments, isFileTemplate) { fallbacks = [.. alternatives.Select(a => a.WithFallbacks([]))] };
    }

    public bool IsComplete(OrganisationFields fields)
    {
        ArgumentNullException.ThrowIfNull(fields);
        return segments.SelectMany(s => s).Where(t => t.IsPlaceholder).All(t => fields.HasValue(t.Text) && SafePathSegment.Sanitise(fields.Value(t.Text) ?? "", "").Length > 0);
    }

    public PathTemplate Choose(OrganisationFields fields) =>
        fallbacks.Count == 0 || IsComplete(fields) ? this : fallbacks.FirstOrDefault(f => f.IsComplete(fields)) ?? fallbacks[^1];

    public static PathTemplate Parse(string? template, bool isFileTemplate = true) =>
        TryParse(template, isFileTemplate, out var parsed, out var error) ? parsed : throw new ArgumentException(error, nameof(template));

    public static bool TryParse(string? template, bool isFileTemplate, [NotNullWhen(true)] out PathTemplate? parsed, [NotNullWhen(false)] out string? error)
    {
        parsed = null;
        error = CheckShape(template);
        if (error is not null)
        {
            return false;
        }

        var raw = template!.Trim();
        var result = new List<IReadOnlyList<Token>>();
        foreach (var segment in raw.Split('/'))
        {
            if (Tokenise(segment, out var tokens) is { } segmentError)
            {
                error = segmentError;
                return false;
            }

            result.Add(tokens);
        }

        if (isFileTemplate && !result[^1].Any(t => t.IsPlaceholder && t.Text == "title"))
        {
            error = "The last segment of a template must contain {title}.";
            return false;
        }

        parsed = new PathTemplate(raw, result, isFileTemplate);
        return true;
    }

    public IReadOnlyList<string> Expand(OrganisationFields fields)
    {
        ArgumentNullException.ThrowIfNull(fields);
        var chosen = Choose(fields);
        return ReferenceEquals(chosen, this) ? ExpandOwn(fields) : chosen.ExpandOwn(fields);
    }

    private List<string> ExpandOwn(OrganisationFields fields)
    {
        var expanded = new List<string>(segments.Count);
        for (var i = 0; i < segments.Count; i++)
        {
            var isLast = isFileTemplate && i == segments.Count - 1;
            if (ExpandSegment(segments[i], fields) is { } value && SafePathSegment.Sanitise(value, "") is { Length: > 0 } safe)
            {
                expanded.Add(safe);
            }
            else if (isLast)
            {
                expanded.Add(SafePathSegment.Fallback);
            }
        }

        return expanded;
    }

    public IReadOnlyList<string> ExpandFolders(OrganisationFields fields)
    {
        var expanded = Expand(fields);
        return isFileTemplate ? [.. expanded.Take(expanded.Count - 1)] : expanded;
    }

    private static string? CheckShape(string? template)
    {
        if (string.IsNullOrWhiteSpace(template))
        {
            return "A template must not be empty.";
        }

        var raw = template.Trim();
        if (raw.Length > MaxLength)
        {
            return $"A template must not be longer than {MaxLength} characters.";
        }

        if (raw.Contains('\\', StringComparison.Ordinal) || raw.Any(char.IsControl))
        {
            return "A template must use '/' between segments and must not contain backslashes or control characters.";
        }

        var parts = raw.Split('/');
        if (parts.Length > MaxSegments)
        {
            return $"A template must not have more than {MaxSegments} segments.";
        }

        return parts.Any(p => p.Trim().Length == 0 || p.Trim() is "." or "..")
            ? "A template must not start or end with '/', and its segments must not be empty, '.' or '..'."
            : null;
    }

    private static string? Tokenise(string segment, out List<Token> tokens)
    {
        tokens = [];
        var literal = new StringBuilder();
        var index = 0;
        while (index < segment.Length)
        {
            var c = segment[index];
            if (c == '}')
            {
                return "A template has a '}' without a matching '{'.";
            }

            if (c != '{')
            {
                literal.Append(c);
                index++;
                continue;
            }

            var end = segment.IndexOf('}', index + 1);
            if (end < 0)
            {
                return "A template has a '{' without a matching '}'.";
            }

            var name = segment[(index + 1)..end];
            if (!Placeholders.Contains(name))
            {
                return $"Unknown placeholder '{{{name}}}'. Use {string.Join(", ", Placeholders.Select(p => "{" + p + "}"))}.";
            }

            Flush(literal, tokens);
            tokens.Add(new Token(true, name));
            index = end + 1;
        }

        Flush(literal, tokens);
        return null;
    }

    private static void Flush(StringBuilder literal, List<Token> tokens)
    {
        if (literal.Length > 0)
        {
            tokens.Add(new Token(false, literal.ToString()));
            literal.Clear();
        }
    }

    private static string? ExpandSegment(IReadOnlyList<Token> tokens, OrganisationFields fields)
    {
        var builder = new StringBuilder();
        var placeholders = 0;
        var filled = 0;
        foreach (var token in tokens)
        {
            if (!token.IsPlaceholder)
            {
                builder.Append(token.Text);
                continue;
            }

            placeholders++;
            if (fields.Value(token.Text) is { } value)
            {
                filled++;
                builder.Append(value);
            }
        }

        return placeholders > 0 && filled == 0 ? null : builder.ToString();
    }

    private sealed record Token(bool IsPlaceholder, string Text);
}
