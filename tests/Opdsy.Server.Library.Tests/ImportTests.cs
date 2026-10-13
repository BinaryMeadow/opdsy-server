using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Opdsy.Server.Library.Organisation.Import;
using Opdsy.Server.Testing;

namespace Opdsy.Server.Library.Tests;

public sealed class ImportTests
{
    private static readonly OrganisationActor Admin = new("admin", "127.0.0.1");

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Preview_moves_nothing_and_confirm_moves_every_planned_file()
    {
        await using var harness = await ImportHarness.CreateAsync();
        var import = await ImportHarness.ForAsync(harness);
        import.Add("dune.epub", OrganisationFolderTests.Book("Dune", "Frank Herbert", series: "Dune Chronicles"));
        import.Add("nested/emma.epub", OrganisationFolderTests.Book("Emma", "Jane Austen"));
        import.Add("notes.xyz", null);
        var before = OrganisationFolderTests.Snapshot(import.Incoming);

        var preview = await import.PreviewAsync();

        Assert.Equal(ImportBatchState.Previewed, preview.State);
        Assert.Equal(before, OrganisationFolderTests.Snapshot(import.Incoming));
        Assert.Empty(Directory.EnumerateFileSystemEntries(import.Harness.Books));
        Assert.Equal(["Frank Herbert/Dune Chronicles/Dune.epub", "Jane Austen/Emma.epub"], preview.Items.Where(i => i.Target is not null).Select(i => i.Target).Order(StringComparer.Ordinal));
        Assert.Equal(ImportItemState.Skipped, preview.Items.Single(i => i.Source == "notes.xyz").State);

        var confirmed = await import.ConfirmAsync(preview);

        Assert.Equal(ImportBatchState.Completed, confirmed.State);
        Assert.Equal(2, confirmed.Moved);
        Assert.True(File.Exists(import.Harness.Book("Frank Herbert/Dune Chronicles/Dune.epub")));
        Assert.True(File.Exists(import.Harness.Book("Jane Austen/Emma.epub")));
        Assert.True(File.Exists(Path.Combine(import.Incoming, "notes.xyz")));
        Assert.False(File.Exists(Path.Combine(import.Incoming, "dune.epub")));

        var types = await import.Harness.QueryAsync(db => db.AuditEvents.Select(e => e.Type).ToListAsync(Ct));
        Assert.Equal([ImportService.PreviewedEvent, ImportService.ConfirmedEvent], types);
        Assert.Single(import.Service.List(import.LibraryId));
        Assert.Empty(import.Service.List(import.LibraryId)[0].Items);
    }

    [Fact]
    public async Task Confirm_needs_the_preview_fingerprint_and_can_only_run_once()
    {
        await using var harness = await ImportHarness.CreateAsync();
        var import = await ImportHarness.ForAsync(harness);
        import.Add("dune.epub", OrganisationFolderTests.Book("Dune", "Frank Herbert"));
        var preview = await import.PreviewAsync();

        var wrong = await import.Service.ConfirmAsync(import.LibraryId, preview.BatchId, "nope", Admin, Ct);
        var missing = await import.Service.ConfirmAsync(import.LibraryId, preview.BatchId, null, Admin, Ct);

        Assert.Equal(409, wrong.Error!.StatusCode);
        Assert.Equal(409, missing.Error!.StatusCode);
        Assert.True(File.Exists(Path.Combine(import.Incoming, "dune.epub")));

        await import.ConfirmAsync(preview);
        var again = await import.Service.ConfirmAsync(import.LibraryId, preview.BatchId, preview.Fingerprint, Admin, Ct);
        Assert.Equal(409, again.Error!.StatusCode);
    }

