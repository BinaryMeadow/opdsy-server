using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Opdsy.Server.Admin.Libraries;
using Opdsy.Server.Auth;
using Opdsy.Server.Auth.Audit;
using Opdsy.Server.Auth.Users;
using Opdsy.Server.Data;
using Opdsy.Server.Library.Covers;
using Opdsy.Server.Library.Publications;
using Opdsy.Server.Metadata.Online;
using static Opdsy.Server.Admin.OnlineMetadata.MetadataFieldValues;

namespace Opdsy.Server.Admin.OnlineMetadata;

public enum AutoFillMode
{
    FillEmpty,
    PreferProvider,
}

public sealed record AutoFillOutcome(string Status, double? Score, string? Provider, IReadOnlyList<string> Fields, bool CoverUpdated, string? Message);

public sealed record SuggestionDraft(MetadataCandidate Candidate, double Score, IReadOnlyList<string> Fields, MetadataCandidate? Rating = null, IReadOnlyList<string>? MatchFields = null);

public static class AutoFillStatus
{
    public const string Applied = "applied";
    public const string NoChanges = "no-changes";
    public const string NoMatch = "no-match";
    public const string NotFound = "not-found";
    public const string Disabled = "disabled";
    public const string Failed = "failed";
}

public sealed class MetadataLookupService(
    OpdsyDbContext db,
    MetadataOverrideService overrides,
    CoverStore covers,
    OnlineMetadataClient client,
    OnlineMetadataSettingsService settings,
    MetadataCandidateCache candidates,
    IAuditLog audit,
    IOptions<OnlineMetadataOptions> options,
    SuggestionLedger ledger)
{
    public const int DefaultLimit = 20;
    public const int MaxLimit = 50;
    public const int MaxQueryLength = 300;

    public const double MinimumSuggestionScore = 0.5;

    private static readonly string[] TextFields = [.. MetadataFields.All.Where(f => f != MetadataFields.Cover)];
    private static readonly string[] CorrectableFields = [MetadataFields.Title, MetadataFields.Authors, MetadataFields.Series];

    public async Task<AdminResult<MetadataSearchView>> SearchAsync(int publicationId, MetadataSearchRequest? request, CancellationToken cancellationToken)
    {
        var errors = Validate(request).ToList();
        if (errors.Count > 0)
        {
            return AdminResult.Fail<MetadataSearchView>(StatusCodes.Status400BadRequest, "The metadata search is not valid.", errors);
        }

        if (!(await settings.GetAsync(cancellationToken)).IsActive)
        {
            return Disabled<MetadataSearchView>();
        }

        var context = await LoadAsync(publicationId, cancellationToken);
        if (context is null)
        {
            return NotFound<MetadataSearchView>();
        }

        var query = Customise(context.Query, request);
        var result = await client.SearchAsync(query, request?.Providers, cancellationToken);
        candidates.Remember(publicationId, result.Candidates.Select(c => c.Candidate));
        var current = context.Current;
        var limit = Math.Clamp(request?.Limit ?? DefaultLimit, 1, MaxLimit);
        var views = result.Candidates.Take(limit).Select(c => View(c, current, context)).ToList();
        return AdminResult.Ok(new MetadataSearchView(publicationId, QueryView(query), current, context.HasCover, [.. context.Locks.Order(StringComparer.Ordinal)], views, result.Providers));
    }

    public async Task<AdminResult<MetadataApplyView>> ApplyAsync(int publicationId, MetadataApplyRequest request, AuditActor actor, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(actor);
        var errors = Validate(request).ToList();
        if (errors.Count > 0)
        {
            return AdminResult.Fail<MetadataApplyView>(StatusCodes.Status400BadRequest, "The metadata to apply is not valid.", errors);
        }

        var provider = client.Registry.Find(request.Provider!)!.Info;
        var snapshot = await settings.GetAsync(cancellationToken);
        if (!snapshot.IsActive || !snapshot.IsReady(provider))
        {
            return AdminResult.Fail<MetadataApplyView>(StatusCodes.Status409Conflict, $"{provider.Name} is not enabled for online metadata.");
        }

        var context = await LoadAsync(publicationId, cancellationToken);
        if (context is null)
        {
            return NotFound<MetadataApplyView>();
        }

        var candidate = await FindCandidateAsync(context, provider.Id, request.CandidateId!, cancellationToken);
        if (candidate is null)
        {
            return AdminResult.Fail<MetadataApplyView>(StatusCodes.Status409Conflict, "The candidate is no longer available. Search again and choose a current result.");
        }

        var fields = (request.Fields ?? []).ToList();
        if (request.IncludeCover == true)
        {
            fields.Add(MetadataFields.Cover);
        }

        var applied = await ApplyAsync(context, candidate, fields, actor, cancellationToken);
        if (applied.Applied.Count > 0)
        {
            await SettleAsync(context, candidate, applied.Applied, actor.UserName ?? "admin", cancellationToken);
        }

        return AdminResult.Ok(applied);
    }

    public async Task<AdminResult<MetadataApplyView>> ApplyCandidateAsync(int publicationId, MetadataCandidate candidate, IReadOnlyList<string> fields, AuditActor actor, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(candidate);
        ArgumentNullException.ThrowIfNull(fields);
        ArgumentNullException.ThrowIfNull(actor);
        var context = await LoadAsync(publicationId, cancellationToken);
        return context is null ? NotFound<MetadataApplyView>() : AdminResult.Ok(await ApplyAsync(context, candidate, fields, actor, cancellationToken));
    }

    public async Task<SuggestionDraft?> SuggestAsync(int publicationId, CancellationToken cancellationToken, bool skipBusy = false)
    {
        var context = await LoadAsync(publicationId, cancellationToken);
        if (context is null)
        {
            return null;
        }

        var result = await client.SearchAsync(context.Query, null, cancellationToken, SearchOptions(context, skipBusy));
        var pinned = PinnedMatch(result.Candidates, context.Pin, MinimumSuggestionScore);
        var top = result.Candidates.Count > 0 ? result.Candidates[0] : null;
        if (pinned is null && (top is null || top.Score < MinimumSuggestionScore))
        {
            return null;
        }

        var snapshot = await settings.GetAsync(cancellationToken);
        var best = pinned ?? Preferred(result.Candidates, top!, snapshot);

        candidates.Remember(publicationId, [best.Candidate]);
        var rating = RatingPick(result.Candidates, best, context, snapshot);
        var fields = SuggestedFields(best.Candidate, context);
        if (rating is not null)
        {
            fields.Remove(MetadataFields.Rating);
        }

        return fields.Count == 0 && rating is null
            ? null
            : new SuggestionDraft(best.Candidate, best.Score, fields, rating, [.. fields.Where(f => !Overridden(f, context.View.Override))]);
    }

    internal static MetadataCandidate? RatingPick(IReadOnlyList<ScoredCandidate> ranked, ScoredCandidate best, PublicationContext context, OnlineMetadataSnapshot snapshot) =>
        best.Score >= snapshot.AutoFillThreshold && Eligible(MetadataFields.Rating, AutoFillMode.FillEmpty, context)
            ? Pick(MetadataFields.Rating, AgreeingGroup(ranked, best, snapshot.AutoFillThreshold), snapshot)
            : null;

    internal static List<string> SuggestedFields(MetadataCandidate candidate, PublicationContext context)
    {
        var fields = TextFields
            .Where(f => !context.Locks.Contains(f) && !IsEmpty(f, candidate))
            .Where(f => IsEmpty(f, context.Current) || (CorrectableFields.Contains(f) && !Similar(f, candidate, context.Current)))
            .ToList();
        if (!context.HasCover && !context.Locks.Contains(MetadataFields.Cover) && candidate.CoverUrl is not null)
        {
            fields.Add(MetadataFields.Cover);
        }

        return fields;
    }

    private static bool Similar(string field, MetadataCandidate candidate, MetadataValues current) => field switch
    {
        MetadataFields.Title => string.Equals(candidate.Title.Trim(), current.Title?.Trim(), StringComparison.OrdinalIgnoreCase),
        MetadataFields.Authors => candidate.Authors.Select(a => a.Trim()).SequenceEqual(current.Authors.Select(a => a.Trim()), StringComparer.OrdinalIgnoreCase),
        MetadataFields.Series => string.Equals(candidate.Series?.Trim(), current.Series?.Trim(), StringComparison.OrdinalIgnoreCase)
            && (candidate.SeriesPosition is null || candidate.SeriesPosition == current.SeriesPosition),
        _ => Same(field, candidate, current),
    };

    private async Task<MetadataApplyView> ApplyAsync(PublicationContext context, MetadataCandidate candidate, IEnumerable<string> requested, AuditActor actor, CancellationToken cancellationToken)
    {
        var providerName = client.Registry.Find(candidate.Provider)?.Info.Name ?? candidate.Provider;
        var fields = requested.Distinct(StringComparer.Ordinal).ToList();
        var wantsCover = fields.Remove(MetadataFields.Cover);
        var (picks, skipped) = Choose(fields, candidate, context);
        var view = picks.Count > 0
            ? await overrides.SetAsync(context.Id, Merge(context.View.Override, picks), EditedBy(actor.UserName ?? "admin", [providerName]), cancellationToken)
            : context.View;
        var coverUpdated = wantsCover && await ApplyCoverAsync(context, candidate, skipped, cancellationToken);
        var applied = picks.Keys.Concat(coverUpdated ? [MetadataFields.Cover] : []).ToList();
        if (applied.Count > 0)
        {
            await ledger.PinAsync(context.Id, candidate, applied, cancellationToken);
            await audit.WriteAsync(new AuditEntry(AuditEventTypes.MetadataApplied, actor, $"Applied {string.Join(", ", applied)} from {providerName} candidate {candidate.CandidateId} to publication {context.Id}."), cancellationToken);
        }

        return new MetadataApplyView(context.Id, candidate.Provider, candidate.CandidateId, applied, skipped, coverUpdated, view!);
    }

    public async Task<AutoFillOutcome> AutoFillAsync(int publicationId, AutoFillMode mode, string requestedBy, CancellationToken cancellationToken, bool skipBusy = false)
    {
        ArgumentNullException.ThrowIfNull(requestedBy);
        var snapshot = await settings.GetAsync(cancellationToken);
        if (!snapshot.IsActive)
        {
            return new AutoFillOutcome(AutoFillStatus.Disabled, null, null, [], false, "Online metadata is turned off.");
        }

        var context = await LoadAsync(publicationId, cancellationToken);
        if (context is null)
        {
            return new AutoFillOutcome(AutoFillStatus.NotFound, null, null, [], false, null);
        }

        var result = await client.SearchAsync(context.Query, null, cancellationToken, SearchOptions(context, skipBusy));
        var best = AutoFillBest(result.Candidates, context.Pin, snapshot.AutoFillThreshold);
        if (best is null)
        {
            return NoMatch(result);
        }

        var group = AgreeingGroup(result.Candidates, best, snapshot.AutoFillThreshold);
        var picks = AutoPicks(mode, context, group, snapshot);
        if (picks.Count > 0)
        {
            var providers = picks.Values.Select(c => c.Provider).Distinct(StringComparer.Ordinal).Select(id => client.Registry.Find(id)!.Info.Name).ToList();
            await overrides.SetAsync(publicationId, Merge(context.View.Override, picks), EditedBy(requestedBy, providers), cancellationToken);
        }

        var coverUpdated = !context.HasCover && !context.Locks.Contains(MetadataFields.Cover)
            && Pick(MetadataFields.Cover, group, snapshot) is { } coverPick
            && await SetCoverAsync(publicationId, coverPick, cancellationToken);
        var applied = picks.Keys.Concat(coverUpdated ? [MetadataFields.Cover] : []).ToList();
        if (applied.Count > 0)
        {
            await ledger.PinAsync(publicationId, best.Candidate, applied, cancellationToken);
            await SettleAsync(context, best.Candidate, applied, requestedBy, cancellationToken);
        }

        return new AutoFillOutcome(applied.Count > 0 ? AutoFillStatus.Applied : AutoFillStatus.NoChanges, best.Score, best.Candidate.Provider, applied, coverUpdated, null);
    }

    private Task SettleAsync(PublicationContext context, MetadataCandidate candidate, IReadOnlyList<string> applied, string resolvedBy, CancellationToken cancellationToken) =>
        ledger.SettleAsync(context.Id, candidate, CandidateScorer.Score(context.Query, candidate).Score, applied, resolvedBy, cancellationToken);

    internal static MetadataSearchOptions SearchOptions(PublicationContext context, bool skipBusy) => new(skipBusy, context.Pin?.Provider);

    internal static ScoredCandidate? PinnedMatch(IReadOnlyList<ScoredCandidate> ranked, MatchPin? pin, double minimum) =>
        pin is null ? null
        : ranked.FirstOrDefault(c => IsPinned(c, pin))
            ?? ranked.Where(c => c.Candidate.Provider == pin.Provider && c.Score >= minimum).OrderByDescending(c => c.Score).FirstOrDefault();

    private static AutoFillOutcome NoMatch(MetadataSearchResult result)
    {
        var failed = result.Providers.Where(p => p.Status == ProviderOutcomeStatus.Failed).Select(p => p.Message).FirstOrDefault();
        var top = result.Candidates.Count > 0 ? result.Candidates[0] : null;
        return new AutoFillOutcome(AutoFillStatus.NoMatch, top?.Score, top?.Candidate.Provider, [], false, failed);
    }

    internal static ScoredCandidate? AutoFillBest(IReadOnlyList<ScoredCandidate> ranked, MatchPin? pin, double threshold) =>
        PinnedMatch(ranked, pin, threshold) ?? (ranked.Count > 0 && ranked[0].Score >= threshold ? ranked[0] : null);

    private static bool IsPinned(ScoredCandidate candidate, MatchPin? pin) =>
        pin is not null && candidate.Candidate.Provider == pin.Provider && string.Equals(candidate.Candidate.CandidateId, pin.CandidateId, StringComparison.Ordinal);

    internal static ScoredCandidate Preferred(IReadOnlyList<ScoredCandidate> ranked, ScoredCandidate top, OnlineMetadataSnapshot snapshot) =>
        ranked.Where(c => c.Score >= MinimumSuggestionScore && (ReferenceEquals(c, top) || CandidateScorer.Agree(top.Candidate, c.Candidate)))
            .OrderBy(c => snapshot.PriorityOf(c.Candidate.Provider))
            .ThenByDescending(c => c.Score)
            .First();

    internal static List<MetadataCandidate> AgreeingGroup(IReadOnlyList<ScoredCandidate> ranked, ScoredCandidate best, double threshold) =>
        [.. ranked.Where(c => c.Score >= threshold && (ReferenceEquals(c, best) || CandidateScorer.Agree(best.Candidate, c.Candidate))).Select(c => c.Candidate)];

    internal static Dictionary<string, MetadataCandidate> AutoPicks(AutoFillMode mode, PublicationContext context, IReadOnlyList<MetadataCandidate> group, OnlineMetadataSnapshot snapshot)
    {
        var picks = new Dictionary<string, MetadataCandidate>(StringComparer.Ordinal);
        var changed = TextFields
            .Where(f => Eligible(f, mode, context))
            .Select(f => (Field: f, Pick: Pick(f, group, snapshot)))
            .Where(c => c.Pick is not null && !Same(c.Field, c.Pick, context.Current));
        foreach (var (field, pick) in changed)
        {
            picks[field] = pick!;
        }

        return picks;
    }

    private static (Dictionary<string, MetadataCandidate> Picks, List<SkippedField> Skipped) Choose(IEnumerable<string> fields, MetadataCandidate candidate, PublicationContext context)
    {
        var skipped = new List<SkippedField>();
        var picks = new Dictionary<string, MetadataCandidate>(StringComparer.Ordinal);
        foreach (var field in fields)
        {
            if (context.Locks.Contains(field))
            {
                skipped.Add(new SkippedField(field, SkipReasons.Locked));
            }
            else if (IsEmpty(field, candidate))
            {
                skipped.Add(new SkippedField(field, SkipReasons.Empty));
            }
            else
            {
                picks[field] = candidate;
            }
        }

        return (picks, skipped);
    }

    private async Task<MetadataCandidate?> FindCandidateAsync(PublicationContext context, string provider, string candidateId, CancellationToken cancellationToken)
    {
        var candidate = candidates.Find(context.Id, provider, candidateId);
        if (candidate is not null)
        {
            return candidate;
        }

        var refreshed = await client.SearchAsync(context.Query, [provider], cancellationToken);
        candidates.Remember(context.Id, refreshed.Candidates.Select(c => c.Candidate));
        return candidates.Find(context.Id, provider, candidateId);
    }

    private async Task<bool> ApplyCoverAsync(PublicationContext context, MetadataCandidate candidate, List<SkippedField> skipped, CancellationToken cancellationToken)
    {
        if (context.Locks.Contains(MetadataFields.Cover))
        {
            skipped.Add(new SkippedField(MetadataFields.Cover, SkipReasons.Locked));
            return false;
        }

        if (await SetCoverAsync(context.Id, candidate, cancellationToken))
        {
            return true;
        }

        skipped.Add(new SkippedField(MetadataFields.Cover, SkipReasons.CoverUnavailable));
        return false;
    }

    internal sealed record MatchPin(string Provider, string? CandidateId);

    internal sealed record PublicationContext(int Id, PublicationMetadataView View, MetadataValues Current, MetadataQuery Query, bool HasCover, IReadOnlySet<string> Locks, MatchPin? Pin = null);

    internal async Task<PublicationContext?> LoadAsync(int publicationId, CancellationToken cancellationToken)
    {
        var view = await overrides.GetAsync(publicationId, cancellationToken);
        if (view is null)
        {
            return null;
        }

        var info = await db.Publications.AsNoTracking().Where(p => p.Id == publicationId)
            .Select(p => new { MediaTypes = p.Files.Select(f => f.MediaType).ToList(), HasCover = p.Images.Any(i => i.Rel == CoverStore.FullRel), p.MetadataProvider, p.MetadataCandidateId })
            .FirstAsync(cancellationToken);
        var locks = await db.MetadataFieldLocks.AsNoTracking().Where(l => l.PublicationId == publicationId).Select(l => l.Field).ToListAsync(cancellationToken);
        var kind = KindOf(info.MediaTypes);
        return new PublicationContext(publicationId, view, Values(view.Effective), Query(view.Effective, kind, options.Value.DefaultLanguage), info.HasCover, locks.ToHashSet(StringComparer.Ordinal), info.MetadataProvider is { } pinned ? new MatchPin(pinned, info.MetadataCandidateId) : null);
    }

    private static bool Eligible(string field, AutoFillMode mode, PublicationContext context) =>
        !context.Locks.Contains(field) && !Overridden(field, context.View.Override) && (mode == AutoFillMode.PreferProvider || IsEmpty(field, context.Current));

    private static MetadataCandidate? Pick(string field, IReadOnlyList<MetadataCandidate> group, OnlineMetadataSnapshot snapshot)
    {
        foreach (var provider in snapshot.Preference(field))
        {
            var match = group.FirstOrDefault(c => c.Provider == provider && !IsEmpty(field, c));
            if (match is not null)
            {
                return match;
            }
        }

        return null;
    }

    private static MetadataQuery Customise(MetadataQuery query, MetadataSearchRequest? request)
    {
        if (request is null)
        {
            return query;
        }

        return query with
        {
            FreeText = string.IsNullOrWhiteSpace(request.Query) ? null : request.Query.Trim(),
            Isbn = string.IsNullOrWhiteSpace(request.Isbn) ? query.Isbn : Isbn.Normalise(request.Isbn),
            Asin = string.IsNullOrWhiteSpace(request.Asin) ? query.Asin : Asin.Normalise(request.Asin),
        };
    }

    private IEnumerable<string> Validate(MetadataSearchRequest? request)
    {
        if (request is null)
        {
            yield break;
        }

        if (request.Query is { Length: > MaxQueryLength })
        {
            yield return $"The search text must be {MaxQueryLength} characters or fewer.";
        }

        if (!string.IsNullOrWhiteSpace(request.Isbn) && Isbn.Normalise(request.Isbn) is null)
        {
            yield return "The ISBN is not valid.";
        }

        if (!string.IsNullOrWhiteSpace(request.Asin) && Asin.Normalise(request.Asin) is null)
        {
            yield return "The ASIN is not valid.";
        }

        foreach (var id in (request.Providers ?? []).Where(id => client.Registry.Find(id) is null))
        {
            yield return $"Unknown provider '{id}'.";
        }
    }

    private IEnumerable<string> Validate(MetadataApplyRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Provider) || client.Registry.Find(request.Provider) is null)
        {
            yield return "A known provider is required.";
        }

        if (string.IsNullOrWhiteSpace(request.CandidateId))
        {
            yield return "A candidate id is required.";
        }

        foreach (var field in (request.Fields ?? []).Where(f => !MetadataFields.IsKnown(f)))
        {
            yield return $"Unknown field '{field}'.";
        }

        if ((request.Fields is null || request.Fields.Count == 0) && request.IncludeCover != true)
        {
            yield return "Choose at least one field or the cover.";
        }
    }

    private static readonly HashSet<string> PreviewTypes = new(StringComparer.Ordinal) { "image/jpeg", "image/png", "image/webp", "image/gif", "image/avif" };

    public async Task<FetchedImage?> CandidateCoverAsync(int publicationId, string provider, string candidateId, CancellationToken cancellationToken)
    {
        return candidates.Find(publicationId, provider, candidateId)?.CoverUrl is { } url ? await CoverPreviewAsync(provider, url, cancellationToken) : null;
    }

    public async Task<FetchedImage?> CoverPreviewAsync(string provider, Uri url, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(url);
        if (!(await settings.GetAsync(cancellationToken)).IsActive)
        {
            return null;
        }

        var image = await client.FetchImageAsync(provider, url, cancellationToken);
        return image is not null && PreviewTypes.Contains(image.MediaType) ? image : null;
    }

    private async Task<bool> SetCoverAsync(int publicationId, MetadataCandidate candidate, CancellationToken cancellationToken)
    {
        if (candidate.CoverUrl is null)
        {
            return false;
        }

        var image = await client.FetchImageAsync(candidate.Provider, candidate.CoverUrl, cancellationToken);
        return image is not null && await covers.SetCustomAsync(db, publicationId, image.Data, cancellationToken) == CoverUpdateResult.Updated;
    }

    private CandidateView View(ScoredCandidate scored, MetadataValues current, PublicationContext context)
    {
        var c = scored.Candidate;
        var info = client.Registry.Find(c.Provider)!.Info;
        var fields = MetadataFields.All.Select(f => new FieldComparison(
            f,
            context.Locks.Contains(f),
            Overridden(f, context.View.Override),
            f == MetadataFields.Cover ? !context.HasCover : IsEmpty(f, current),
            IsEmpty(f, c),
            f == MetadataFields.Cover ? c.CoverUrl is not null : !IsEmpty(f, c) && !Same(f, c, current))).ToList();
        return new CandidateView(c.Provider, info.Name, c.CandidateId, scored.Score, scored.Breakdown, c.MatchedByIdentifier, MediaKindNames.Of(c.MediaKind), c.Isbn13, c.Isbn10, c.Asin, c.PageCount, c.SourceUrl, Values(c), fields);
    }

    private static MetadataQueryView QueryView(MetadataQuery q) => new(q.Title, q.Authors, q.Isbn, q.Asin, q.Year, q.Series, q.SeriesPosition, MediaKindNames.Of(q.MediaKind), q.FreeText);

    private static AdminResult<T> NotFound<T>() => AdminResult.Fail<T>(StatusCodes.Status404NotFound, "The publication does not exist.");

    private static AdminResult<T> Disabled<T>() => AdminResult.Fail<T>(StatusCodes.Status409Conflict, "Online metadata is turned off. Enable it in the metadata settings first.");
}
