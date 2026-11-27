using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Opdsy.Server.Admin.Libraries;
using Opdsy.Server.Admin.Publications;
using Opdsy.Server.Auth;
using Opdsy.Server.Auth.Audit;
using Opdsy.Server.Auth.Users;
using Opdsy.Server.Data;
using Opdsy.Server.Data.Entities;
using Opdsy.Server.Library.Paths;
using Opdsy.Server.Library.Publications;
using Opdsy.Server.Library.Scanning;
using Opdsy.Server.Metadata;
using Opdsy.Server.Metadata.Online;
using static Opdsy.Server.Admin.OnlineMetadata.MetadataFieldValues;

namespace Opdsy.Server.Admin.OnlineMetadata;

public static class SuggestionStatus
{
    public const string Pending = "pending";
    public const string Applied = "applied";
    public const string Dismissed = "dismissed";

    public static bool IsKnown(string? value) => value is Pending or Applied or Dismissed;
}

public static class SuggestionTargets
{
    public const string Server = "server";
    public const string File = "file";
}

public sealed record MetadataSuggestionView(
    int Id,
    int PublicationId,
    string Title,
    IReadOnlyList<string> Authors,
    bool HasCover,
    string Provider,
    string ProviderName,
    string CandidateId,
    double Score,
    Uri? SourceUrl,
    IReadOnlyList<string> Fields,
    MetadataValues Current,
    MetadataValues Proposed,
    bool CanWriteFile,
    string Status,
    DateTimeOffset CreatedAt);

public sealed record MetadataSuggestionApplyRequest(string? Target, IReadOnlyList<string>? Fields, MetadataSuggestionEdits? Values = null);

public sealed record MetadataSuggestionEdits(
    string? Title = null,
    string? Subtitle = null,
    IReadOnlyList<string>? Authors = null,
    string? Description = null,
    string? Publisher = null,
    DateOnly? Published = null,
    string? Language = null,
    string? Series = null,
    decimal? SeriesPosition = null,
    IReadOnlyList<string>? Tags = null);

public sealed record MetadataSuggestionApplyView(int Id, string Target, IReadOnlyList<string> Applied, IReadOnlyList<string> Written, MetadataApplyView Result);

public sealed record MetadataSuggestionBulkRequest(double? MinScore, int? LibraryId, string? Target);

public sealed record MetadataSuggestionBulkView(int Applied, int Skipped, int Failed, int Remaining);