    [Fact]
    public async Task Collisions_get_deterministic_names_and_never_overwrite()
    {
        await using var harness = await ImportHarness.CreateAsync();
        var import = await ImportHarness.ForAsync(harness);
        var existing = import.Harness.AddBook("Frank Herbert/Dune.epub", OrganisationFolderTests.Book("Dune", "Frank Herbert"));
        var existingBytes = await File.ReadAllBytesAsync(existing, Ct);
        import.Add("a/dune.epub", OrganisationFolderTests.Book("Dune", "Frank Herbert"));
        import.Add("b/dune.epub", OrganisationFolderTests.Book("Dune", "Frank Herbert"));
        import.Add("c/DUNE.epub", OrganisationFolderTests.Book("dune", "Frank Herbert"));

        var first = await import.PreviewAsync();
        var second = await import.PreviewAsync();

        var targets = first.Items.OrderBy(i => i.Source, StringComparer.Ordinal).Select(i => i.Target).ToList();
        Assert.Equal(["Frank Herbert/Dune (2).epub", "Frank Herbert/Dune (3).epub", "Frank Herbert/dune (4).epub"], targets);
        Assert.Equal(targets, second.Items.OrderBy(i => i.Source, StringComparer.Ordinal).Select(i => i.Target));

        await import.ConfirmAsync(first);

        Assert.Equal(existingBytes, await File.ReadAllBytesAsync(existing, Ct));
        Assert.Equal(4, Directory.GetFiles(import.Harness.Book("Frank Herbert")).Length);
    }

    [Fact]
    public async Task A_target_that_appears_after_the_preview_is_skipped_not_overwritten()
    {
        await using var harness = await ImportHarness.CreateAsync();
        var import = await ImportHarness.ForAsync(harness);
        import.Add("dune.epub", OrganisationFolderTests.Book("Dune", "Frank Herbert"));
        import.Add("emma.epub", OrganisationFolderTests.Book("Emma", "Jane Austen"));
        var preview = await import.PreviewAsync();
        var squatter = import.Harness.AddBook("Frank Herbert/Dune.epub", OrganisationFolderTests.Book("Other", "Someone"));
        var squatterBytes = await File.ReadAllBytesAsync(squatter, Ct);
        await File.AppendAllTextAsync(Path.Combine(import.Incoming, "emma.epub"), "changed", Ct);

        var result = await import.ConfirmAsync(preview);

        Assert.Equal(0, result.Moved);
        Assert.Equal(2, result.Skipped);
        Assert.Contains("overwritten", result.Items.Single(i => i.Source == "dune.epub").Detail, StringComparison.Ordinal);
        Assert.Contains("changed", result.Items.Single(i => i.Source == "emma.epub").Detail, StringComparison.Ordinal);
        Assert.Equal(squatterBytes, await File.ReadAllBytesAsync(squatter, Ct));
        Assert.True(File.Exists(Path.Combine(import.Incoming, "dune.epub")));
    }

    [Fact]
    public async Task Undo_restores_every_file_byte_for_byte_and_prunes_empty_folders()
    {
        await using var harness = await ImportHarness.CreateAsync();
        var import = await ImportHarness.ForAsync(harness);
        import.Add("dune.epub", OrganisationFolderTests.Book("Dune", "Frank Herbert", series: "Dune Chronicles"));
        import.Add("deep/er/emma.epub", OrganisationFolderTests.Book("Emma", "Jane Austen"));
        new AudioBuilder { Title = "Part One", Album = "Spoken", Artist = "Narrator Person", TrackNumber = 1 }.WriteTo(Path.Combine(import.Incoming, "Spoken", "1.mp3"));
        new AudioBuilder { Title = "Part Two", Album = "Spoken", Artist = "Narrator Person", TrackNumber = 2 }.WriteTo(Path.Combine(import.Incoming, "Spoken", "2.mp3"));
        var before = Contents(import.Incoming);
        var preview = await import.PreviewAsync();
        Assert.Equal(["Narrator Person/Spoken/1.mp3", "Narrator Person/Spoken/2.mp3"], preview.Items.Where(i => i.Source.StartsWith("Spoken", StringComparison.Ordinal)).Select(i => i.Target));
        await import.ConfirmAsync(preview);
        Assert.Empty(Directory.EnumerateFiles(import.Incoming, "*", SearchOption.AllDirectories));

        var undone = await import.Service.UndoAsync(import.LibraryId, preview.BatchId, Admin, Ct);

        Assert.Equal(ImportBatchState.Undone, undone.Value!.State);
        Assert.Equal(4, undone.Value.Restored);
        Assert.Equal(before, Contents(import.Incoming));
        Assert.Empty(Directory.EnumerateFileSystemEntries(import.Harness.Books));
        var again = await import.Service.UndoAsync(import.LibraryId, preview.BatchId, Admin, Ct);
        Assert.Equal(409, again.Error!.StatusCode);
        Assert.Contains(ImportService.UndoneEvent, await import.Harness.QueryAsync(db => db.AuditEvents.Select(e => e.Type).ToListAsync(Ct)));
    }

