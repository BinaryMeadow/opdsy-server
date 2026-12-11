using System.Text.Json;

namespace Opdsy.Server.Metadata.Online.Providers;

public sealed class OpenLibraryProvider : IMetadataProvider, IAuthorMetadataProvider
{
    private const string Api = "https://openlibrary.org";
    private const string SearchFields = "key,title,subtitle,author_name,first_publish_year,isbn,publisher,language,cover_i,subject,ratings_average,ratings_count";

    public MetadataProviderInfo Info { get; } = new()
    {
        Id = MetadataProviderIds.OpenLibrary,
        Name = "Open Library",
        Capabilities = ProviderCapabilities.IsbnLookup | ProviderCapabilities.TitleSearch | ProviderCapabilities.Covers | ProviderCapabilities.AuthorBiography | ProviderCapabilities.AuthorPhoto,
        MediaKinds = MediaKinds.Book | MediaKinds.Audiobook,
        ApiHosts = ["openlibrary.org"],
        ImageHosts = ["covers.openlibrary.org", "archive.org", ".archive.org"],
        MinimumInterval = TimeSpan.FromMilliseconds(400),
        Attribution = "Metadata from Open Library (openlibrary.org), Internet Archive.",
        TermsUrl = new Uri("https://openlibrary.org/developers/api"),
    };

    public async Task<IReadOnlyList<MetadataCandidate>> SearchAsync(MetadataQuery query, ProviderContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        ArgumentNullException.ThrowIfNull(context);
        if (query.Isbn is not null)
        {
            var edition = await EditionAsync(query.Isbn, context, cancellationToken);
            if (edition is not null)
            {
                return [edition];
            }
        }

        if (!query.HasSearchTerms)
        {
            return [];
        }

        var byAuthor = string.IsNullOrWhiteSpace(query.FreeText) && query.Authors.Count > 0;
        var url = string.IsNullOrWhiteSpace(query.FreeText)
            ? $"{Api}/search.json?title={ProviderValues.Escape(query.SearchText)}"
            : $"{Api}/search.json?q={ProviderValues.Escape(query.SearchText)}";
        var results = await SearchDocsAsync(byAuthor ? $"{url}&author={ProviderValues.Escape(query.Authors[0])}" : url, query, context, cancellationToken);
        if (byAuthor && !CandidateScorer.FindsTitle(query.SearchText, results))
        {
            var byTitle = await SearchDocsAsync(url, query, context, cancellationToken);
            var known = byTitle.Select(r => r.CandidateId).ToHashSet(StringComparer.Ordinal);
            results = [.. byTitle, .. results.Where(r => known.Add(r.CandidateId))];
        }

        for (var i = 0; i < Math.Min(2, results.Count); i++)
        {
            var work = await WorkAsync(results[i].CandidateId, context, cancellationToken);
            if (work is { } w)
            {
                var (series, position) = await WorkSeriesAsync(w, context, cancellationToken);
                results[i] = results[i] with { Description = Description(w), Series = series, SeriesPosition = position };
            }
        }

        return results;
    }

    private async Task<List<MetadataCandidate>> SearchDocsAsync(string url, MetadataQuery query, ProviderContext context, CancellationToken cancellationToken)
    {
        url += $"&limit=5&fields={SearchFields}";
        using var document = await context.Http.GetJsonAsync(Info, new MetadataRequest(new Uri(url), url), context.Policy, cancellationToken);
        return document is null ? [] : [.. document.RootElement.Arr("docs").Take(5).Select(doc => FromSearch(doc, query.Language)).OfType<MetadataCandidate>()];
    }

    public async Task TestAsync(ProviderContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        var url = $"{Api}/search.json?q=dickens&limit=1&fields=key";
        using var document = await context.Http.GetJsonAsync(Info, new MetadataRequest(new Uri(url), url) { AllowNotFound = false }, context.Policy, cancellationToken);
    }

    public async Task<AuthorCandidate?> FindAuthorAsync(string name, ProviderContext context, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(context);
        var url = $"{Api}/search/authors.json?q={ProviderValues.Escape(name)}&limit=3";
        string? key;
        using (var search = await context.Http.GetJsonAsync(Info, new MetadataRequest(new Uri(url), url), context.Policy, cancellationToken))
        {
            key = search?.RootElement.Arr("docs")
                .Where(d => TextSimilarity.AuthorSimilarity(name, d.Str("name") ?? "") >= 0.8)
                .Select(d => d.Str("key"))
                .FirstOrDefault(k => k is not null);
        }

        key = OlKey(key);
        if (key is null)
        {
            return null;
        }

        var authorUrl = $"{Api}/authors/{key}.json";
        using var author = await context.Http.GetJsonAsync(Info, new MetadataRequest(new Uri(authorUrl), authorUrl), context.Policy, cancellationToken);
        if (author is null)
        {
            return null;
        }

        var root = author.RootElement;
        var photo = FirstId(root, "photos");
        return new AuthorCandidate
        {
            Provider = Info.Id,
            AuthorId = key,
            Name = root.Str("name") ?? name,
            Biography = DescriptionSanitiser.FromMarkdown(TextValue(root, "bio")),
            PhotoUrl = photo > 0 ? new Uri($"https://covers.openlibrary.org/a/id/{photo}-L.jpg?default=false") : null,
            SourceUrl = new Uri($"{Api}/authors/{key}"),
        };
    }

