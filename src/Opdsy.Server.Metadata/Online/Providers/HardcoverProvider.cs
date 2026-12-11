using System.Globalization;
using System.Text.Json;

namespace Opdsy.Server.Metadata.Online.Providers;

public sealed class HardcoverProvider : IMetadataProvider
{
    private const string Endpoint = "https://api.hardcover.app/v1/graphql";

    private const string EditionQuery =
        "query Edition($isbn: String!) { editions(where: {_or: [{isbn_13: {_eq: $isbn}}, {isbn_10: {_eq: $isbn}}]}, limit: 1) "
        + "{ id title subtitle isbn_13 isbn_10 release_date pages publisher { name } image { url } "
        + "book { id title subtitle description slug release_year rating ratings_count contributions { author { name } } book_series { position series { name } } } } }";

    private const string SearchQuery =
        "query Search($q: String!) { search(query: $q, query_type: \"Book\", per_page: 5, page: 1) { results } }";

    public MetadataProviderInfo Info { get; } = new()
    {
        Id = MetadataProviderIds.Hardcover,
        Name = "Hardcover",
        Capabilities = ProviderCapabilities.IsbnLookup | ProviderCapabilities.TitleSearch | ProviderCapabilities.Covers,
        MediaKinds = MediaKinds.Book | MediaKinds.Audiobook | MediaKinds.Comic,
        RequiresApiKey = true,
        AcceptsApiKey = true,
        ApiHosts = ["api.hardcover.app"],
        ImageHosts = ["assets.hardcover.app"],
        MinimumInterval = TimeSpan.FromSeconds(1),
        Attribution = "Metadata from Hardcover (hardcover.app).",
        TermsUrl = new Uri("https://docs.hardcover.app/api/getting-started/"),
    };

    public async Task<IReadOnlyList<MetadataCandidate>> SearchAsync(MetadataQuery query, ProviderContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        ArgumentNullException.ThrowIfNull(context);
        if (query.Isbn is not null)
        {
            using var edition = await PostAsync(EditionQuery, new Dictionary<string, string> { ["isbn"] = query.Isbn }, context, cancellationToken);
            var found = edition?.RootElement.Obj("data")?.Arr("editions").Select(e => ParseEdition(e, query.Isbn)).OfType<MetadataCandidate>().ToList();
            if (found is { Count: > 0 })
            {
                return found;
            }
        }

        if (!query.HasSearchTerms)
        {
            return [];
        }

        var byAuthor = query.Authors.Count > 0 && string.IsNullOrWhiteSpace(query.FreeText);
        var results = await SearchTextAsync(byAuthor ? $"{query.SearchText} {query.Authors[0]}" : query.SearchText, context, cancellationToken);
        if (byAuthor && !CandidateScorer.FindsTitle(query.SearchText, results))
        {
            var byTitle = await SearchTextAsync(query.SearchText, context, cancellationToken);
            var known = byTitle.Select(r => r.CandidateId).ToHashSet(StringComparer.Ordinal);
            results = [.. byTitle, .. results.Where(r => known.Add(r.CandidateId))];
        }

        return results;
    }

    private async Task<List<MetadataCandidate>> SearchTextAsync(string text, ProviderContext context, CancellationToken cancellationToken)
    {
        using var search = await PostAsync(SearchQuery, new Dictionary<string, string> { ["q"] = text }, context, cancellationToken);
        var results = search?.RootElement.Obj("data")?.Obj("search")?.Obj("results");
        return results is { } r ? [.. r.Arr("hits").Take(5).Select(h => h.Obj("document")).OfType<JsonElement>().Select(ParseDocument).OfType<MetadataCandidate>()] : [];
    }

    public async Task TestAsync(ProviderContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        using var document = await PostAsync("query Me { me { id } }", new Dictionary<string, string>(), context, cancellationToken, cache: false);
    }

