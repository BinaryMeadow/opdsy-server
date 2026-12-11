using System.Globalization;
using Markdig;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;
using YamlDotNet.Core;
using YamlDotNet.RepresentationModel;

namespace Opdsy.Server.Metadata.Text;

public sealed class MarkdownBookReader : IBookReader
{
    public IReadOnlyCollection<string> Extensions { get; } = [".md", ".markdown"];

    public string GetMediaType(string path) => MediaTypes.Markdown;

    public Task<BookReadResult> ReadAsync(string path, CancellationToken cancellationToken) =>
        Task.Run(() => new BookReadResult(Read(path), null), cancellationToken);

    public Task<byte[]?> ReadCoverAsync(string path, CancellationToken cancellationToken) => Task.FromResult<byte[]?>(null);

    internal static BookMetadata Parse(string text)
    {
        var (frontMatter, body) = SplitFrontMatter(text);
        var fields = frontMatter is null ? new Dictionary<string, YamlNode>(StringComparer.OrdinalIgnoreCase) : ParseYaml(frontMatter);
        var series = Scalar(fields, "series");
        return new BookMetadata
        {
            Title = Scalar(fields, "title") ?? FirstHeading(body),
            Subtitle = Scalar(fields, "subtitle"),
            Contributors = [.. List(fields, "author", "authors").Select(a => new BookContributor(a, ContributorRoles.Author))],
            Language = Scalar(fields, "language") ?? Scalar(fields, "lang"),
            Publisher = Scalar(fields, "publisher"),
            Description = DescriptionSanitiser.FromPlainText(Scalar(fields, "description") ?? Scalar(fields, "summary")),
            Published = Epub.EpubMetadataMapper.ParseDate(Scalar(fields, "date")),
            Subjects = [.. List(fields, "tags", "keywords", "categories").Select(t => new BookSubject(t))],
            Series = series is null ? null : new BookSeries(series, Position(Scalar(fields, "series_index") ?? Scalar(fields, "seriesIndex"))),
        };
    }

    private static BookMetadata Read(string path)
    {
        try
        {
            return Parse(TextHead.Read(path));
        }
        catch (Exception ex) when (ex is YamlException or IOException or ArgumentException or InvalidOperationException)
        {
            throw new InvalidBookException("The Markdown file could not be read.", ex);
        }
    }

    private static (string? FrontMatter, string Body) SplitFrontMatter(string text)
    {
        var content = text.TrimStart('\uFEFF');
        if (!content.StartsWith("---\n", StringComparison.Ordinal))
        {
            return (null, content);
        }

        var end = content.IndexOf("\n---", 3, StringComparison.Ordinal);
        var alternative = content.IndexOf("\n...", 3, StringComparison.Ordinal);
        if (end < 0 || (alternative >= 0 && alternative < end))
        {
            end = alternative;
        }

        if (end < 0)
        {
            return (null, content);
        }

        var bodyStart = content.IndexOf('\n', end + 1);
        return (content[4..(end + 1)], bodyStart < 0 ? "" : content[(bodyStart + 1)..]);
    }

    private static Dictionary<string, YamlNode> ParseYaml(string frontMatter)
    {
        var stream = new YamlStream();
        using (var reader = new StringReader(frontMatter))
        {
            stream.Load(reader);
        }

        var result = new Dictionary<string, YamlNode>(StringComparer.OrdinalIgnoreCase);
        if (stream.Documents.Count > 0 && stream.Documents[0].RootNode is YamlMappingNode mapping)
        {
            foreach (var (key, value) in mapping.Children)
            {
                if (key is YamlScalarNode { Value: { } name })
                {
                    result.TryAdd(name, value);
                }
            }
        }

        return result;
    }

    private static string? Scalar(Dictionary<string, YamlNode> fields, string key) =>
        fields.TryGetValue(key, out var node) && node is YamlScalarNode scalar ? BookFiles.Trim(scalar.Value) : null;

    private static List<string> List(Dictionary<string, YamlNode> fields, params string[] keys)
    {
        foreach (var key in keys)
        {
            if (!fields.TryGetValue(key, out var node))
            {
                continue;
            }

            var values = node switch
            {
                YamlScalarNode scalar => BookFiles.SplitList(scalar.Value, ',', ';'),
                YamlSequenceNode sequence => sequence.Children.Take(100).OfType<YamlScalarNode>().Select(s => BookFiles.Trim(s.Value)).OfType<string>(),
                _ => [],
            };
            return values.Distinct(StringComparer.Ordinal).ToList();
        }

        return [];
    }

    private static string? FirstHeading(string body)
    {
        var document = Markdown.Parse(body);
        var heading = document.Descendants<HeadingBlock>().FirstOrDefault(h => h.Level == 1);
        if (heading?.Inline is null)
        {
            return null;
        }

        return BookFiles.Trim(string.Concat(heading.Inline.Descendants<LiteralInline>().Select(l => l.Content.ToString())));
    }

    private static decimal? Position(string? value) =>
        decimal.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var position) && position is >= -999_999 and <= 999_999
            ? decimal.Round(position, 3)
            : null;
}