    [Fact]
    public async Task Undo_keeps_files_that_changed_or_whose_origin_is_taken()
    {
        await using var harness = await ImportHarness.CreateAsync();
        var import = await ImportHarness.ForAsync(harness);
        import.Add("dune.epub", OrganisationFolderTests.Book("Dune", "Frank Herbert"));
        import.Add("emma.epub", OrganisationFolderTests.Book("Emma", "Jane Austen"));
        import.Add("ivan.epub", OrganisationFolderTests.Book("Ivan", "Leo Tolstoy"));
        var preview = await import.ConfirmAsync(await import.PreviewAsync());
        await File.AppendAllTextAsync(import.Harness.Book("Frank Herbert/Dune.epub"), "edited", Ct);
        import.Add("emma.epub", OrganisationFolderTests.Book("Replacement", "Someone"));
        File.Delete(import.Harness.Book("Leo Tolstoy/Ivan.epub"));

        var undone = (await import.Service.UndoAsync(import.LibraryId, preview.BatchId, Admin, Ct)).Value!;

        Assert.Equal(0, undone.Restored);
        Assert.All(undone.Items, i => Assert.Equal(ImportItemState.RestoreFailed, i.State));
        Assert.True(File.Exists(import.Harness.Book("Frank Herbert/Dune.epub")));
        Assert.True(File.Exists(import.Harness.Book("Jane Austen/Emma.epub")));
        Assert.Equal(ImportBatchState.Undone, undone.State);
    }

    [Theory]
    [InlineData(CrashKind.AfterMove, true)]
    [InlineData(CrashKind.BeforeMove, false)]
    [InlineData(CrashKind.PartialCopy, false)]
    public async Task An_interrupted_import_is_recovered_from_the_journal_and_can_resume(CrashKind kind, bool firstMoved)
    {
        var mover = new CrashingMover(kind, crashOn: 0);
        await using var harness = await ImportHarness.CreateAsync(mover);
        var import = await ImportHarness.ForAsync(harness);
        import.Add("a.epub", OrganisationFolderTests.Book("Alpha", "Author One"));
        import.Add("b.epub", OrganisationFolderTests.Book("Beta", "Author Two"));
        var preview = await import.PreviewAsync();
        mover.Journal = Path.Combine(import.Store.BatchDirectory(preview.BatchId), ImportStore.JournalFileName);

        await Assert.ThrowsAsync<SimulatedCrashException>(() => import.Service.ConfirmAsync(import.LibraryId, preview.BatchId, preview.Fingerprint, Admin, Ct));
        Assert.Equal(ImportBatchState.Running, import.Service.Get(import.LibraryId, preview.BatchId).Value!.State);

        Assert.Equal(1, import.Harness.Services.GetRequiredService<ImportRecoveryService>().RecoverAll());
        Assert.Equal(0, import.Harness.Services.GetRequiredService<ImportRecoveryService>().RecoverAll());

        var recovered = import.Service.Get(import.LibraryId, preview.BatchId).Value!;
        Assert.Equal(ImportBatchState.Interrupted, recovered.State);
        Assert.Equal(firstMoved ? ImportItemState.Moved : ImportItemState.Pending, recovered.Items[0].State);
        Assert.Equal(firstMoved, File.Exists(import.Harness.Book("Author One/Alpha.epub")));
        Assert.NotEqual(firstMoved, File.Exists(Path.Combine(import.Incoming, "a.epub")));

        var resumed = await import.ConfirmAsync(preview);
        Assert.Equal(ImportBatchState.Completed, resumed.State);
        Assert.Equal(2, resumed.Moved);
        Assert.True(File.Exists(import.Harness.Book("Author One/Alpha.epub")));
        Assert.True(File.Exists(import.Harness.Book("Author Two/Beta.epub")));
        Assert.Equal(firstMoved ? 2 : 3, mover.Calls);
    }

