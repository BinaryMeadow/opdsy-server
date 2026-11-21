using System.Text.Json;

namespace Opdsy.Server.Metadata.Online.Providers;

public sealed class AudnexusProvider : IMetadataProvider, IAuthorMetadataProvider
{
    private const string Api = "https://api.audnex.us";

    private static readonly Dictionary<string, string> Languages = new(StringComparer.OrdinalIgnoreCase)
    {
        ["english"] = "en",
        ["german"] = "de",
        ["french"] = "fr",
        ["spanish"] = "es",
        ["italian"] = "it",
        ["japanese"] = "ja",
        ["portuguese"] = "pt",
        ["dutch"] = "nl",
        ["swedish"] = "sv",
        ["danish"] = "da",
        ["norwegian"] = "no",
        ["finnish"] = "fi",
        ["polish"] = "pl",
        ["russian"] = "ru",
        ["chinese"] = "zh",
        ["mandarin_chinese"] = "zh",
    };

    public MetadataProviderInfo Info { get; } = new()
    {
        Id = MetadataProviderIds.Audnexus,
        Name = "Audnexus",
        Capabilities = ProviderCapabilities.AsinLookup | ProviderCapabilities.Covers | ProviderCapabilities.AuthorBiography | ProviderCapabilities.AuthorPhoto,
        MediaKinds = MediaKinds.Audiobook,
        ApiHosts = ["api.audnex.us"],
        ImageHosts = ["m.media-amazon.com", ".media-amazon.com"],
        MinimumInterval = TimeSpan.FromMilliseconds(500),
        Attribution = "Audiobook metadata from Audnexus (audnex.us).",
        TermsUrl = new Uri("https://github.com/laxamentumtech/audnexus"),
    };

    public async Task<IReadOnlyList<MetadataCandidate>> SearchAsync(MetadataQuery query, ProviderContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        ArgumentNullException.ThrowIfNull(context);
        if (query.Asin is null)
        {
            return [];
        }

        var url = $"{Api}/books/{query.Asin}";
        using var document = await context.Http.GetJsonAsync(Info, new MetadataRequest(new Uri(url), url), context.Policy, cancellationToken);
        return document is not null && Parse(document.RootElement) is { } candidate ? [candidate] : [];
    }

    public async Task TestAsync(ProviderContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        var url = $"{Api}/authors?name=tolkien";
        using var document = await context.Http.GetJsonAsync(Info, new MetadataRequest(new Uri(url), url) { AllowNotFound = false }, context.Policy, cancellationToken);
    }

    public async Task<AuthorCandidate?> FindAuthorAsync(string name, ProviderContext context, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(context);
        var url = $"{Api}/authors?name={ProviderValues.Escape(name)}";
        string? asin;
        using (var search = await context.Http.GetJsonAsync(Info, new MetadataRequest(new Uri(url), url), context.Policy, cancellationToken))
        {
            asin = search is { RootElement.ValueKind: JsonValueKind.Array }
                ? search.RootElement.EnumerateArray()
                    .Where(a => TextSimilarity.AuthorSimilarity(name, a.Str("name") ?? "") >= 0.8)
                    .Select(a => Asin.Normalise(a.Str("asin")))
                    .FirstOrDefault(a => a is not null)
                : null;
        }

        if (asin is null)
        {
            return null;
        }

        var authorUrl = $"{Api}/authors/{asin}";
        using var author = await context.Http.GetJsonAsync(Info, new MetadataRequest(new Uri(authorUrl), authorUrl), context.Policy, cancellationToken);
        if (author is null)
        {
            return null;
        }

        var root = author.RootElement;
        return new AuthorCandidate
        {
            Provider = Info.Id,
            AuthorId = asin,
            Name = root.Str("name") ?? name,
            Biography = DescriptionSanitiser.FromPlainText(root.Str("description")),
            PhotoUrl = ProviderValues.SafeImage(root.Str("image"), Info),
            SourceUrl = new Uri($"https://www.audible.com/author/{asin}"),
        };
    }

    private MetadataCandidate? Parse(JsonElement book)
    {
        var asin = Asin.Normalise(book.Str("asin"));
        var title = book.Str("title");
        if (asin is null || title is null)
        {
            return null;
        }

        var series = book.Obj("seriesPrimary");
        var language = book.Str("language");
        return new MetadataCandidate
        {
            Provider = Info.Id,
            CandidateId = asin,
            Title = title,
            Subtitle = book.Str("subtitle"),
            Authors = Names(book, "authors"),
            Narrators = Names(book, "narrators"),
            Description = DescriptionSanitiser.Sanitise(book.Str("summary") ?? book.Str("description")),
            Publisher = book.Str("publisherName"),
            Published = ProviderValues.ParseDate(book.Str("releaseDate")),
            Language = language is not null && Languages.TryGetValue(language, out var code) ? code : ProviderValues.Language(language),
            Series = series?.Str("name"),
            SeriesPosition = Json.Decimal(series?.Str("position")),
            Tags = [.. book.Arr("genres").Select(g => g.Str("name")).OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase).Take(10)],
            Isbn13 = Isbn.Normalise(book.Str("isbn")),
            Asin = asin,
            CoverUrl = ProviderValues.SafeImage(book.Str("image"), Info),
            SourceUrl = new Uri($"https://www.audible.com/pd/{asin}"),
            MediaKind = MediaKinds.Audiobook,
            MatchedByIdentifier = true,
        };
    }

    private static IReadOnlyList<string> Names(JsonElement book, string property) =>
        [.. book.Arr(property).Select(a => a.Str("name")).OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase).Take(10)];
}
