using System.Collections.Concurrent;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Opdsy.Server.Data;
using Opdsy.Server.Data.Entities;
using Opdsy.Server.Library.Paths;
using Opdsy.Server.Library.Scanning;

namespace Opdsy.Server.Library.Organisation.Import;

public sealed partial class ImportService(
    LibraryCatalogue catalogue,
    ImportPlanner planner,
    ImportExecutor executor,
    ImportStore store,
    ILibraryScanScheduler scheduler,
    IServiceScopeFactory scopes,
    TimeProvider timeProvider,
    ILogger<ImportService> logger)
{
    public const string PreviewedEvent = "organisation.import.previewed";
    public const string ConfirmedEvent = "organisation.import.confirmed";
    public const string UndoneEvent = "organisation.import.undone";
    public const string UploadsNeedManagedLibrary = "Uploads need a managed library with a template and an incoming directory. The server never writes to filesystem or hybrid libraries.";

    private readonly ConcurrentDictionary<int, SemaphoreSlim> locks = new();

    public async Task<OrganisationResult<ImportBatchView>> PreviewAsync(int libraryId, OrganisationActor actor, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(actor);
        var target = Importable(libraryId);
        if (target is not { Definition: { } definition, Template: { } template, Incoming: { } incoming })
        {
            return Fail(target.Error!);
        }

        var gate = locks.GetOrAdd(libraryId, _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync(cancellationToken);
        try
        {
            var root = new LibraryRoot(libraryId, definition.RootPath, definition.Include, definition.Exclude);
            var plan = await planner.PlanAsync(new ImportPlanRequest(libraryId, incoming, root, template, timeProvider.GetUtcNow()), cancellationToken);
            store.SavePlan(plan);
            var view = executor.Replay(plan).ToView();
            LogPreviewed(plan.BatchId, libraryId, view.Planned, view.Skipped);
            await AuditAsync(PreviewedEvent, actor, $"Library {libraryId}, batch {plan.BatchId}: {view.Planned} planned, {view.Skipped} skipped.", cancellationToken);
            return new OrganisationResult<ImportBatchView>(view, null);
        }
        finally
        {
            gate.Release();
        }
    }

    public OrganisationResult<string> UploadDirectory(int libraryId)
    {
        var target = Importable(libraryId);
        return target.Incoming is { } incoming
            ? new OrganisationResult<string>(incoming, null)
            : new OrganisationResult<string>(null, target.Error!.StatusCode == 404 ? target.Error : OrganisationError.Conflict(UploadsNeedManagedLibrary));
    }

    public async Task<OrganisationResult<ImportBatchView>> ImportAsync(int libraryId, IReadOnlySet<string> sources, OrganisationActor actor, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(sources);
        ArgumentNullException.ThrowIfNull(actor);
        var target = Importable(libraryId);
        if (target is not { Definition: { } definition, Template: { } template, Incoming: { } incoming })
        {
            return Fail(target.Error!);
        }

        var gate = locks.GetOrAdd(libraryId, _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync(cancellationToken);
        try
        {
            var root = new LibraryRoot(libraryId, definition.RootPath, definition.Include, definition.Exclude);
            var request = new ImportPlanRequest(libraryId, incoming, root, template, timeProvider.GetUtcNow()) { Only = sources };
            var plan = await planner.PlanAsync(request, cancellationToken);
            store.SavePlan(plan);
            var view = executor.Run(plan, executor.Replay(plan), CancellationToken.None).ToView();
            scheduler.RequestScan(libraryId);
            LogExecuted(ConfirmedEvent, plan.BatchId, view.Moved, view.Restored, view.Failed);
            await AuditAsync(ConfirmedEvent, actor, $"Library {libraryId}, batch {plan.BatchId}: {view.Moved} uploaded files moved, {view.Skipped} skipped, {view.Failed} failed.", cancellationToken);
            return new OrganisationResult<ImportBatchView>(view, null);
        }
        finally
        {
            gate.Release();
        }
    }

    public IReadOnlyList<ImportBatchView> List(int libraryId) =>
        [.. store.BatchIds()
            .Select(store.LoadPlan)
            .OfType<ImportPlan>()
            .Where(p => p.LibraryId == libraryId)
            .Select(p => executor.Replay(p).ToView() with { Items = [] })
            .OrderByDescending(v => v.CreatedAt)];

    public OrganisationResult<ImportBatchView> Get(int libraryId, string batchId) =>
        Load(libraryId, batchId) is { } plan
            ? new OrganisationResult<ImportBatchView>(executor.Replay(plan).ToView(), null)
            : Fail(OrganisationError.NotFound("The import batch was not found."));

    public Task<OrganisationResult<ImportBatchView>> ConfirmAsync(int libraryId, string batchId, string? fingerprint, OrganisationActor actor, CancellationToken cancellationToken) =>
        ExecuteAsync(libraryId, batchId, actor, (plan, replay) =>
        {
            if (!string.Equals(fingerprint, plan.Fingerprint, StringComparison.Ordinal))
            {
                return OrganisationError.Conflict("The fingerprint does not match the preview. Preview the import again.");
            }

            return replay.State is ImportBatchState.Previewed or ImportBatchState.Interrupted
                ? null
                : OrganisationError.Conflict($"The import batch cannot be confirmed while it is {replay.State}.");
        }, executor.Run, ConfirmedEvent, cancellationToken);

    public Task<OrganisationResult<ImportBatchView>> UndoAsync(int libraryId, string batchId, OrganisationActor actor, CancellationToken cancellationToken) =>
        ExecuteAsync(libraryId, batchId, actor, (_, replay) =>
            replay.State is ImportBatchState.Completed or ImportBatchState.Interrupted or ImportBatchState.UndoInterrupted
                ? null
                : OrganisationError.Conflict($"The import batch cannot be undone while it is {replay.State}."),
            executor.Undo, UndoneEvent, cancellationToken);

    private async Task<OrganisationResult<ImportBatchView>> ExecuteAsync(
        int libraryId,
        string batchId,
        OrganisationActor actor,
        Func<ImportPlan, ImportReplay, OrganisationError?> check,
        Func<ImportPlan, ImportReplay, CancellationToken, ImportReplay> action,
        string auditType,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(actor);
        if (Importable(libraryId).Error is { } invalid)
        {
            return Fail(invalid);
        }

        var gate = locks.GetOrAdd(libraryId, _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync(cancellationToken);
        try
        {
            if (Load(libraryId, batchId) is not { } plan)
            {
                return Fail(OrganisationError.NotFound("The import batch was not found."));
            }

            var replay = executor.Replay(plan);
            if (check(plan, replay) is { } error)
            {
                return Fail(error);
            }

            var view = action(plan, replay, CancellationToken.None).ToView();
            scheduler.RequestScan(libraryId);
            LogExecuted(auditType, plan.BatchId, view.Moved, view.Restored, view.Failed);
            await AuditAsync(auditType, actor, $"Library {libraryId}, batch {plan.BatchId}: {view.Moved} moved, {view.Restored} restored, {view.Failed} failed.", cancellationToken);
            return new OrganisationResult<ImportBatchView>(view, null);
        }
        finally
        {
            gate.Release();
        }
    }

    private ImportPlan? Load(int libraryId, string batchId) =>
        ImportStore.IsValidBatchId(batchId) && store.LoadPlan(batchId) is { } plan && plan.LibraryId == libraryId ? plan : null;

    private ImportTarget Importable(int libraryId)
    {
        if (catalogue.DefinitionOf(libraryId) is not { } definition)
        {
            return new ImportTarget(null, null, null, OrganisationError.NotFound("The library was not found."));
        }

        var organisation = definition.Organisation;
        if (organisation.Mode != Data.Entities.OrganisationMode.Managed || organisation.Template is null || organisation.IncomingPath is null)
        {
            return new ImportTarget(null, null, null, OrganisationError.Invalid("Imports need a managed library with a template and an incoming directory."));
        }

        return new ImportTarget(definition, organisation.Template, organisation.IncomingPath, null);
    }

    private static OrganisationResult<ImportBatchView> Fail(OrganisationError error) => new(null, error);

    private async Task AuditAsync(string type, OrganisationActor actor, string detail, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<OpdsyDbContext>();
        db.AuditEvents.Add(new AuditEvent
        {
            OccurredAt = timeProvider.GetUtcNow(),
            Type = type,
            UserName = actor.UserName,
            RemoteAddress = actor.RemoteAddress,
            Detail = detail.Length > 500 ? detail[..500] : detail,
        });
        await db.SaveChangesAsync(cancellationToken);
    }

    private sealed record ImportTarget(Configuration.ResolvedLibrary? Definition, PathTemplate? Template, string? Incoming, OrganisationError? Error);

    [LoggerMessage(Level = LogLevel.Information, Message = "Import batch {BatchId} previewed for library {LibraryId}: {Planned} planned, {Skipped} skipped")]
    private partial void LogPreviewed(string batchId, int libraryId, int planned, int skipped);

    [LoggerMessage(Level = LogLevel.Information, Message = "{Action} for import batch {BatchId}: {Moved} moved, {Restored} restored, {Failed} failed")]
    private partial void LogExecuted(string action, string batchId, int moved, int restored, int failed);
}