    [Fact]
    public async Task A_copy_that_finished_before_the_crash_keeps_the_target_and_removes_the_source()
    {
        var mover = new CrashingMover(CrashKind.FullCopy, crashOn: 0);
        await using var harness = await ImportHarness.CreateAsync(mover);
        var import = await ImportHarness.ForAsync(harness);
        import.Add("a.epub", OrganisationFolderTests.Book("Alpha", "Author One"));
        var preview = await import.PreviewAsync();

        await Assert.ThrowsAsync<SimulatedCrashException>(() => import.Service.ConfirmAsync(import.LibraryId, preview.BatchId, preview.Fingerprint, Admin, Ct));
        import.Harness.Services.GetRequiredService<ImportRecoveryService>().RecoverAll();

        var recovered = import.Service.Get(import.LibraryId, preview.BatchId).Value!;
        Assert.Equal(ImportItemState.Moved, recovered.Items[0].State);
        Assert.False(File.Exists(Path.Combine(import.Incoming, "a.epub")));
        Assert.True(File.Exists(import.Harness.Book("Author One/Alpha.epub")));
    }

    [Fact]
    public async Task A_file_lost_during_a_crash_is_marked_failed()
    {
        var mover = new CrashingMover(CrashKind.Lose, crashOn: 0);
        await using var harness = await ImportHarness.CreateAsync(mover);
        var import = await ImportHarness.ForAsync(harness);
        import.Add("a.epub", OrganisationFolderTests.Book("Alpha", "Author One"));
        var preview = await import.PreviewAsync();

        await Assert.ThrowsAsync<SimulatedCrashException>(() => import.Service.ConfirmAsync(import.LibraryId, preview.BatchId, preview.Fingerprint, Admin, Ct));
        import.Harness.Services.GetRequiredService<ImportRecoveryService>().RecoverAll();

        var recovered = import.Service.Get(import.LibraryId, preview.BatchId).Value!;
        Assert.Equal(ImportItemState.Failed, recovered.Items[0].State);
        Assert.Equal(1, recovered.Failed);
    }

    [Fact]
    public async Task An_interrupted_undo_is_recovered_and_can_be_finished()
    {
        var mover = new CrashingMover(CrashKind.AfterMove, crashOn: 3);
        await using var harness = await ImportHarness.CreateAsync(mover);
        var import = await ImportHarness.ForAsync(harness);
        import.Add("a.epub", OrganisationFolderTests.Book("Alpha", "Author One"));
        import.Add("b.epub", OrganisationFolderTests.Book("Beta", "Author Two"));
        var preview = await import.ConfirmAsync(await import.PreviewAsync());
        mover.Journal = Path.Combine(import.Store.BatchDirectory(preview.BatchId), ImportStore.JournalFileName);

        await Assert.ThrowsAsync<SimulatedCrashException>(() => import.Service.UndoAsync(import.LibraryId, preview.BatchId, Admin, Ct));
        Assert.Equal(ImportBatchState.Undoing, import.Service.Get(import.LibraryId, preview.BatchId).Value!.State);
        import.Harness.Services.GetRequiredService<ImportRecoveryService>().RecoverAll();
        var recovered = import.Service.Get(import.LibraryId, preview.BatchId).Value!;
        Assert.Equal(ImportBatchState.UndoInterrupted, recovered.State);
        Assert.Equal(ImportItemState.Restored, recovered.Items[1].State);

        var finished = (await import.Service.UndoAsync(import.LibraryId, preview.BatchId, Admin, Ct)).Value!;

        Assert.Equal(ImportBatchState.Undone, finished.State);
        Assert.Equal(2, finished.Restored);
        Assert.True(File.Exists(Path.Combine(import.Incoming, "a.epub")));
        Assert.True(File.Exists(Path.Combine(import.Incoming, "b.epub")));
    }