    internal static string Token(string? apiKey)
    {
        var value = apiKey?.Trim() ?? "";
        return value.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase) ? value[7..].Trim() : value;
    }

    private async Task<JsonDocument?> PostAsync(string graphQl, Dictionary<string, string> variables, ProviderContext context, CancellationToken cancellationToken, bool cache = true)
    {
        var token = Token(context.ApiKey);
        if (token.Length == 0)
        {
            throw new OnlineMetadataException(Info.Id, MetadataFailure.MissingApiKey, "Hardcover needs an API token.");
        }

        var body = Body(graphQl, variables);
        var request = new MetadataRequest(new Uri(Endpoint), cache ? "graphql:" + body : "graphql:nocache:" + Guid.NewGuid().ToString("N"))
        {
            JsonBody = body,
            Headers = new Dictionary<string, string> { ["Authorization"] = "Bearer " + token },
            AllowNotFound = false,
            IsCacheable = r => cache && !r.TryGetProperty("errors", out _),
        };
        var document = await context.Http.GetJsonAsync(Info, request, context.Policy, cancellationToken);
        if (document is not null && document.RootElement.TryGetProperty("errors", out var errors))
        {
            var message = errors.ValueKind == JsonValueKind.Array ? errors.EnumerateArray().Select(e => e.Str("message")).FirstOrDefault() ?? "" : "";
            document.Dispose();
            var auth = message.Contains("token", StringComparison.OrdinalIgnoreCase) || message.Contains("auth", StringComparison.OrdinalIgnoreCase) || message.Contains("JWT", StringComparison.OrdinalIgnoreCase);
            throw new OnlineMetadataException(Info.Id, auth ? MetadataFailure.Unauthorised : MetadataFailure.InvalidResponse, auth ? "Hardcover rejected the API token." : "Hardcover rejected the query.");
        }

        return document;
    }

    internal static string Body(string graphQl, IReadOnlyDictionary<string, string> variables)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            writer.WriteString("query", graphQl);
            writer.WriteStartObject("variables");
            foreach (var (name, value) in variables)
            {
                writer.WriteString(name, value);
            }

            writer.WriteEndObject();
            writer.WriteEndObject();
        }

        return System.Text.Encoding.UTF8.GetString(stream.ToArray());
    }

    private MetadataCandidate? ParseEdition(JsonElement edition, string isbn)
    {
        var book = edition.Obj("book") ?? default;
        var title = edition.Str("title") ?? book.Str("title");
        var id = book.Int("id") ?? edition.Int("id");
        if (title is null || id is null)
        {
            return null;
        }

        var series = book.Arr("book_series").Select(s => (Name: s.Obj("series")?.Str("name"), Position: Json.Decimal(s.Str("position")))).FirstOrDefault();
        return new MetadataCandidate
        {
            Provider = Info.Id,
            CandidateId = id.Value.ToString(CultureInfo.InvariantCulture),
            Title = title,
            Subtitle = edition.Str("subtitle") ?? book.Str("subtitle"),
            Authors = [.. book.Arr("contributions").Select(c => c.Obj("author")?.Str("name")).OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase).Take(10)],
            Description = DescriptionSanitiser.FromPlainText(book.Str("description")),
            Publisher = edition.Obj("publisher")?.Str("name"),
            Published = ProviderValues.ParseDate(edition.Str("release_date")) ?? ProviderValues.FromYear(book.Int("release_year")),
            Series = series.Name,
            SeriesPosition = series.Position,
            Isbn13 = Isbn.Normalise(edition.Str("isbn_13")) ?? isbn,
            Isbn10 = edition.Str("isbn_10"),
            PageCount = edition.Int("pages"),
            Rating = book.Rating("rating", "ratings_count", Info.Name),
            CoverUrl = ProviderValues.SafeImage(edition.Obj("image")?.Str("url"), Info),
            SourceUrl = BookLink(book.Str("slug")),
            MatchedByIdentifier = true,
        };
    }

    private static Uri? BookLink(string? slug) => slug is null ? null : new Uri($"https://hardcover.app/books/{ProviderValues.Escape(slug)}");

    private MetadataCandidate? ParseDocument(JsonElement document)
    {
        var title = document.Str("title");
        var id = document.Str("id");
        if (title is null || id is null)
        {
            return null;
        }

        var isbns = document.Strings("isbns", 50);
        var slug = document.Str("slug");
        var featured = document.Obj("featured_series");
        var (series, position) = featured is { } featuredSeries && featuredSeries.Obj("series")?.Str("name") is { } name
            ? (name, Json.Decimal(featuredSeries.Str("position")) ?? Json.Decimal(document.Str("featured_series_position")))
            : OpenLibraryProvider.SplitSeries(document.FirstString("series_names"));
        var parts = RetailTitle.Parse(title, document.Str("subtitle"));
        return new MetadataCandidate
        {
            Provider = Info.Id,
            CandidateId = id,
            Title = parts.Title,
            Subtitle = parts.Subtitle,
            Authors = document.Strings("author_names", 10),
            Description = DescriptionSanitiser.FromPlainText(document.Str("description")),
            Published = ProviderValues.FromYear(document.Int("release_year")),
            Series = series,
            SeriesPosition = position,
            Tags = document.Strings("genres", 10),
            Rating = document.Rating("rating", "ratings_count", Info.Name),
            Isbn13 = isbns.Where(i => i.Length == 13).Select(Isbn.Normalise).FirstOrDefault(i => i is not null),
            Isbn10 = isbns.FirstOrDefault(i => i.Length == 10),
            CoverUrl = ProviderValues.SafeImage(document.Obj("image")?.Str("url"), Info),
            SourceUrl = BookLink(slug),
        };
    }
}
