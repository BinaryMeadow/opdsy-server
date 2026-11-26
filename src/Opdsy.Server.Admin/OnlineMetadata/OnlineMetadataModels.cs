using System.Collections.Concurrent;
using System.Text.Json;
using System.Text.Json.Serialization;
using Opdsy.Server.Library.Publications;
using Opdsy.Server.Metadata;
using Opdsy.Server.Metadata.Online;

namespace Opdsy.Server.Admin.OnlineMetadata;

public sealed record MetadataValues(
    string? Title,
    string? Subtitle,
    IReadOnlyList<string> Authors,
    string? Description,
    string? Publisher,
    DateOnly? Published,
    string? Language,
    string? Series,
    decimal? SeriesPosition,
    IReadOnlyList<string> Tags,
    Uri? CoverUrl,
    BookRating? Rating = null);

public sealed record FieldComparison(string Field, bool Locked, bool Overridden, bool CurrentEmpty, bool CandidateEmpty, bool Changed);

public sealed record CandidateView(
    string Provider,
    string ProviderName,
    string CandidateId,
    double Score,
    ScoreBreakdown Breakdown,
    bool MatchedByIdentifier,
    string MediaKind,
    string? Isbn13,
    string? Isbn10,
    string? Asin,
    int? PageCount,
    Uri? SourceUrl,
    MetadataValues Values,
    IReadOnlyList<FieldComparison> Fields);

public sealed record MetadataQueryView(string? Title, IReadOnlyList<string> Authors, string? Isbn, string? Asin, int? Year, string? Series, decimal? SeriesPosition, string MediaKind, string? FreeText);

public sealed record MetadataSearchRequest(string? Query, string? Isbn, string? Asin, IReadOnlyList<string>? Providers, int? Limit);

public sealed record MetadataSearchView(
    int PublicationId,
    MetadataQueryView Query,
    MetadataValues Current,
    bool HasCover,
    IReadOnlyList<string> LockedFields,
    IReadOnlyList<CandidateView> Candidates,
    IReadOnlyList<ProviderOutcome> Providers);

public sealed record MetadataApplyRequest(string? Provider, string? CandidateId, IReadOnlyList<string>? Fields, bool? IncludeCover);

public sealed record SkippedField(string Field, string Reason);

public sealed record MetadataApplyView(int PublicationId, string Provider, string CandidateId, IReadOnlyList<string> Applied, IReadOnlyList<SkippedField> Skipped, bool CoverUpdated, PublicationMetadataView Metadata);

public sealed record FieldLockView(string Field, string? LockedBy, DateTimeOffset LockedAt);

public sealed record FieldLocksView(int PublicationId, IReadOnlyList<FieldLockView> Locks, IReadOnlyList<string> Fields);

public sealed record FieldLocksRequest(IReadOnlyList<string>? Fields);

public static class SkipReasons
{
    public const string Locked = "locked";
    public const string Empty = "empty";
    public const string Unchanged = "unchanged";
    public const string Overridden = "overridden";
    public const string HasValue = "has-value";
    public const string CoverUnavailable = "cover-unavailable";
}

public static class MediaKindNames
{
    public static string Of(MediaKinds kind) => kind switch
    {
        MediaKinds.Audiobook => "audiobook",
        MediaKinds.Comic => "comic",
        _ => "book",
    };

    public static IReadOnlyList<string> List(MediaKinds kinds) =>
        [.. new[] { MediaKinds.Book, MediaKinds.Comic, MediaKinds.Audiobook }.Where(k => kinds.HasFlag(k)).Select(Of)];
}

public sealed class MetadataCandidateCache(TimeProvider time)
{
    private static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(30);
    private const int MaxEntries = 5000;
    private readonly ConcurrentDictionary<string, (MetadataCandidate Candidate, DateTimeOffset Expires)> entries = new(StringComparer.Ordinal);

    public void Remember(int publicationId, IEnumerable<MetadataCandidate> candidates)
    {
        ArgumentNullException.ThrowIfNull(candidates);
        var now = time.GetUtcNow();
        if (entries.Count > MaxEntries)
        {
            foreach (var stale in entries.Where(e => e.Value.Expires <= now).Select(e => e.Key).ToList())
            {
                entries.TryRemove(stale, out _);
            }

            if (entries.Count > MaxEntries)
            {
                entries.Clear();
            }
        }

        foreach (var candidate in candidates)
        {
            entries[Key(publicationId, candidate.Provider, candidate.CandidateId)] = (candidate, now + Lifetime);
        }
    }

    public MetadataCandidate? Find(int publicationId, string provider, string candidateId) =>
        entries.TryGetValue(Key(publicationId, provider, candidateId), out var entry) && entry.Expires > time.GetUtcNow() ? entry.Candidate : null;

    private static string Key(int publicationId, string provider, string candidateId) => $"{publicationId}|{provider}|{candidateId}";
}

[JsonSourceGenerationOptions(JsonSerializerDefaults.Web)]
[JsonSerializable(typeof(Dictionary<string, List<string>>))]
[JsonSerializable(typeof(MetadataCandidate))]
internal sealed partial class OnlineMetadataJsonContext : JsonSerializerContext;