    [Fact]
    public async Task Imports_are_only_available_for_managed_libraries_with_an_incoming_directory()
    {
        await using var harness = await LibraryHarness.CreateAsync();
        var id = await harness.SynchroniseAsync();
        var service = harness.Services.GetRequiredService<ImportService>();

        Assert.Equal(400, (await service.PreviewAsync(id, Admin, Ct)).Error!.StatusCode);
        Assert.Equal(404, (await service.PreviewAsync(id + 9, Admin, Ct)).Error!.StatusCode);
        Assert.Equal(400, (await service.ConfirmAsync(id, new string('a', 32), "x", Admin, Ct)).Error!.StatusCode);
        Assert.Equal(404, service.Get(id, "../../etc").Error!.StatusCode);
        Assert.Empty(service.List(id));
    }

    [Fact]
    public async Task Unknown_or_hostile_batch_ids_are_not_found()
    {
        await using var harness = await ImportHarness.CreateAsync();
        var import = await ImportHarness.ForAsync(harness);

        Assert.Equal(404, import.Service.Get(import.LibraryId, "../../../etc/passwd").Error!.StatusCode);
        Assert.Equal(404, import.Service.Get(import.LibraryId, new string('b', 32)).Error!.StatusCode);
        Assert.Equal(404, (await import.Service.ConfirmAsync(import.LibraryId, "ABC", "x", Admin, Ct)).Error!.StatusCode);
        Assert.Equal(404, (await import.Service.UndoAsync(import.LibraryId, new string('c', 32), Admin, Ct)).Error!.StatusCode);
        Assert.False(ImportStore.IsValidBatchId(null));
        Assert.False(ImportStore.IsValidBatchId(new string('A', 32)));
        Assert.True(ImportStore.IsValidBatchId(new string('0', 32)));
    }

    [Fact]
    public async Task Hidden_files_and_links_in_incoming_are_ignored()
    {
        await using var harness = await ImportHarness.CreateAsync();
        var import = await ImportHarness.ForAsync(harness);
        import.Add(".hidden.epub", OrganisationFolderTests.Book("Hidden", "Someone"));
        import.Add(".secret/inner.epub", OrganisationFolderTests.Book("Inner", "Someone"));
        var outside = import.Harness.AddBook("../outside.epub", OrganisationFolderTests.Book("Outside", "Someone"));
        if (!OperatingSystem.IsWindows())
        {
            File.CreateSymbolicLink(Path.Combine(import.Incoming, "link.epub"), outside);
            Directory.CreateSymbolicLink(Path.Combine(import.Incoming, "linked"), Path.GetDirectoryName(outside)!);
        }

        var preview = await import.PreviewAsync();

        Assert.Empty(preview.Items);
    }

    [Fact]
    public async Task The_journal_survives_a_torn_final_line()
    {
        await using var harness = await ImportHarness.CreateAsync();
        var import = await ImportHarness.ForAsync(harness);
        import.Add("a.epub", OrganisationFolderTests.Book("Alpha", "Author One"));
        var preview = await import.ConfirmAsync(await import.PreviewAsync());
        await File.AppendAllTextAsync(Path.Combine(import.Store.BatchDirectory(preview.BatchId), ImportStore.JournalFileName), "{\"Op\":\"mov", Ct);

        var view = import.Service.Get(import.LibraryId, preview.BatchId).Value!;

        Assert.Equal(ImportBatchState.Completed, view.State);
        Assert.Equal(1, view.Moved);
    }

