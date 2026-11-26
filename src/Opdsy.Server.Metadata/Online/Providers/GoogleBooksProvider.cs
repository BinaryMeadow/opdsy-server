using System.Text.Json;

namespace Opdsy.Server.Metadata.Online.Providers;

public sealed class GoogleBooksProvider : IMetadataProvider
{
    private const string Api = "https://www.googleapis.com/books/v1/volumes";

    public MetadataProviderInfo Info { get; } = new()
    {
        Id = MetadataProviderIds.GoogleBooks,
        Name = "Google Books",
        Capabilities = ProviderCapabilities.IsbnLookup | ProviderCapabilities.TitleSearch | ProviderCapabilities.Covers,
        MediaKinds = MediaKinds.Book | MediaKinds.Comic | MediaKinds.Audiobook,
        AcceptsApiKey = true,
        ApiHosts = ["www.googleapis.com"],
        ImageHosts = ["books.google.com", "books.googleusercontent.com"],
        MinimumInterval = TimeSpan.FromMilliseconds(250),
        Attribution = "Metadata from Google Books. Powered by Google.",
        TermsUrl = new Uri("https://developers.google.com/books/terms"),
    };

    public async Task<IReadOnlyList<MetadataCandidate>> SearchAsync(MetadataQuery query, ProviderContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        ArgumentNullException.ThrowIfNull(context);
        if (query.Isbn is not null)
        {
            var found = await QueryAsync($"isbn:{query.Isbn}", context, query.Isbn, cancellationToken);
            if (found.Count > 0)
            {
                return found;
            }
        }

        if (!query.HasSearchTerms)
        {
            return [];
        }

        var terms = string.IsNullOrWhiteSpace(query.FreeText)
            ? $"intitle:{Quote(query.SearchText)}" + (query.Authors.Count > 0 ? $"+inauthor:{Quote(query.Authors[0])}" : "")
            : query.SearchText;
        return await QueryAsync(terms, context, null, cancellationToken);
    }

    public async Task TestAsync(ProviderContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        await QueryAsync("isbn:9780141439518", context, null, cancellationToken, allowNotFound: false);
    }

    private async Task<IReadOnlyList<MetadataCandidate>> QueryAsync(string terms, ProviderContext context, string? isbn, CancellationToken cancellationToken, bool allowNotFound = true)
    {
        var path = $"{Api}?q={ProviderValues.Escape(terms).Replace("%2B", "+", StringComparison.Ordinal)}&maxResults=5&printType=books";
        var url = string.IsNullOrWhiteSpace(context.ApiKey) ? path : $"{path}&key={ProviderValues.Escape(context.ApiKey)}";
        using var document = await context.Http.GetJsonAsync(Info, new MetadataRequest(new Uri(url), path) { AllowNotFound = allowNotFound }, context.Policy, cancellationToken);
        if (document is null)
        {
            return [];
        }

        return [.. document.RootElement.Arr("items").Take(5).Select(item => Parse(item, isbn)).OfType<MetadataCandidate>()];
    }

    private MetadataCandidate? Parse(JsonElement item, string? isbn)
    {
        var id = item.Str("id");
        if (item.Obj("volumeInfo") is not { } info || id is null || info.Str("title") is not { } title)
        {
            return null;
        }

        var identifiers = info.Arr("industryIdentifiers").Select(i => (Type: i.Str("type"), Value: i.Str("identifier"))).ToList();
        var images = info.Obj("imageLinks");
        var image = images is { } links
            ? links.Str("extraLarge") ?? links.Str("large") ?? links.Str("medium") ?? links.Str("small") ?? links.Str("thumbnail") ?? links.Str("smallThumbnail")
            : null;
        var isbn13 = Isbn.Normalise(identifiers.FirstOrDefault(i => i.Type == "ISBN_13").Value);
        var isbn10 = identifiers.FirstOrDefault(i => i.Type == "ISBN_10").Value;
        var parts = RetailTitle.Parse(title, info.Str("subtitle"));
        return new MetadataCandidate
        {
            Provider = Info.Id,
            CandidateId = id,
            Title = parts.Title,
            Subtitle = parts.Subtitle,
            Series = parts.Series,
            SeriesPosition = parts.SeriesPosition,
            Authors = info.Strings("authors", 10),
            Description = DescriptionSanitiser.Sanitise(info.Str("description")),
            Publisher = info.Str("publisher"),
            Published = ProviderValues.ParseDate(info.Str("publishedDate")),
            Language = ProviderValues.Language(info.Str("language")),
            Tags = [.. info.Strings("categories", 10).SelectMany(c => c.Split(" / ", StringSplitOptions.TrimEntries)).Distinct(StringComparer.OrdinalIgnoreCase).Take(10)],
            Isbn13 = isbn13,
            Isbn10 = isbn10,
            PageCount = info.Int("pageCount"),
            Rating = info.Rating("averageRating", "ratingsCount", Info.Name),
            CoverUrl = ProviderValues.SafeImage(image?.Replace("&edge=curl", "", StringComparison.Ordinal), Info),
            SourceUrl = ProviderValues.SafeLink(info.Str("infoLink") ?? info.Str("canonicalVolumeLink")),
            MatchedByIdentifier = isbn is not null && (isbn == isbn13 || isbn == Isbn.Normalise(isbn10)),
        };
    }

    private static string Quote(string value) => "\"" + value.Replace("\"", "", StringComparison.Ordinal) + "\"";
}
