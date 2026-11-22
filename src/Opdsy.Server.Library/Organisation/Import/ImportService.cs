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
    public const string ImportedEvent = "organisation.import.confirmed";
    public const string StagingDirectoryName = ".opdsy-uploads";
    public const string DefaultTemplateText = "{author}/{title}";

    private static readonly PathTemplate DefaultTemplate = PathTemplate.TryParse(DefaultTemplateText, isFileTemplate: true, out var parsed, out _)
        ? parsed
        : throw new InvalidOperationException("The default upload template is not valid.");

    private readonly ConcurrentDictionary<int, SemaphoreSlim> locks = new();

    public OrganisationResult<string> StagingDirectory(int libraryId) =>
        catalogue.DefinitionOf(libraryId) is { } definition
            ? new OrganisationResult<string>(Path.Combine(definition.RootPath, StagingDirectoryName), null)
            : new OrganisationResult<string>(null, OrganisationError.NotFound("The library was not found."));

    public bool Accepts(int libraryId, string fileName) =>
        catalogue.DefinitionOf(libraryId) is { } definition
        && new LibraryRoot(libraryId, definition.RootPath, definition.Include, definition.Exclude).Matches(fileName);

    public Task<OrganisationResult<ImportBatchView>> ImportAsync(int libraryId, string sourceDirectory, IReadOnlySet<string> sources, OrganisationActor actor, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(sources);
        return RunAsync(libraryId, sourceDirectory, sources, actor, "uploaded", cancellationToken);
    }

    public Task<OrganisationResult<ImportBatchView>> ImportFolderAsync(int libraryId, string sourceDirectory, OrganisationActor actor, CancellationToken cancellationToken) =>
        RunAsync(libraryId, sourceDirectory, null, actor, "incoming", cancellationToken);

    private async Task<OrganisationResult<ImportBatchView>> RunAsync(int libraryId, string sourceDirectory, IReadOnlySet<string>? sources, OrganisationActor actor, string origin, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceDirectory);
        ArgumentNullException.ThrowIfNull(actor);
        if (catalogue.DefinitionOf(libraryId) is not { } definition)
        {
            return new OrganisationResult<ImportBatchView>(null, OrganisationError.NotFound("The library was not found."));
        }

        var template = definition.Organisation is { Mode: OrganisationMode.Managed, Template: { } managed } ? managed : DefaultTemplate;
        var gate = locks.GetOrAdd(libraryId, _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync(cancellationToken);
        try
        {
            var root = new LibraryRoot(libraryId, definition.RootPath, definition.Include, definition.Exclude);
            var request = new ImportPlanRequest(libraryId, sourceDirectory, root, template, timeProvider.GetUtcNow()) { Only = sources };
            var plan = await planner.PlanAsync(request, cancellationToken);
            store.SavePlan(plan);
            var replay = executor.Run(plan, executor.Replay(plan), CancellationToken.None);
            var view = replay.ToView();
            if (replay.State == ImportBatchState.Completed)
            {
                store.Delete(plan.BatchId);
            }

            scheduler.RequestScan(libraryId);
            LogImported(plan.BatchId, libraryId, view.Moved, view.Skipped, view.Failed);
            await AuditAsync(actor, $"Library {libraryId}, batch {plan.BatchId}: {view.Moved} {origin} files moved, {view.Skipped} skipped, {view.Failed} failed.", cancellationToken);
            return new OrganisationResult<ImportBatchView>(view, null);
        }
        finally
        {
            gate.Release();
        }
    }

    private async Task AuditAsync(OrganisationActor actor, string detail, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<OpdsyDbContext>();
        db.AuditEvents.Add(new AuditEvent
        {
            OccurredAt = timeProvider.GetUtcNow(),
            Type = ImportedEvent,
            UserName = actor.UserName,
            RemoteAddress = actor.RemoteAddress,
            Detail = detail.Length > 500 ? detail[..500] : detail,
        });
        await db.SaveChangesAsync(cancellationToken);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Upload batch {BatchId} for library {LibraryId}: {Moved} moved, {Skipped} skipped, {Failed} failed")]
    private partial void LogImported(string batchId, int libraryId, int moved, int skipped, int failed);
}