    private async Task<MetadataCandidate?> EditionAsync(string isbn, ProviderContext context, CancellationToken cancellationToken)
    {
        var url = $"{Api}/isbn/{isbn}.json";
        using var document = await context.Http.GetJsonAsync(Info, new MetadataRequest(new Uri(url), url), context.Policy, cancellationToken);
        if (document is null)
        {
            return null;
        }

        var edition = document.RootElement;
        var title = edition.Str("title");
        if (title is null)
        {
            return null;
        }

        var workKey = OlKey(edition.Arr("works").Select(w => w.Str("key")).FirstOrDefault());
        var work = workKey is null ? null : await WorkAsync(workKey, context, cancellationToken);
        var authors = await AuthorNamesAsync(edition, work, context, cancellationToken);
        var candidate = FromEdition(edition, title, isbn, workKey, work) with { Authors = authors };
        if (candidate.Series is null && work is { } w)
        {
            var (series, position) = await WorkSeriesAsync(w, context, cancellationToken);
            candidate = candidate with { Series = series, SeriesPosition = position };
        }

        return candidate.SeriesPosition is null
            ? candidate with { SeriesPosition = PositionFromSubtitle(candidate.Subtitle, candidate.Series) }
            : candidate;
    }

    private async Task<(string? Name, decimal? Position)> WorkSeriesAsync(JsonElement work, ProviderContext context, CancellationToken cancellationToken)
    {
        var entry = work.Arr("series").FirstOrDefault();
        if (entry.ValueKind == JsonValueKind.String)
        {
            return SplitSeries(entry.AsString());
        }

        if (OlKey(entry.Obj("series")?.Str("key")) is not { } key)
        {
            return (null, null);
        }

        var url = $"{Api}/series/{key}.json";
        using var series = await context.Http.GetJsonAsync(Info, new MetadataRequest(new Uri(url), url), context.Policy, cancellationToken);
        var name = series?.RootElement.Str("name");
        return name is null ? (null, null) : (name, Json.Decimal(entry.Str("position")));
    }

    private async Task<IReadOnlyList<string>> AuthorNamesAsync(JsonElement edition, JsonElement? work, ProviderContext context, CancellationToken cancellationToken)
    {
        var workAuthors = work is { } w ? w.Arr("authors").Select(a => a.Obj("author")?.Str("key")) : [];
        var keys = edition.Arr("authors").Select(a => a.Str("key")).Concat(workAuthors)
            .Select(OlKey).OfType<string>().Distinct(StringComparer.Ordinal).Take(3).ToList();
        var authors = new List<string>();
        foreach (var key in keys)
        {
            var authorUrl = $"{Api}/authors/{key}.json";
            using var author = await context.Http.GetJsonAsync(Info, new MetadataRequest(new Uri(authorUrl), authorUrl), context.Policy, cancellationToken);
            if (author?.RootElement.Str("name") is { } name)
            {
                authors.Add(name);
            }
        }

        return authors;
    }

    private MetadataCandidate FromEdition(JsonElement edition, string title, string isbn, string? workKey, JsonElement? work)
    {
        var cover = FirstId(edition, "covers");
        var (series, position) = SplitSeries(edition.FirstString("series"));
        var editionKey = OlKey(edition.Str("key"));
        return new MetadataCandidate
        {
            Provider = Info.Id,
            CandidateId = editionKey ?? workKey ?? isbn,
            Title = title,
            Subtitle = edition.Str("subtitle"),
            Description = Description(edition) ?? (work is { } wd ? Description(wd) : null),
            Publisher = edition.FirstString("publishers"),
            Published = ProviderValues.ParseDate(edition.Str("publish_date")),
            Language = ProviderValues.Language(edition.Arr("languages").Select(l => l.Str("key")?.Split('/')[^1]).FirstOrDefault()),
            Series = series,
            SeriesPosition = position,
            Tags = work is { } ws ? ws.Strings("subjects", 10) : [],
            Isbn13 = edition.Strings("isbn_13").Select(Isbn.Normalise).FirstOrDefault(i => i is not null) ?? isbn,
            Isbn10 = edition.FirstString("isbn_10"),
            PageCount = edition.Int("number_of_pages"),
            CoverUrl = cover > 0 ? new Uri($"https://covers.openlibrary.org/b/id/{cover}-L.jpg?default=false") : null,
            SourceUrl = editionKey is not null ? new Uri($"{Api}/books/{editionKey}") : workKey is not null ? new Uri($"{Api}/works/{workKey}") : null,
            MatchedByIdentifier = true,
        };
    }

