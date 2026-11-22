using System.Collections.Concurrent;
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

namespace Opdsy.Server.Admin.OnlineMetadata;

public sealed record MetadataJobRequest(IReadOnlyList<int>? PublicationIds, string? Mode);

public sealed record MetadataJobItemView(int PublicationId, string Status, double? Score, string? Provider, IReadOnlyList<string> Fields, string? Message);

public sealed record MetadataJobView(
    string Id,
    string Mode,
    string Status,
    string Trigger,
    string? RequestedBy,
    int Total,
    int Processed,
    int Applied,
    int Failed,
    DateTimeOffset CreatedAt,
    DateTimeOffset? StartedAt,
    DateTimeOffset? CompletedAt,
    IReadOnlyList<MetadataJobItemView>? Items);

public static class MetadataJobModes
{
    public const string FillEmpty = "fillEmpty";
    public const string PreferProvider = "preferProvider";

    public static AutoFillMode? Parse(string? value) => value switch
    {
        null or "" or FillEmpty => AutoFillMode.FillEmpty,
        PreferProvider => AutoFillMode.PreferProvider,
        _ => null,
    };

    public static string Name(AutoFillMode mode) => mode == AutoFillMode.PreferProvider ? PreferProvider : FillEmpty;
}

public static class MetadataJobStatus
{
    public const string Queued = "queued";
    public const string Running = "running";
    public const string Completed = "completed";
    public const string Cancelled = "cancelled";
}