public sealed class MetadataSuggestionService(
    OpdsyDbContext db,
    MetadataLookupService lookup,
    MetadataOverrideService overrides,
    OnlineMetadataClient client,
    ILibraryScanScheduler scans,
    IAuditLog audit,
    TimeProvider time)
{
    public const int DefaultTake = 25;
    public const int MaxTake = 100;
    public const int MaxBulk = 500;
    public const double DefaultBulkScore = 0.85;
    private const int MaxText = 1000;
    private const int MaxDescription = 20_000;
    private const int MaxNames = 50;

    private static readonly string[] FileFields =
    [
        MetadataFields.Title, MetadataFields.Subtitle, MetadataFields.Authors, MetadataFields.Description, MetadataFields.Publisher,
        MetadataFields.Published, MetadataFields.Language, MetadataFields.Series, MetadataFields.Tags,
    ];

    public async Task<PagedResult<MetadataSuggestionView>> ListAsync(int? libraryId, double? minScore, string? status, int? skip, int? take, CancellationToken cancellationToken)
    {
        var query = Filter(libraryId, minScore, SuggestionStatus.IsKnown(status) ? status! : SuggestionStatus.Pending);
        var total = await query.CountAsync(cancellationToken);
        var offset = Math.Max(skip ?? 0, 0);
        var limit = Math.Clamp(take ?? DefaultTake, 1, MaxTake);
        var rows = await query.OrderByDescending(s => s.Score).ThenBy(s => s.Id).Skip(offset).Take(limit).ToListAsync(cancellationToken);
        var writable = await WritableAsync([.. rows.Select(r => r.PublicationId)], cancellationToken);
        var covers = await db.Images.AsNoTracking().Where(i => rows.Select(r => r.PublicationId).Contains(i.PublicationId) && i.Rel == Library.Covers.CoverStore.FullRel)
            .Select(i => i.PublicationId).ToListAsync(cancellationToken);
        var views = new List<MetadataSuggestionView>(rows.Count);
        foreach (var row in rows)
        {
            var current = await overrides.GetAsync(row.PublicationId, cancellationToken);
            var candidate = Read(row);
            if (current is null || candidate is null)
            {
                continue;
            }

            var values = Values(current.Effective);
            views.Add(new MetadataSuggestionView(
                row.Id, row.PublicationId, values.Title ?? "", values.Authors, covers.Contains(row.PublicationId),
                row.Provider, client.Registry.Find(row.Provider)?.Info.Name ?? row.Provider, row.CandidateId, row.Score, candidate.SourceUrl,
                Split(row.Fields), values, Values(candidate), writable.Contains(row.PublicationId), row.Status, row.CreatedAt));
        }

        return new PagedResult<MetadataSuggestionView>(total, offset, limit, views);
    }

    public async Task RecordAsync(int publicationId, SuggestionDraft? draft, CancellationToken cancellationToken)
    {
        var existing = await db.MetadataSuggestions.FirstOrDefaultAsync(s => s.PublicationId == publicationId, cancellationToken);
        if (draft is null)
        {
            if (existing is { Status: SuggestionStatus.Pending })
            {
                db.MetadataSuggestions.Remove(existing);
                await db.SaveChangesAsync(cancellationToken);
            }

            return;
        }

        var candidate = draft.Candidate;
        if (existing is { Status: SuggestionStatus.Applied } || (existing is { Status: SuggestionStatus.Dismissed } && existing.Provider == candidate.Provider && existing.CandidateId == candidate.CandidateId))
        {
            return;
        }

        if (existing is null)
        {
            existing = new MetadataSuggestion { PublicationId = publicationId, Provider = "", CandidateId = "", Fields = "", Candidate = "", Status = SuggestionStatus.Pending };
            db.MetadataSuggestions.Add(existing);
        }

        existing.Provider = candidate.Provider;
        existing.CandidateId = candidate.CandidateId;
        existing.Score = Math.Round(draft.Score, 4);
        existing.Fields = string.Join(',', draft.Fields);
        existing.Candidate = JsonSerializer.Serialize(candidate, OnlineMetadataJsonContext.Default.MetadataCandidate);
        existing.Status = SuggestionStatus.Pending;
        existing.CreatedAt = time.GetUtcNow();
        existing.ResolvedAt = null;
        existing.ResolvedBy = null;
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task<AdminResult<MetadataSuggestionApplyView>> ApplyAsync(int id, MetadataSuggestionApplyRequest request, AuditActor actor, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(actor);
        var target = request.Target ?? SuggestionTargets.Server;
        if (target is not (SuggestionTargets.Server or SuggestionTargets.File))
        {
            return AdminResult.Fail<MetadataSuggestionApplyView>(StatusCodes.Status400BadRequest, "The target must be 'server' or 'file'.");
        }

        var unknown = (request.Fields ?? []).Where(f => !MetadataFields.IsKnown(f)).ToList();
        if (unknown.Count > 0)
        {
            return AdminResult.Fail<MetadataSuggestionApplyView>(StatusCodes.Status400BadRequest, "The fields are not valid.", [.. unknown.Select(f => $"Unknown field '{f}'.")]);
        }

        var suggestion = await db.MetadataSuggestions.FirstOrDefaultAsync(s => s.Id == id, cancellationToken);
        if (suggestion is null)
        {
            return AdminResult.Fail<MetadataSuggestionApplyView>(StatusCodes.Status404NotFound, "The suggestion does not exist.");
        }

        if (suggestion.Status != SuggestionStatus.Pending)
        {
            return AdminResult.Fail<MetadataSuggestionApplyView>(StatusCodes.Status409Conflict, "The suggestion has already been handled.");
        }

        var errors = Validate(request.Values);
        if (errors.Count > 0)
        {
            return AdminResult.Fail<MetadataSuggestionApplyView>(StatusCodes.Status400BadRequest, "The edited values are not valid.", errors);
        }

        return await ApplyAsync(suggestion, target, request.Fields is { Count: > 0 } chosen ? chosen : Split(suggestion.Fields), actor, cancellationToken, request.Values);
    }

    private static List<string> Validate(MetadataSuggestionEdits? edits)
    {
        if (edits is null)
        {
            return [];
        }

        var errors = new List<string>();
        void Check(string? value, int max, string field)
        {
            if (value is { Length: > 0 } && value.Length > max)
            {
                errors.Add($"The {field} must be {max} characters or fewer.");
            }
        }

        Check(edits.Title, MaxText, MetadataFields.Title);
        Check(edits.Subtitle, MaxText, MetadataFields.Subtitle);
        Check(edits.Publisher, MaxText, MetadataFields.Publisher);
        Check(edits.Language, 35, MetadataFields.Language);
        Check(edits.Series, MaxText, MetadataFields.Series);
        Check(edits.Description, MaxDescription, MetadataFields.Description);
        if (edits.Authors is { } authors && (authors.Count > MaxNames || authors.Any(a => a is null || a.Length > MaxText)))
        {
            errors.Add($"Up to {MaxNames} authors of {MaxText} characters or fewer are allowed.");
        }

        if (edits.Tags is { } tags && (tags.Count > MaxNames || tags.Any(t => t is null || t.Length > MaxText)))
        {
            errors.Add($"Up to {MaxNames} tags of {MaxText} characters or fewer are allowed.");
        }

        if (edits.SeriesPosition is { } position && position is < -999_999 or > 999_999)
        {
            errors.Add("The series position is out of range.");
        }

        return errors;
    }

    private static MetadataCandidate Edit(MetadataCandidate candidate, MetadataSuggestionEdits? edits, IReadOnlyCollection<string> fields)
    {
        if (edits is null)
        {
            return candidate;
        }

        var text = candidate with
        {
            Title = fields.Contains(MetadataFields.Title) ? Text(edits.Title, candidate.Title) ?? "" : candidate.Title,
            Subtitle = fields.Contains(MetadataFields.Subtitle) ? Text(edits.Subtitle, candidate.Subtitle) : candidate.Subtitle,
            Description = fields.Contains(MetadataFields.Description) ? Text(edits.Description, candidate.Description) : candidate.Description,
            Publisher = fields.Contains(MetadataFields.Publisher) ? Text(edits.Publisher, candidate.Publisher) : candidate.Publisher,
            Language = fields.Contains(MetadataFields.Language) ? Text(edits.Language, candidate.Language) : candidate.Language,
        };
        return EditStructured(text, edits, fields);
    }

    private static MetadataCandidate EditStructured(MetadataCandidate candidate, MetadataSuggestionEdits edits, IReadOnlyCollection<string> fields)
    {
        var series = fields.Contains(MetadataFields.Series);
        return candidate with
        {
            Authors = fields.Contains(MetadataFields.Authors) ? List(edits.Authors, candidate.Authors) : candidate.Authors,
            Tags = fields.Contains(MetadataFields.Tags) ? List(edits.Tags, candidate.Tags) : candidate.Tags,
            Published = fields.Contains(MetadataFields.Published) ? edits.Published ?? candidate.Published : candidate.Published,
            Series = series ? Text(edits.Series, candidate.Series) : candidate.Series,
            SeriesPosition = series ? edits.SeriesPosition ?? candidate.SeriesPosition : candidate.SeriesPosition,
        };
    }

    private static string? Text(string? edited, string? original) => edited is null ? original : edited.Trim() is { Length: > 0 } value ? value : null;

    private static IReadOnlyList<string> List(IReadOnlyList<string>? edited, IReadOnlyList<string> original) =>
        edited is null ? original : [.. edited.Select(v => v.Trim()).Where(v => v.Length > 0).Distinct(StringComparer.Ordinal)];

    public async Task<AdminResult<MetadataSuggestionBulkView>> ApplyAllAsync(MetadataSuggestionBulkRequest request, AuditActor actor, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var target = request.Target ?? SuggestionTargets.Server;
        if (target is not (SuggestionTargets.Server or SuggestionTargets.File))
        {
            return AdminResult.Fail<MetadataSuggestionBulkView>(StatusCodes.Status400BadRequest, "The target must be 'server' or 'file'.");
        }

        var minimum = Math.Clamp(request.MinScore ?? DefaultBulkScore, MetadataLookupService.MinimumSuggestionScore, 1);
        var batch = await Filter(request.LibraryId, minimum, SuggestionStatus.Pending).OrderByDescending(s => s.Score).ThenBy(s => s.Id).Take(MaxBulk).ToListAsync(cancellationToken);
        var writable = target == SuggestionTargets.File ? await WritableAsync([.. batch.Select(s => s.PublicationId)], cancellationToken) : [];
        int applied = 0, skipped = 0, failed = 0;
        foreach (var suggestion in batch)
        {
            if (target == SuggestionTargets.File && !writable.Contains(suggestion.PublicationId))
            {
                skipped++;
                continue;
            }

            var result = await ApplyAsync(suggestion, target, Split(suggestion.Fields), actor, cancellationToken);
            if (result.Succeeded)
            {
                applied++;
            }
            else
            {
                failed++;
            }
        }

        var remaining = await Filter(request.LibraryId, minimum, SuggestionStatus.Pending).CountAsync(cancellationToken);
        return AdminResult.Ok(new MetadataSuggestionBulkView(applied, skipped, failed, Math.Max(remaining - skipped - failed, 0)));
    }

    public async Task<FetchedImage?> CoverAsync(int id, CancellationToken cancellationToken)
    {
        var suggestion = await db.MetadataSuggestions.AsNoTracking().FirstOrDefaultAsync(s => s.Id == id, cancellationToken);
        return suggestion is not null && Read(suggestion)?.CoverUrl is { } url ? await lookup.CoverPreviewAsync(suggestion.Provider, url, cancellationToken) : null;
    }

    public async Task<AdminResult<MetadataSuggestionView?>> DismissAsync(int id, AuditActor actor, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(actor);
        var suggestion = await db.MetadataSuggestions.FirstOrDefaultAsync(s => s.Id == id, cancellationToken);
        if (suggestion is null)
        {
            return AdminResult.Fail<MetadataSuggestionView?>(StatusCodes.Status404NotFound, "The suggestion does not exist.");
        }

        Resolve(suggestion, SuggestionStatus.Dismissed, actor);
        await db.SaveChangesAsync(cancellationToken);
        await audit.WriteAsync(new AuditEntry(AuditEventTypes.MetadataSuggestionDismissed, actor, $"Dismissed the metadata suggestion for publication {suggestion.PublicationId}."), cancellationToken);
        return AdminResult.Ok<MetadataSuggestionView?>(null);
    }

    public async Task<bool> MatchAsync(int publicationId, IReadOnlyList<string> fields, AuditActor actor, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(fields);
        ArgumentNullException.ThrowIfNull(actor);
        var suggestion = await db.MetadataSuggestions.FirstOrDefaultAsync(s => s.PublicationId == publicationId && s.Status == SuggestionStatus.Pending, cancellationToken);
        return suggestion is not null && fields.Count > 0 && (await ApplyAsync(suggestion, SuggestionTargets.Server, fields, actor, cancellationToken)).Succeeded;
    }

    private async Task<AdminResult<MetadataSuggestionApplyView>> ApplyAsync(MetadataSuggestion suggestion, string target, IReadOnlyList<string> fields, AuditActor actor, CancellationToken cancellationToken, MetadataSuggestionEdits? edits = null)
    {
        var stored = Read(suggestion);
        if (stored is null)
        {
            return AdminResult.Fail<MetadataSuggestionApplyView>(StatusCodes.Status409Conflict, "The suggestion can no longer be read. Run the suggestion scan again.");
        }

        var candidate = Edit(stored, edits, fields);

        IReadOnlyList<string> written = [];
        if (target == SuggestionTargets.File)
        {
            var file = await WriteFileAsync(suggestion.PublicationId, candidate, fields, actor, cancellationToken);
            if (!file.Succeeded)
            {
                return AdminResult.Fail<MetadataSuggestionApplyView>(file.StatusCode, file.Error!, file.Errors);
            }

            written = file.Value!;
        }

        var result = await lookup.ApplyCandidateAsync(suggestion.PublicationId, candidate, fields, actor, cancellationToken);
        if (!result.Succeeded)
        {
            return AdminResult.Fail<MetadataSuggestionApplyView>(result.StatusCode, result.Error!, result.Errors);
        }

        Resolve(suggestion, SuggestionStatus.Applied, actor);
        await db.SaveChangesAsync(cancellationToken);
        return AdminResult.Ok(new MetadataSuggestionApplyView(suggestion.Id, target, result.Value!.Applied, written, result.Value));
    }

    private async Task<AdminResult<IReadOnlyList<string>>> WriteFileAsync(int publicationId, MetadataCandidate candidate, IReadOnlyList<string> fields, AuditActor actor, CancellationToken cancellationToken)
    {
        var files = await db.LibraryFiles.AsNoTracking().Include(f => f.Library)
            .Where(f => f.PublicationId == publicationId && !f.IsMissing).ToListAsync(cancellationToken);
        var targets = Targets(files);
        if (targets.Count == 0)
        {
            return AdminResult.Fail<IReadOnlyList<string>>(StatusCodes.Status409Conflict, MetadataFileWriter.UnsupportedReason(files.Select(f => f.RelativePath)));
        }

        var paths = new List<(LibraryFile File, string Path)>();
        foreach (var file in targets)
        {
            if (file.Library is null || file.Library.IsOffline || !new PathGuard(file.Library.RootPath).TryResolve(file.RelativePath, out var path) || !File.Exists(path))
            {
                return AdminResult.Fail<IReadOnlyList<string>>(StatusCodes.Status409Conflict, "The file is not available. Check that the library is online.");
            }

            paths.Add((file, path));
        }

        var locks = await db.MetadataFieldLocks.AsNoTracking().Where(l => l.PublicationId == publicationId).Select(l => l.Field).ToListAsync(cancellationToken);
        var update = Update(candidate, [.. fields.Where(f => FileFields.Contains(f) && !locks.Contains(f) && !IsEmpty(f, candidate))]);
        return await WriteFilesAsync(paths, update, actor, cancellationToken);
    }

    private static List<LibraryFile> Targets(List<LibraryFile> files)
    {
        var supported = files.Where(f => MetadataFileWriter.Supports(f.RelativePath)).ToList();
        var book = supported.Find(f => !MetadataFileWriter.IsAudio(f.RelativePath));
        return book is not null ? [book] : [.. supported.OrderBy(f => f.RelativePath, StringComparer.Ordinal)];
    }

    private async Task<AdminResult<IReadOnlyList<string>>> WriteFilesAsync(List<(LibraryFile File, string Path)> targets, BookMetadataUpdate update, AuditActor actor, CancellationToken cancellationToken)
    {
        var written = new List<string>();
        try
        {
            foreach (var (file, path) in targets)
            {
                var fields = await MetadataFileWriter.WriteAsync(path, update, targets.Count > 1, cancellationToken);
                written.AddRange(fields.Where(f => !written.Contains(f)));
                if (fields.Count > 0)
                {
                    await audit.WriteAsync(new AuditEntry(AuditEventTypes.MetadataFileWritten, actor, $"Wrote {string.Join(", ", fields)} into {file.RelativePath} in library {file.LibraryId}."), cancellationToken);
                }
            }

            return AdminResult.Ok<IReadOnlyList<string>>(written);
        }
        catch (InvalidBookException ex)
        {
            return AdminResult.Fail<IReadOnlyList<string>>(StatusCodes.Status409Conflict, ex.Message);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return AdminResult.Fail<IReadOnlyList<string>>(StatusCodes.Status409Conflict, "The file could not be updated. Check that OPDSy can write to the library directory.");
        }
        finally
        {
            foreach (var library in targets.Select(t => t.File.LibraryId).Distinct())
            {
                scans.RequestScan(library);
            }
        }
    }

    private static BookMetadataUpdate Update(MetadataCandidate c, IReadOnlyCollection<string> fields) => new()
    {
        Title = fields.Contains(MetadataFields.Title) ? c.Title : null,
        Subtitle = fields.Contains(MetadataFields.Subtitle) ? c.Subtitle : null,
        Authors = fields.Contains(MetadataFields.Authors) ? c.Authors : null,
        Description = fields.Contains(MetadataFields.Description) ? DescriptionSanitiser.Sanitise(c.Description) : null,
        Publisher = fields.Contains(MetadataFields.Publisher) ? c.Publisher : null,
        Published = fields.Contains(MetadataFields.Published) ? c.Published : null,
        Language = fields.Contains(MetadataFields.Language) ? c.Language : null,
        Series = fields.Contains(MetadataFields.Series) ? c.Series : null,
        SeriesPosition = fields.Contains(MetadataFields.Series) ? c.SeriesPosition : null,
        Tags = fields.Contains(MetadataFields.Tags) ? c.Tags : null,
    };

    private async Task<HashSet<int>> WritableAsync(IReadOnlyCollection<int> publicationIds, CancellationToken cancellationToken)
    {
        var files = await db.LibraryFiles.AsNoTracking()
            .Where(f => f.PublicationId != null && publicationIds.Contains(f.PublicationId.Value) && !f.IsMissing && !f.Library!.IsOffline)
            .Select(f => new { f.PublicationId, f.RelativePath }).ToListAsync(cancellationToken);
        return [.. files.Where(f => MetadataFileWriter.Supports(f.RelativePath)).Select(f => f.PublicationId!.Value)];
    }

    private IQueryable<MetadataSuggestion> Filter(int? libraryId, double? minScore, string status)
    {
        var query = db.MetadataSuggestions.AsNoTracking().Where(s => s.Status == status && s.Publication!.Files.Any(f => !f.IsMissing));
        if (minScore is { } min)
        {
            query = query.Where(s => s.Score >= min);
        }

        return libraryId is { } id ? query.Where(s => s.Publication!.Files.Any(f => f.LibraryId == id && !f.IsMissing)) : query;
    }

    private void Resolve(MetadataSuggestion suggestion, string status, AuditActor actor)
    {
        db.MetadataSuggestions.Attach(suggestion);
        suggestion.Status = status;
        suggestion.ResolvedAt = time.GetUtcNow();
        suggestion.ResolvedBy = actor.UserName is { Length: > 64 } name ? name[..64] : actor.UserName;
    }

    private static MetadataCandidate? Read(MetadataSuggestion suggestion)
    {
        try
        {
            return JsonSerializer.Deserialize(suggestion.Candidate, OnlineMetadataJsonContext.Default.MetadataCandidate);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static List<string> Split(string fields) => [.. fields.Split(',', StringSplitOptions.RemoveEmptyEntries)];
}