    private static long FirstId(JsonElement element, string name) =>
        element.Arr(name).Select(c => c.ValueKind == JsonValueKind.Number && c.TryGetInt64(out var id) ? id : -1).FirstOrDefault(id => id > 0);

    private async Task<JsonElement?> WorkAsync(string key, ProviderContext context, CancellationToken cancellationToken)
    {
        if (OlKey(key) is not { } workKey || !workKey.EndsWith('W'))
        {
            return null;
        }

        var url = $"{Api}/works/{workKey}.json";
        using var document = await context.Http.GetJsonAsync(Info, new MetadataRequest(new Uri(url), url), context.Policy, cancellationToken);
        return document?.RootElement.Clone();
    }

    private MetadataCandidate? FromSearch(JsonElement doc, string? language)
    {
        var title = doc.Str("title");
        var key = OlKey(doc.Str("key"));
        if (title is null || key is null)
        {
            return null;
        }

        var isbns = doc.Strings("isbn", 50);
        var cover = doc.Int("cover_i");
        return new MetadataCandidate
        {
            Provider = Info.Id,
            CandidateId = key,
            Title = title,
            Subtitle = doc.Str("subtitle"),
            Authors = doc.Strings("author_name", 5),
            Publisher = doc.FirstString("publisher"),
            Published = ProviderValues.FromYear(doc.Int("first_publish_year")),
            Language = LanguageMatch.Prefer(doc.Strings("language", 50), language),
            Tags = doc.Strings("subject", 10),
            Rating = doc.Rating("ratings_average", "ratings_count", Info.Name),
            Isbn13 = isbns.Where(i => i.Length == 13).Select(Isbn.Normalise).FirstOrDefault(i => i is not null),
            Isbn10 = isbns.FirstOrDefault(i => i.Length == 10),
            CoverUrl = cover > 0 ? new Uri($"https://covers.openlibrary.org/b/id/{cover}-L.jpg?default=false") : null,
            SourceUrl = new Uri($"{Api}/works/{key}"),
        };
    }

    private static string? Description(JsonElement element) => DescriptionSanitiser.FromMarkdown(TextValue(element, "description"));

    private static string? TextValue(JsonElement element, string name)
    {
        if (element.ValueKind != JsonValueKind.Object || !element.TryGetProperty(name, out var value))
        {
            return null;
        }

        return value.ValueKind == JsonValueKind.Object ? value.Str("value") : value.AsString();
    }

    internal static string? OlKey(string? key)
    {
        var value = key?.Split('/', StringSplitOptions.RemoveEmptyEntries).LastOrDefault();
        return value is { Length: > 2 and < 20 } && value.StartsWith("OL", StringComparison.Ordinal) && value[2..].All(char.IsAsciiLetterOrDigit) ? value : null;
    }

    internal static (string? Name, decimal? Position) SplitSeries(string? value)
    {
        var text = Json.Clean(value);
        if (text is null)
        {
            return (null, null);
        }

        foreach (var separator in SeriesSeparators)
        {
            var index = text.LastIndexOf(separator, StringComparison.OrdinalIgnoreCase);
            if (index > 0)
            {
                var number = SeriesNumber(text[(index + separator.Length)..].Trim(' ', ')', '.').Replace("no", "", StringComparison.OrdinalIgnoreCase).Replace("book", "", StringComparison.OrdinalIgnoreCase).Trim());
                if (number is not null)
                {
                    return (text[..index].Trim(' ', '-', ':', ','), number);
                }
            }
        }

        return (text, null);
    }

    private static readonly string[] SeriesSeparators = [" ; ", ", no. ", " no. ", " #", " - book ", ", book ", ": book ", " book ", ", ", " ("];

    private static readonly string[] NumberWords = ["zero", "one", "two", "three", "four", "five", "six", "seven", "eight", "nine", "ten", "eleven", "twelve"];

    private static decimal? SeriesNumber(string value)
    {
        var index = Array.FindIndex(NumberWords, w => string.Equals(w, value, StringComparison.OrdinalIgnoreCase));
        return index >= 0 ? index : Json.Decimal(value);
    }

    private static decimal? PositionFromSubtitle(string? subtitle, string? series)
    {
        if (subtitle is null || series is null || !subtitle.StartsWith(series, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var (name, position) = SplitSeries(subtitle);
        return string.Equals(name, series, StringComparison.OrdinalIgnoreCase) ? position : null;
    }
}
