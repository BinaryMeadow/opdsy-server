using Microsoft.Extensions.DependencyInjection;
using Opdsy.Server.Data;
using Opdsy.Server.Library.Configuration;
using Opdsy.Server.Library.Covers;
using Opdsy.Server.Library.Publications;
using Opdsy.Server.Library.Scanning;
using Opdsy.Server.Testing;

namespace Opdsy.Server.Library.Tests;

public sealed class AdminSupportTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Metadata_edits_are_recorded_and_can_be_rolled_back()
    {
        await using var harness = await LibraryHarness.CreateAsync();
        harness.AddBook("a.epub", new EpubBuilder { Title = "Original" });
        await harness.ScanAsync();
        var id = (await harness.PublicationsAsync()).Single().Id;

        await WithMetadataAsync(harness, s => s.SetAsync(id, new MetadataOverride { Title = "First" }, "alice", Ct));
        await WithMetadataAsync(harness, s => s.SetAsync(id, new MetadataOverride { Title = "Second" }, "bob", Ct));
        await WithMetadataAsync(harness, s => s.ClearAsync(id, "carol", Ct));
        var history = (await WithMetadataAsync(harness, s => s.HistoryAsync(id, Ct)))!;

        Assert.Equal([MetadataEditKinds.Clear, MetadataEditKinds.Edit, MetadataEditKinds.Edit], history.Select(h => h.Kind));
        Assert.Equal(["carol", "bob", "alice"], history.Select(h => h.EditedBy));
        Assert.Null(history[0].Override);
        Assert.Equal("Original", (await harness.PublicationsAsync()).Single().Title);

        var first = history[2];
        var rolled = await WithMetadataAsync(harness, s => s.RollbackAsync(id, first.Id, "dave", Ct));
        Assert.Equal("First", rolled!.Effective.Title);
        Assert.Equal("First", (await harness.PublicationsAsync()).Single().Title);

        var cleared = await WithMetadataAsync(harness, s => s.RollbackAsync(id, history[0].Id, "erin", Ct));
        Assert.Null(cleared!.Override);
        Assert.Equal("Original", (await harness.PublicationsAsync()).Single().Title);

        var latest = await WithMetadataAsync(harness, s => s.HistoryAsync(id, Ct));
        Assert.Equal(MetadataEditKinds.Rollback, latest![0].Kind);
        Assert.Equal(history[0].Id, latest[0].RestoredFromId);
        Assert.Equal(5, latest.Count);
    }

    [Fact]
    public async Task History_and_rollback_report_missing_publications_and_edits()
    {
        await using var harness = await LibraryHarness.CreateAsync();
        harness.AddBook("a.epub", new EpubBuilder { Title = "Original" });
        await harness.ScanAsync();
        var id = (await harness.PublicationsAsync()).Single().Id;

        Assert.Null(await WithMetadataAsync(harness, s => s.HistoryAsync(id + 100, Ct)));
        Assert.Null(await WithMetadataAsync(harness, s => s.RollbackAsync(id, 9999, null, Ct)));
        Assert.Empty((await WithMetadataAsync(harness, s => s.HistoryAsync(id, Ct)))!);
    }

    [Fact]
    public async Task Custom_cover_replaces_the_extracted_cover_survives_rescan_and_can_be_reset()
    {
        await using var harness = await LibraryHarness.CreateAsync();
        harness.AddBook("a.epub", new EpubBuilder { Title = "Original", Cover = TestImages.Png(300, 450) });
        await harness.ScanAsync();
        var publication = (await harness.PublicationsAsync()).Single();
        var covers = harness.Services.GetRequiredService<CoverStore>();

        var invalid = await WithDbAsync(harness, db => covers.SetCustomAsync(db, publication.Id, [1, 2, 3], Ct));
        var missing = await WithDbAsync(harness, db => covers.SetCustomAsync(db, publication.Id + 100, TestImages.Png(10, 10), Ct));
        var updated = await WithDbAsync(harness, db => covers.SetCustomAsync(db, publication.Id, TestImages.Png(600, 300), Ct));

        Assert.Equal(CoverUpdateResult.Invalid, invalid);
        Assert.Equal(CoverUpdateResult.NotFound, missing);
        Assert.Equal(CoverUpdateResult.Updated, updated);
        Assert.True(covers.HasCustom(publication.Identifier));
        Assert.Equal((600, 300), await CoverSizeAsync(covers, publication.Id));

        File.SetLastWriteTimeUtc(harness.Book("a.epub"), DateTime.UtcNow.AddMinutes(1));
        await harness.ScanAsync();
        Assert.Equal((600, 300), await CoverSizeAsync(covers, publication.Id));

        var reset = await WithDbAsync(harness, db => covers.ResetAsync(db, publication.Id, Ct));
        Assert.Equal(CoverUpdateResult.Updated, reset);
        Assert.False(covers.HasCustom(publication.Identifier));
        Assert.Equal((300, 450), await CoverSizeAsync(covers, publication.Id));
        Assert.Equal(CoverUpdateResult.NotFound, await WithDbAsync(harness, db => covers.ResetAsync(db, publication.Id + 100, Ct)));
    }

    [Fact]
    public async Task Managed_libraries_persist_and_apply_without_a_restart()
    {
        await using var harness = await LibraryHarness.CreateAsync();
        Directory.CreateDirectory(Path.Combine(harness.Books, "comics"));
        Directory.CreateDirectory(Path.Combine(harness.Books, "novels"));
        var store = harness.Services.GetRequiredService<LibraryDefinitionStore>();
        var catalogue = harness.Services.GetRequiredService<LibraryCatalogue>();

        Assert.Equal(LibrarySource.Managed, Assert.Single(store.List()).Source);
        Assert.True(store.IsManaged(LibraryOptions.DefaultLibraryName));

        var nested = await store.AddAsync(new LibraryDefinition { Name = "Comics", Path = "comics" }, Ct);
        Assert.False(nested.Succeeded);
        Assert.True((await store.UpdateAsync(LibraryOptions.DefaultLibraryName, new LibraryDefinition { Name = LibraryOptions.DefaultLibraryName, Path = "novels" }, Ct)).Succeeded);
        var added = await store.AddAsync(new LibraryDefinition { Name = "Comics", Path = "comics" }, Ct);
        Assert.True(added.Succeeded, string.Join(", ", added.Errors));
        Assert.True(File.Exists(Path.Combine(harness.Config, LibraryDefinitionStore.FileName)));
        await catalogue.SynchroniseAsync(Ct);
        Assert.Equal(2, catalogue.ConfiguredLibraryIds.Count);

        var duplicate = await store.AddAsync(new LibraryDefinition { Name = "comics", Path = "comics" }, Ct);
        Assert.False(duplicate.Succeeded);
        Assert.NotEmpty(duplicate.Errors);

        var renamed = await store.UpdateAsync("Comics", new LibraryDefinition { Name = "Graphic novels", Path = "comics", Exclude = ["**/*.tmp"] }, Ct);
        Assert.True(renamed.Succeeded);
        Assert.True((await store.UpdateAsync("Nope", new LibraryDefinition { Name = "Nope" }, Ct)).NotFound);

        using (var reopened = new LibraryDefinitionStore(harness.Services.GetRequiredService<Microsoft.Extensions.Options.IOptions<LibraryOptions>>()))
        {
            var names = reopened.List().Select(l => l.Definition.Name).ToList();
            Assert.Equal([LibraryOptions.DefaultLibraryName, "Graphic novels"], names);
            Assert.Equal(["**/*.tmp"], reopened.List()[1].Definition.Exclude);
        }

        Assert.True((await store.RemoveAsync("Graphic novels", Ct)).Succeeded);
        Assert.True((await store.RemoveAsync("Graphic novels", Ct)).NotFound);
        await catalogue.SynchroniseAsync(Ct);
        Assert.Single(catalogue.ConfiguredLibraryIds);
    }

    [Fact]
    public async Task Configured_libraries_are_read_only()
    {
        await using var harness = await LibraryHarness.CreateAsync(settings =>
        {
            settings["Opdsy:Libraries:0:Name"] = "Configured";
        });
        var store = harness.Services.GetRequiredService<LibraryDefinitionStore>();

        Assert.False(store.IsManaged("Configured"));
        Assert.Equal(LibrarySource.Configuration, Assert.Single(store.List()).Source);
        Assert.True((await store.UpdateAsync("Configured", new LibraryDefinition { Name = "Changed" }, Ct)).NotFound);
        Assert.True((await store.RemoveAsync("Configured", Ct)).NotFound);
    }

    [Fact]
    public async Task Scan_coordinator_reports_queue_state_and_applies_library_changes()
    {
        await using var harness = await LibraryHarness.CreateAsync();
        var coordinator = harness.Services.GetRequiredService<ScanCoordinator>();

        Assert.Null(coordinator.RunningLibraryId);
        var ids = await coordinator.ApplyLibraryChangesAsync(Ct);

        Assert.Single(ids);
        Assert.Equal(ids, coordinator.QueuedLibraryIds);
    }

    private static async Task<(int Width, int Height)> CoverSizeAsync(CoverStore covers, int publicationId)
    {
        var image = await covers.OpenAsync(publicationId, CoverStore.FullRel, Ct);
        return TestImages.Measure(await File.ReadAllBytesAsync(image!.FilePath, Ct));
    }

    private static async Task<T> WithDbAsync<T>(LibraryHarness harness, Func<OpdsyDbContext, Task<T>> action)
    {
        await using var scope = harness.Services.CreateAsyncScope();
        return await action(scope.ServiceProvider.GetRequiredService<OpdsyDbContext>());
    }

    private static async Task<T> WithMetadataAsync<T>(LibraryHarness harness, Func<MetadataOverrideService, Task<T>> action)
    {
        await using var scope = harness.Services.CreateAsyncScope();
        return await action(scope.ServiceProvider.GetRequiredService<MetadataOverrideService>());
    }
}