public sealed partial class MetadataJobRunner(
    ScanCoordinator coordinator,
    OnlineMetadataSettingsService settings,
    MetadataSuggestionScanner suggestions,
    IServiceScopeFactory scopes,
    TimeProvider time,
    ILogger<MetadataJobRunner> logger) : BackgroundService
{
    public const int MaxPublications = 500;
    public const int MaxJobs = 50;
    public const string AutoFillActor = "auto-fill";

    private readonly Channel<Job> queue = Channel.CreateUnbounded<Job>(new UnboundedChannelOptions { SingleReader = true });
    private readonly ConcurrentDictionary<string, Job> jobs = new(StringComparer.Ordinal);
    private readonly ConcurrentQueue<string> order = new();

    public override Task StartAsync(CancellationToken cancellationToken)
    {
        coordinator.ScanCompleted += OnScanCompleted;
        return base.StartAsync(cancellationToken);
    }

    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        coordinator.ScanCompleted -= OnScanCompleted;
        await base.StopAsync(cancellationToken);
    }

    public async Task<AdminResult<MetadataJobView>> QueueAsync(MetadataJobRequest request, AuditActor actor, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(actor);
        var mode = MetadataJobModes.Parse(request.Mode);
        var ids = (request.PublicationIds ?? []).Distinct().ToList();
        var errors = new List<string>();
        if (mode is null)
        {
            errors.Add($"The mode must be '{MetadataJobModes.FillEmpty}' or '{MetadataJobModes.PreferProvider}'.");
        }

        if (ids.Count == 0)
        {
            errors.Add("At least one publication id is required.");
        }
        else if (ids.Count > MaxPublications)
        {
            errors.Add($"A job can include at most {MaxPublications} publications.");
        }

        if (errors.Count > 0)
        {
            return AdminResult.Fail<MetadataJobView>(StatusCodes.Status400BadRequest, "The metadata job is not valid.", errors);
        }

        if (!(await settings.GetAsync(cancellationToken)).IsActive)
        {
            return AdminResult.Fail<MetadataJobView>(StatusCodes.Status409Conflict, "Online metadata is turned off. Enable it in the metadata settings first.");
        }

        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<OpdsyDbContext>();
        var known = await db.Publications.AsNoTracking().Where(p => ids.Contains(p.Id)).Select(p => p.Id).ToListAsync(cancellationToken);
        if (known.Count == 0)
        {
            return AdminResult.Fail<MetadataJobView>(StatusCodes.Status404NotFound, "None of the publications exist.");
        }

        var job = Enqueue([.. ids.Where(known.Contains)], mode!.Value, "manual", actor.UserName);
        await scope.ServiceProvider.GetRequiredService<IAuditLog>().WriteAsync(
            new AuditEntry(AuditEventTypes.MetadataJobQueued, actor, $"Queued metadata job {job.Id} ({MetadataJobModes.Name(job.Mode)}) for {job.Ids.Count} publications."),
            cancellationToken);
        return AdminResult.Ok(job.View(true));
    }

    public MetadataJobView? Get(string id) => jobs.TryGetValue(id, out var job) ? job.View(true) : null;

    public IReadOnlyList<MetadataJobView> List() =>
        [.. jobs.Values.OrderByDescending(j => j.CreatedAt).ThenByDescending(j => j.Sequence).Select(j => j.View(false))];

    public bool Cancel(string id)
    {
        if (!jobs.TryGetValue(id, out var job) || job.Status is MetadataJobStatus.Completed or MetadataJobStatus.Cancelled)
        {
            return false;
        }

        job.CancelRequested = true;
        return true;
    }

    public async Task AutoFillAfterScanAsync(ScanResult result, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(result);
        if (result.Counters.Added == 0 || result.ScanId is null)
        {
            return;
        }

        var snapshot = await settings.GetAsync(cancellationToken);
        if (!snapshot.IsActive || !(snapshot.AutoFillEnabled || snapshot.CheckNewEnabled))
        {
            return;
        }

        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<OpdsyDbContext>();
        var scan = await db.LibraryScans.AsNoTracking().FirstOrDefaultAsync(s => s.Id == result.ScanId, cancellationToken);
        if (scan is null)
        {
            return;
        }

        var rows = await db.LibraryFiles.AsNoTracking()
            .Where(f => f.LibraryId == result.LibraryId && f.LastSeenScanId == scan.Id && f.PublicationId != null)
            .Select(f => new { Id = f.PublicationId!.Value, f.Publication!.Added })
            .ToListAsync(cancellationToken);
        var ids = rows.Where(r => r.Added >= scan.StartedAt).Select(r => r.Id).Distinct().Order().ToList();
        if (!snapshot.AutoFillEnabled)
        {
            suggestions.QueueNew(result.LibraryId, ids);
            return;
        }

        foreach (var chunk in ids.Chunk(MaxPublications))
        {
            var job = Enqueue(chunk, AutoFillMode.FillEmpty, "scan", AutoFillActor);
            job.CheckAfter = snapshot.CheckNewEnabled ? result.LibraryId : null;
            LogAutoFillQueued(job.Id, chunk.Length, result.LibraryId);
        }
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await foreach (var job in queue.Reader.ReadAllAsync(stoppingToken))
            {
                await RunAsync(job, stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            queue.Writer.TryComplete();
        }
    }

    private Job Enqueue(IReadOnlyList<int> ids, AutoFillMode mode, string trigger, string? requestedBy)
    {
        var job = new Job(Guid.NewGuid().ToString("N"), ids, mode, trigger, requestedBy, time.GetUtcNow(), Interlocked.Increment(ref sequence));
        jobs[job.Id] = job;
        order.Enqueue(job.Id);
        Trim();
        queue.Writer.TryWrite(job);
        return job;
    }

    private long sequence;

    private void Trim()
    {
        while (jobs.Count > MaxJobs && order.TryPeek(out var oldest) && jobs.TryGetValue(oldest, out var job) && job.Status is MetadataJobStatus.Completed or MetadataJobStatus.Cancelled)
        {
            order.TryDequeue(out _);
            jobs.TryRemove(oldest, out _);
        }
    }

    private async Task RunAsync(Job job, CancellationToken stoppingToken)
    {
        if (job.CancelRequested)
        {
            job.Finish(MetadataJobStatus.Cancelled, time.GetUtcNow());
            return;
        }

        job.Start(time.GetUtcNow());
        var actor = job.RequestedBy ?? "admin";
        foreach (var id in job.Ids)
        {
            if (job.CancelRequested)
            {
                job.Finish(MetadataJobStatus.Cancelled, time.GetUtcNow());
                Trim();
                return;
            }

            AutoFillOutcome outcome;
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var lookup = scope.ServiceProvider.GetRequiredService<MetadataLookupService>();
                outcome = await lookup.AutoFillAsync(id, job.Mode, actor, stoppingToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                LogItemFailed(ex, id, job.Id);
                outcome = new AutoFillOutcome(AutoFillStatus.Failed, null, null, [], false, "The publication could not be updated.");
            }

            job.Add(new MetadataJobItemView(id, outcome.Status, outcome.Score, outcome.Provider, outcome.Fields, outcome.Message));
        }

        job.Finish(MetadataJobStatus.Completed, time.GetUtcNow());
        LogJobCompleted(job.Id, job.Ids.Count, job.AppliedCount);
        Trim();
        if (job.CheckAfter is { } libraryId)
        {
            suggestions.QueueNew(libraryId, job.Ids);
        }
    }

    private void OnScanCompleted(object? sender, ScanResult result) =>
        _ = Task.Run(async () =>
        {
            try
            {
                await AutoFillAfterScanAsync(result, CancellationToken.None);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                LogAutoFillFailed(ex, result.LibraryId);
            }
        });

    [LoggerMessage(Level = LogLevel.Information, Message = "Queued online metadata auto-fill job {JobId} for {Count} new publications in library {LibraryId}")]
    private partial void LogAutoFillQueued(string jobId, int count, int libraryId);

    [LoggerMessage(Level = LogLevel.Information, Message = "Online metadata job {JobId} finished: {Count} publications, {Applied} updated")]
    private partial void LogJobCompleted(string jobId, int count, int applied);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Online metadata could not be applied to publication {PublicationId} in job {JobId}")]
    private partial void LogItemFailed(Exception exception, int publicationId, string jobId);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Online metadata auto-fill could not be queued after a scan of library {LibraryId}")]
    private partial void LogAutoFillFailed(Exception exception, int libraryId);

    private sealed class Job(string id, IReadOnlyList<int> ids, AutoFillMode mode, string trigger, string? requestedBy, DateTimeOffset createdAt, long sequence)
    {
        private readonly Lock gate = new();
        private readonly List<MetadataJobItemView> items = [];

        public string Id { get; } = id;
        public IReadOnlyList<int> Ids { get; } = ids;
        public AutoFillMode Mode { get; } = mode;
        public string? RequestedBy { get; } = requestedBy;
        public DateTimeOffset CreatedAt { get; } = createdAt;
        public long Sequence { get; } = sequence;
        public string Status { get; private set; } = MetadataJobStatus.Queued;
        public volatile bool CancelRequested;
        public int? CheckAfter { get; set; }
        private DateTimeOffset? startedAt;
        private DateTimeOffset? completedAt;

        public int AppliedCount
        {
            get
            {
                lock (gate)
                {
                    return items.Count(i => i.Status == AutoFillStatus.Applied);
                }
            }
        }

        public void Start(DateTimeOffset now)
        {
            lock (gate)
            {
                Status = MetadataJobStatus.Running;
                startedAt = now;
            }
        }

        public void Finish(string status, DateTimeOffset now)
        {
            lock (gate)
            {
                Status = status;
                completedAt = now;
            }
        }

        public void Add(MetadataJobItemView item)
        {
            lock (gate)
            {
                items.Add(item);
            }
        }

        public MetadataJobView View(bool includeItems)
        {
            lock (gate)
            {
                return new MetadataJobView(
                    Id,
                    MetadataJobModes.Name(Mode),
                    Status,
                    trigger,
                    RequestedBy,
                    Ids.Count,
                    items.Count,
                    items.Count(i => i.Status == AutoFillStatus.Applied),
                    items.Count(i => i.Status == AutoFillStatus.Failed),
                    CreatedAt,
                    startedAt,
                    completedAt,
                    includeItems ? [.. items] : null);
            }
        }
    }
}
