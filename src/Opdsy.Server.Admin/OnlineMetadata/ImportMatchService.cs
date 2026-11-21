using Opdsy.Server.Admin.Libraries;
using Opdsy.Server.Library.Organisation.Import;
using Opdsy.Server.Metadata.Online;

namespace Opdsy.Server.Admin.OnlineMetadata;

public sealed record ImportMatchView(int Index, string? Title, double? Score, string? Provider, string? CandidateId, string? CandidateTitle, IReadOnlyList<string> CandidateAuthors, bool MatchedByIdentifier);

public sealed record ImportMatchesView(string BatchId, bool Enabled, IReadOnlyList<ImportMatchView> Items, IReadOnlyList<ProviderOutcome> Providers);

public sealed class ImportMatchService(ImportService imports, OnlineMetadataClient client, OnlineMetadataSettingsService settings)
{
    public const int DefaultLimit = 10;
    public const int MaxLimit = 50;

    private static readonly HashSet<string> ComicExtensions = new(StringComparer.OrdinalIgnoreCase) { ".cbz", ".cbr", ".cb7", ".cbt" };
    private static readonly HashSet<string> AudioExtensions = new(StringComparer.OrdinalIgnoreCase) { ".m4b", ".m4a", ".mp3", ".ogg", ".opus", ".flac", ".aac", ".wav" };

    public async Task<AdminResult<ImportMatchesView>> MatchAsync(int libraryId, string batchId, int? limit, CancellationToken cancellationToken)
    {
        var batch = imports.Get(libraryId, batchId);
        if (batch.Error is not null)
        {
            return AdminResult.Fail<ImportMatchesView>(batch.Error.StatusCode, batch.Error.Message);
        }

        if (!(await settings.GetAsync(cancellationToken)).IsActive)
        {
            return AdminResult.Ok(new ImportMatchesView(batchId, false, [], []));
        }

        var items = new List<ImportMatchView>();
        var outcomes = new Dictionary<string, ProviderOutcome>(StringComparer.Ordinal);
        foreach (var item in batch.Value!.Items.Where(Searchable).Take(Math.Clamp(limit ?? DefaultLimit, 1, MaxLimit)))
        {
            var result = await client.SearchAsync(Query(item), null, cancellationToken);
            foreach (var outcome in result.Providers.Where(o => o.Status != ProviderOutcomeStatus.Skipped || !outcomes.ContainsKey(o.Provider)))
            {
                outcomes[outcome.Provider] = outcome;
            }

            items.Add(Match(item, result.Candidates.Count > 0 ? result.Candidates[0] : null));
        }

        return AdminResult.Ok(new ImportMatchesView(batchId, true, items, [.. outcomes.Values]));
    }

    private static bool Searchable(ImportItemView item) =>
        item.State == ImportItemState.Pending && (!string.IsNullOrWhiteSpace(item.Title) || item.Isbn is not null || item.Asin is not null);

    private static ImportMatchView Match(ImportItemView item, ScoredCandidate? best) => best is null
        ? new ImportMatchView(item.Index, item.Title, null, null, null, null, [], false)
        : new ImportMatchView(item.Index, item.Title, best.Score, best.Candidate.Provider, best.Candidate.CandidateId, best.Candidate.Title, best.Candidate.Authors, best.Candidate.MatchedByIdentifier);

    internal static MetadataQuery Query(ImportItemView item) => new()
    {
        Title = item.Title,
        Authors = item.Authors ?? [],
        Isbn = item.Isbn,
        Asin = item.Asin,
        MediaKind = KindOf(item.Source),
    };

    internal static MediaKinds KindOf(string source)
    {
        var extension = Path.GetExtension(source);
        if (ComicExtensions.Contains(extension))
        {
            return MediaKinds.Comic;
        }

        return AudioExtensions.Contains(extension) || string.IsNullOrEmpty(extension) ? MediaKinds.Audiobook : MediaKinds.Book;
    }
}
