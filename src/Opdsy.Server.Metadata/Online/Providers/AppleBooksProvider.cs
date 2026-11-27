using System.Globalization;
using System.Text.Json;

namespace Opdsy.Server.Metadata.Online.Providers;

public sealed class AppleBooksProvider : IMetadataProvider
{
    private const string Api = "https://itunes.apple.com";

    public MetadataProviderInfo Info { get; } = new()
    {
        Id = MetadataProviderIds.AppleBooks,
        Name = "Apple Books",
        Capabilities = ProviderCapabilities.IsbnLookup | ProviderCapabilities.TitleSearch | ProviderCapabilities.Covers,
        MediaKinds = MediaKinds.Book | MediaKinds.Audiobook,
        ApiHosts = ["itunes.apple.com"],
        ImageHosts = [".mzstatic.com"],
        MinimumInterval = TimeSpan.FromSeconds(3),
        Attribution = "Metadata from the Apple iTunes Search API.",
        TermsUrl = new Uri("https://performance-partners.apple.com/search-api"),
    };

    public async Task<IReadOnlyList<MetadataCandidate>> SearchAsync(MetadataQuery query, ProviderContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        ArgumentNullException.ThrowIfNull(context);
        var audio = query.MediaKind == MediaKinds.Audiobook;
        if (query.Isbn is not null && !audio)
        {
            var found = await GetAsync($"{Api}/lookup?isbn={query.Isbn}", context, true, audio, cancellationToken);
            if (found.Count > 0)
            {
                return found;
            }
        }

        if (!query.HasSearchTerms)
        {
            return [];
        }

        var term = query.Authors.Count > 0 && string.IsNullOrWhiteSpace(query.FreeText) ? $"{query.SearchText} {query.Authors[0]}" : query.SearchText;
        var media = audio ? "audiobook" : "ebook";
        return await GetAsync($"{Api}/search?term={ProviderValues.Escape(term)}&media={media}&entity={media}&limit=5", context, false, audio, cancellationToken);
    }

    public async Task TestAsync(ProviderContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        var url = $"{Api}/search?term=dickens&media=ebook&entity=ebook&limit=1";
        using var document = await context.Http.GetJsonAsync(Info, new MetadataRequest(new Uri(url), url) { AllowNotFound = false }, context.Policy, cancellationToken);
    }

    private async Task<IReadOnlyList<MetadataCandidate>> GetAsync(string url, ProviderContext context, bool identifier, bool audio, CancellationToken cancellationToken)
    {
        using var document = await context.Http.GetJsonAsync(Info, new MetadataRequest(new Uri(url), url), context.Policy, cancellationToken);
        var kind = audio ? MediaKinds.Audiobook : MediaKinds.Book;
        return document is null ? [] : [.. document.RootElement.Arr("results").Take(5).Select(r => Parse(r, identifier)).OfType<MetadataCandidate>().Where(c => c.MediaKind == kind)];
    }

    private MetadataCandidate? Parse(JsonElement result, bool identifier)
    {
        var audio = string.Equals(result.Str("wrapperType"), "audiobook", StringComparison.OrdinalIgnoreCase);
        var id = audio ? result.Int("collectionId") : result.Int("trackId") ?? result.Int("collectionId");
        var title = audio ? result.Str("collectionName") : result.Str("trackName") ?? result.Str("collectionName");
        if (id is null || title is null)
        {
            return null;
        }

        var parts = RetailTitle.Parse(title);
        var genres = result.Strings("genres", 10);
        var artwork = result.Str("artworkUrl100") ?? result.Str("artworkUrl60");
        return new MetadataCandidate
        {
            Provider = Info.Id,
            CandidateId = id.Value.ToString(CultureInfo.InvariantCulture),
            Title = parts.Title,
            Series = parts.Series,
            SeriesPosition = parts.SeriesPosition,
            Authors = [.. (result.Str("artistName") ?? "").Split([" & ", ", "], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Take(5)],
            Description = DescriptionSanitiser.Sanitise(result.Str("description") ?? result.Str("longDescription")),
            Published = ProviderValues.ParseDate(result.Str("releaseDate")),
            Tags = genres.Count > 0 ? [.. genres.Where(g => !string.Equals(g, "Books", StringComparison.OrdinalIgnoreCase))] : result.Str("primaryGenreName") is { } genre ? [genre] : [],
            CoverUrl = ProviderValues.SafeImage(artwork?.Replace("100x100bb", "600x600bb", StringComparison.Ordinal).Replace("60x60bb", "600x600bb", StringComparison.Ordinal), Info),
            SourceUrl = ProviderValues.SafeLink(result.Str("trackViewUrl") ?? result.Str("collectionViewUrl")),
            Rating = result.Rating("averageUserRating", "userRatingCount", Info.Name),
            MediaKind = audio ? MediaKinds.Audiobook : MediaKinds.Book,
            MatchedByIdentifier = identifier,
        };
    }
}