    private static SortedDictionary<string, string> Contents(string root)
    {
        var result = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (var file in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories))
        {
            result[Path.GetRelativePath(root, file)] = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(file)));
        }

        return result;
    }

    public enum CrashKind
    {
        AfterMove,
        BeforeMove,
        PartialCopy,
        FullCopy,
        Lose,
    }

    private sealed class SimulatedCrashException : Exception
    {
        public SimulatedCrashException()
            : base("Simulated crash.")
        {
        }
    }

    private sealed class CrashingMover(CrashKind kind, int crashOn) : IFileMover
    {
        public string? Journal { get; set; }

        public int Calls { get; private set; }

        public void Move(string source, string target)
        {
            var call = Calls++;
            if (Journal is not null)
            {
                var last = File.ReadLines(Journal).Last();
                Assert.Matches("\"Op\":\"(move|restore)\"", last);
            }

            if (call != crashOn)
            {
                File.Move(source, target);
                return;
            }

            switch (kind)
            {
                case CrashKind.AfterMove:
                    File.Move(source, target);
                    break;
                case CrashKind.PartialCopy:
                    File.WriteAllBytes(target, File.ReadAllBytes(source)[..10]);
                    break;
                case CrashKind.FullCopy:
                    File.Copy(source, target);
                    break;
                case CrashKind.Lose:
                    File.Delete(source);
                    break;
                case CrashKind.BeforeMove:
                default:
                    break;
            }

            throw new SimulatedCrashException();
        }
    }

    private sealed class ImportHarness
    {
        private ImportHarness(LibraryHarness harness, int libraryId)
        {
            Harness = harness;
            LibraryId = libraryId;
        }

        public LibraryHarness Harness { get; }

        public int LibraryId { get; }

        public string Incoming => Path.Combine(Harness.Scratch, "incoming");

        public ImportService Service => Harness.Services.GetRequiredService<ImportService>();

        public ImportStore Store => Harness.Services.GetRequiredService<ImportStore>();

        public static Task<LibraryHarness> CreateAsync(IFileMover? mover = null) =>
            LibraryHarness.CreateAsync(
                s =>
                {
                    s["Opdsy:Libraries:0:Name"] = "Managed";
                    s["Opdsy:Libraries:0:Mode"] = "Managed";
                    s["Opdsy:Libraries:0:Template"] = "{author}/{series}/{title}";
                    s["Opdsy:Libraries:0:Incoming"] = "../incoming";
                },
                services: mover is null ? null : c => c.AddSingleton(mover));

        public static async Task<ImportHarness> ForAsync(LibraryHarness harness)
        {
            Directory.CreateDirectory(Path.Combine(harness.Scratch, "incoming"));
            return new ImportHarness(harness, await harness.SynchroniseAsync());
        }

        public void Add(string relativePath, EpubBuilder? builder)
        {
            var path = Path.Combine(Incoming, relativePath);
            if (builder is null)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                File.WriteAllText(path, "not a book");
                return;
            }

            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.Delete(path);
            builder.WriteTo(path);
        }

        public async Task<ImportBatchView> PreviewAsync()
        {
            var result = await Service.PreviewAsync(LibraryId, Admin, Ct);
            Assert.Null(result.Error);
            return result.Value!;
        }

        public async Task<ImportBatchView> ConfirmAsync(ImportBatchView preview)
        {
            var result = await Service.ConfirmAsync(LibraryId, preview.BatchId, preview.Fingerprint, Admin, Ct);
            Assert.Null(result.Error);
            return result.Value!;
        }
    }
}
