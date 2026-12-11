using System.Threading.Channels;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Opdsy.Server.Admin.Libraries;
using Opdsy.Server.Auth;
using Opdsy.Server.Auth.Audit;
using Opdsy.Server.Auth.Users;
using Opdsy.Server.Data;
using Opdsy.Server.Library.Scanning;
using Opdsy.Server.Metadata.Online;

namespace Opdsy.Server.Admin.OnlineMetadata;

public sealed record SuggestionScanRequest(int? LibraryId);

public sealed record SuggestionScanView(string Status, int? LibraryId, int Total, int Processed, int Found, int Failed, DateTimeOffset? StartedAt, DateTimeOffset? CompletedAt, string? RequestedBy, int Rated = 0, int Matched = 0);

public static class SuggestionScanStatus
{
    public const string Idle = "idle";
    public const string Running = "running";
    public const string Completed = "completed";
    public const string Cancelled = "cancelled";
}

public sealed partial class MetadataSuggestionScanner(
    OnlineMetadataSettingsService settings,
    IServiceScopeFactory scopes,
    LibraryCatalogue catalogue,
    TimeProvider time,
    ILogger<MetadataSuggestionScanner> logger) : BackgroundService
{
    private readonly Channel<Run> queue = Channel.CreateUnbounded<Run>(new UnboundedChannelOptions { SingleReader = true });
    public const string ImportActor = "import";
    public const string RatingActor = "ratings";
    public const string MatchActor = "auto-match";
    public const int FastScanWorkers = 4;

    private readonly Lock gate = new();
    private Run? current;

    public SuggestionScanView Status()
    {
        lock (gate)
        {
            return current?.View() ?? new SuggestionScanView(SuggestionScanStatus.Idle, null, 0, 0, 0, 0, null, null, null);
        }
    }

    public async Task<AdminResult<SuggestionScanView>> QueueAsync(SuggestionScanRequest request, AuditActor actor, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(actor);
        if (!(await settings.GetAsync(cancellationToken)).IsActive)
        {
            return AdminResult.Fail<SuggestionScanView>(StatusCodes.Status409Conflict, "Online metadata is turned off. Enable it in the metadata settings first.");
        }

        await using var scope = scopes.CreateAsyncScope();
        var ids = await LoadIdsAsync(scope.ServiceProvider.GetRequiredService<OpdsyDbContext>(), request.LibraryId, cancellationToken);
        if (ids is null)
        {
            return AdminResult.Fail<SuggestionScanView>(StatusCodes.Status404NotFound, LibraryAdminService.NotFound);
        }

        Run run;
        lock (gate)
        {
            if (current is { IsFinished: false })
            {
                return AdminResult.Fail<SuggestionScanView>(StatusCodes.Status409Conflict, "A suggestion scan is already running.");
            }

            run = new Run(request.LibraryId, ids, actor.UserName ?? "admin");
            current = run;
        }

        queue.Writer.TryWrite(run);
        var audit = scope.ServiceProvider.GetRequiredService<IAuditLog>();
        var scopeText = request.LibraryId is { } id ? $"library {id}" : "all libraries";
        await audit.WriteAsync(new AuditEntry(AuditEventTypes.MetadataSuggestionScanStarted, actor, $"Started a metadata suggestion scan of {ids.Count} publications in {scopeText}."), cancellationToken);
        return AdminResult.Ok(run.View());
    }

    public void QueueNew(int libraryId, IReadOnlyList<int> ids)
    {
        ArgumentNullException.ThrowIfNull(ids);
        if (ids.Count > 0)
        {
            queue.Writer.TryWrite(new Run(libraryId, ids, ImportActor));
            LogNewQueued(ids.Count, libraryId);
        }
    }

    private async Task<List<int>?> LoadIdsAsync(OpdsyDbContext db, int? libraryId, CancellationToken cancellationToken)
    {
        if (libraryId is { } id && !await db.Libraries.AnyAsync(l => l.Id == id, cancellationToken))
        {
            return null;
        }

        return await db.Publications.AsNoTracking()
            .Where(p => p.UnavailableSince == null && p.Files.Any(f => !f.IsMissing && (libraryId == null || f.LibraryId == libraryId)))
            .Matchable(catalogue.SubfolderMatchingSkipped)
            .Where(p => p.Rating == null || !db.MetadataSuggestions.Any(m => m.PublicationId == p.Id && m.Status == SuggestionStatus.Applied))
            .OrderBy(p => p.Id).Select(p => p.Id).ToListAsync(cancellationToken);
    }

    public bool Cancel()
    {
        lock (gate)
        {
            if (current is not { IsFinished: false })
            {
                return false;
            }

            current.CancelRequested = true;
            return true;
        }
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await foreach (var run in queue.Reader.ReadAllAsync(stoppingToken))
            {
                await RunAsync(run, stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Shutdown was requested, so stop quietly.
        }
    }

    private async Task RunAsync(Run run, CancellationToken stoppingToken)
    {
        lock (gate)
        {
            current = run;
        }

        run.Start(time.GetUtcNow());
        var snapshot = await settings.GetAsync(stoppingToken);
        var matchable = await MatchableAsync(run.Ids, stoppingToken);
        using var writes = new SemaphoreSlim(1, 1);
        var parallel = new ParallelOptions { MaxDegreeOfParallelism = snapshot.FastScanEnabled ? FastScanWorkers : 1, CancellationToken = stoppingToken };
        await Parallel.ForEachAsync(run.Ids, parallel, async (id, token) =>
        {
            if (run.CancelRequested)
            {
                return;
            }

            if (!matchable.Contains(id))
            {
                run.Record(false, failed: false, rated: false, matched: false);
                return;
            }

            await CheckAsync(run, id, snapshot, writes, token);
        });

        if (run.CancelRequested)
        {
            run.Finish(SuggestionScanStatus.Cancelled, time.GetUtcNow());
            return;
        }

        run.Finish(SuggestionScanStatus.Completed, time.GetUtcNow());
        LogScanCompleted(run.Ids.Count, run.Found);
    }

    private async Task CheckAsync(Run run, int id, OnlineMetadataSnapshot snapshot, SemaphoreSlim writes, CancellationToken stoppingToken)
    {
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            var lookup = scope.ServiceProvider.GetRequiredService<MetadataLookupService>();
            var suggestions = scope.ServiceProvider.GetRequiredService<MetadataSuggestionService>();
            var draft = await lookup.SuggestAsync(id, stoppingToken, snapshot.FastScanEnabled);
            await writes.WaitAsync(stoppingToken);
            try
            {
                var rated = draft?.Rating is { } rating
                    && (await lookup.ApplyCandidateAsync(id, rating, [MetadataFields.Rating], new AuditActor(null, RatingActor, null), stoppingToken)).Value?.Applied.Count > 0;
                var suggested = draft is { Fields.Count: > 0 };
                await suggestions.RecordAsync(id, suggested ? draft : null, stoppingToken);
                var matched = suggested && snapshot.AutoFillEnabled && draft!.Score >= snapshot.AutoFillThreshold
                    && await suggestions.MatchAsync(id, draft.MatchFields ?? [], new AuditActor(null, MatchActor, null), stoppingToken);
                run.Record(suggested && !matched, failed: false, rated, matched);
            }
            finally
            {
                writes.Release();
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            LogItemFailed(ex, id);
            run.Record(false, failed: true, rated: false, matched: false);
        }
    }

    private async Task<HashSet<int>> MatchableAsync(IReadOnlyList<int> ids, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<OpdsyDbContext>();
        var found = await db.Publications.AsNoTracking().Where(p => ids.Contains(p.Id)).Matchable(catalogue.SubfolderMatchingSkipped)
            .Where(p => p.Rating == null || !db.MetadataSuggestions.Any(m => m.PublicationId == p.Id && m.Status == SuggestionStatus.Applied)).Select(p => p.Id).ToListAsync(cancellationToken);
        return [.. found];
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Queued a metadata suggestion check of {Count} new publications in library {LibraryId}")]
    private partial void LogNewQueued(int count, int libraryId);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Metadata suggestions could not be checked for publication {PublicationId}")]
    private partial void LogItemFailed(Exception exception, int publicationId);

    [LoggerMessage(Level = LogLevel.Information, Message = "Metadata suggestion scan finished: {Count} publications checked, {Found} suggestions")]
    private partial void LogScanCompleted(int count, int found);

    private sealed class Run(int? libraryId, IReadOnlyList<int> ids, string requestedBy)
    {
        private readonly Lock gate = new();
        private string status = SuggestionScanStatus.Running;
        private int processed;
        private int found;
        private int failed;
        private int rated;
        private int matched;
        private DateTimeOffset? startedAt;
        private DateTimeOffset? completedAt;

        public IReadOnlyList<int> Ids { get; } = ids;

        public volatile bool CancelRequested;

        public int Found
        {
            get
            {
                lock (gate)
                {
                    return found;
                }
            }
        }

        public bool IsFinished
        {
            get
            {
                lock (gate)
                {
                    return completedAt is not null;
                }
            }
        }

        public void Start(DateTimeOffset now)
        {
            lock (gate)
            {
                startedAt = now;
            }
        }

        public void Record(bool suggested, bool failed, bool rated, bool matched)
        {
            lock (gate)
            {
                processed++;
                this.matched += matched ? 1 : 0;
                this.rated += rated ? 1 : 0;
                found += suggested ? 1 : 0;
                this.failed += failed ? 1 : 0;
            }
        }

        public void Finish(string finalStatus, DateTimeOffset now)
        {
            lock (gate)
            {
                status = finalStatus;
                completedAt = now;
            }
        }

        public SuggestionScanView View()
        {
            lock (gate)
            {
                return new SuggestionScanView(status, libraryId, Ids.Count, processed, found, failed, startedAt, completedAt, requestedBy, rated, matched);
            }
        }
    }
}
