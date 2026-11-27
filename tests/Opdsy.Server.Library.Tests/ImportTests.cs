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
    public async Task An_import_files_every_supported_upload_by_the_template_and_skips_the_rest()
    {
        await using var harness = await ImportHarness.CreateAsync();
        var import = await ImportHarness.ForAsync(harness);
        import.Add("dune.epub", OrganisationFolderTests.Book("Dune", "Frank Herbert", series: "Dune Chronicles"));
        import.Add("emma.epub", OrganisationFolderTests.Book("Emma", "Jane Austen"));
        import.Add("notes.xyz", null);

        var result = await import.ImportAsync();

        Assert.Equal(ImportBatchState.Completed, result.State);
        Assert.Equal(2, result.Moved);
        Assert.Equal(ImportItemState.Skipped, result.Items.Single(i => i.Source == "notes.xyz").State);
        Assert.True(File.Exists(import.Harness.Book("Frank Herbert/Dune Chronicles/Dune.epub")));
        Assert.True(File.Exists(import.Harness.Book("Jane Austen/Emma.epub")));
        Assert.True(File.Exists(Path.Combine(import.Source, "notes.xyz")));
        Assert.Empty(import.Store.BatchIds());
        var types = await import.Harness.QueryAsync(db => db.AuditEvents.Select(e => e.Type).ToListAsync(Ct));
        Assert.Equal([ImportService.ImportedEvent], types);
    }

    [Fact]
    public async Task Libraries_without_a_template_file_uploads_by_author_and_title()
    {
        await using var harness = await LibraryHarness.CreateAsync();
        var import = await ImportHarness.ForAsync(harness);
        import.Add("dune.epub", OrganisationFolderTests.Book("Dune", "Frank Herbert", series: "Dune Chronicles"));

        var result = await import.ImportAsync();

        Assert.Equal("Frank Herbert/Dune.epub", Assert.Single(result.Items).Target);
        Assert.True(File.Exists(import.Harness.Book("Frank Herbert/Dune.epub")));
        Assert.Equal(Path.Combine(import.Harness.Books, ImportService.StagingDirectoryName), import.Service.StagingDirectory(import.LibraryId).Value);
        Assert.True(import.Service.Accepts(import.LibraryId, "dune.epub"));
    }

    [Fact]
    public async Task Collisions_get_deterministic_names_and_never_overwrite()
    {
        await using var harness = await ImportHarness.CreateAsync();
        var import = await ImportHarness.ForAsync(harness);
        var existing = import.Harness.AddBook("Frank Herbert/Dune.epub", OrganisationFolderTests.Book("Dune", "Frank Herbert", tag: "existing"));
        var existingBytes = await File.ReadAllBytesAsync(existing, Ct);
        import.Add("a/dune.epub", OrganisationFolderTests.Book("Dune", "Frank Herbert", tag: "a"));
        import.Add("b/dune.epub", OrganisationFolderTests.Book("Dune", "Frank Herbert", tag: "b"));
        import.Add("c/DUNE.epub", OrganisationFolderTests.Book("dune", "Frank Herbert", tag: "c"));

        var result = await import.ImportAsync();

        var targets = result.Items.OrderBy(i => i.Source, StringComparer.Ordinal).Select(i => i.Target).ToList();
        Assert.Equal(["Frank Herbert/Dune (2).epub", "Frank Herbert/Dune (3).epub", "Frank Herbert/dune (4).epub"], targets);
        Assert.Equal(existingBytes, await File.ReadAllBytesAsync(existing, Ct));
        Assert.Equal(4, Directory.GetFiles(import.Harness.Book("Frank Herbert")).Length);
    }

    [Fact]
    public async Task Identical_copies_are_skipped_instead_of_filed_with_a_suffix()
    {
        await using var harness = await ImportHarness.CreateAsync();
        var import = await ImportHarness.ForAsync(harness);
        var existing = import.Harness.AddBook("Frank Herbert/Dune.epub", OrganisationFolderTests.Book("Dune", "Frank Herbert"));
        import.Add("a/dune.epub", null);
        File.Copy(existing, Path.Combine(import.Source, "a/dune.epub"), overwrite: true);
        import.Add("b/emma.epub", OrganisationFolderTests.Book("Emma", "Jane Austen"));
        import.Add("c/emma.epub", null);
        File.Copy(Path.Combine(import.Source, "b/emma.epub"), Path.Combine(import.Source, "c/emma.epub"), overwrite: true);

        var result = await import.ImportAsync();

        var items = result.Items.ToDictionary(i => i.Source);
        Assert.Equal(ImportItemState.Skipped, items["a/dune.epub"].State);
        Assert.Contains("Frank Herbert/Dune.epub", items["a/dune.epub"].Detail, StringComparison.Ordinal);
        Assert.Equal("Jane Austen/Emma.epub", items["b/emma.epub"].Target);
        Assert.Equal(ImportItemState.Skipped, items["c/emma.epub"].State);
        Assert.Single(Directory.GetFiles(import.Harness.Book("Frank Herbert")));
        Assert.Single(Directory.GetFiles(import.Harness.Book("Jane Austen")));
        Assert.True(File.Exists(Path.Combine(import.Source, "a/dune.epub")));
    }

    [Fact]
    public async Task Audiobook_tracks_uploaded_together_stay_in_one_folder()
    {
        await using var harness = await ImportHarness.CreateAsync();
        var import = await ImportHarness.ForAsync(harness);
        new AudioBuilder { Title = "Part One", Album = "Spoken", Artist = "Narrator Person", TrackNumber = 1 }.WriteTo(Path.Combine(import.Source, "Spoken", "1.mp3"));
        new AudioBuilder { Title = "Part Two", Album = "Spoken", Artist = "Narrator Person", TrackNumber = 2 }.WriteTo(Path.Combine(import.Source, "Spoken", "2.mp3"));

        var result = await import.ImportAsync();

        Assert.Equal(["Narrator Person/Spoken/1.mp3", "Narrator Person/Spoken/2.mp3"], result.Items.Select(i => i.Target));
        Assert.Equal(2, result.Moved);
    }

    [Fact]
    public async Task Numbered_m4b_parts_uploaded_together_stay_in_one_folder()
    {
        await using var harness = await ImportHarness.CreateAsync();
        var import = await ImportHarness.ForAsync(harness);
        new M4bBuilder { Album = "Spoken", Artist = "Narrator Person", TrackNumber = 1 }.WriteTo(Path.Combine(import.Source, "Spoken", "a.m4b"));
        new M4bBuilder { Album = "Spoken", Artist = "Narrator Person", TrackNumber = 2, DataLength = 4000 }.WriteTo(Path.Combine(import.Source, "Spoken", "b.m4b"));

        var result = await import.ImportAsync();

        Assert.Equal(["Narrator Person/Spoken/a.m4b", "Narrator Person/Spoken/b.m4b"], result.Items.Select(i => i.Target));
    }

    [Theory]
    [InlineData(CrashKind.AfterMove, true)]
    [InlineData(CrashKind.BeforeMove, false)]
    [InlineData(CrashKind.PartialCopy, false)]
    public async Task An_interrupted_import_is_recovered_from_the_journal(CrashKind kind, bool firstMoved)
    {
        var mover = new CrashingMover(kind, crashOn: 0);
        await using var harness = await ImportHarness.CreateAsync(mover);
        var import = await ImportHarness.ForAsync(harness);
        import.Add("a.epub", OrganisationFolderTests.Book("Alpha", "Author One"));
        import.Add("b.epub", OrganisationFolderTests.Book("Beta", "Author Two"));

        await Assert.ThrowsAsync<SimulatedCrashException>(import.ImportAsync);
        Assert.Equal(ImportBatchState.Running, import.Replay().State);

        Assert.Equal(1, import.Harness.Services.GetRequiredService<ImportRecoveryService>().RecoverAll());
        Assert.Equal(0, import.Harness.Services.GetRequiredService<ImportRecoveryService>().RecoverAll());

        var recovered = import.Replay().ToView();
        Assert.Equal(ImportBatchState.Interrupted, recovered.State);
        Assert.Equal(firstMoved ? ImportItemState.Moved : ImportItemState.Pending, recovered.Items[0].State);
        Assert.Equal(firstMoved, File.Exists(import.Harness.Book("Author One/Alpha.epub")));
        Assert.NotEqual(firstMoved, File.Exists(Path.Combine(import.Source, "a.epub")));
    }

    [Fact]
    public async Task A_copy_that_finished_before_the_crash_keeps_the_target_and_removes_the_source()
    {
        var mover = new CrashingMover(CrashKind.FullCopy, crashOn: 0);
        await using var harness = await ImportHarness.CreateAsync(mover);
        var import = await ImportHarness.ForAsync(harness);
        import.Add("a.epub", OrganisationFolderTests.Book("Alpha", "Author One"));

        await Assert.ThrowsAsync<SimulatedCrashException>(import.ImportAsync);
        import.Harness.Services.GetRequiredService<ImportRecoveryService>().RecoverAll();

        Assert.Equal(ImportItemState.Moved, import.Replay().ToView().Items[0].State);
        Assert.False(File.Exists(Path.Combine(import.Source, "a.epub")));
        Assert.True(File.Exists(import.Harness.Book("Author One/Alpha.epub")));
    }

    [Fact]
    public async Task A_file_lost_during_a_crash_is_marked_failed()
    {
        var mover = new CrashingMover(CrashKind.Lose, crashOn: 0);
        await using var harness = await ImportHarness.CreateAsync(mover);
        var import = await ImportHarness.ForAsync(harness);
        import.Add("a.epub", OrganisationFolderTests.Book("Alpha", "Author One"));

        await Assert.ThrowsAsync<SimulatedCrashException>(import.ImportAsync);
        import.Harness.Services.GetRequiredService<ImportRecoveryService>().RecoverAll();

        var recovered = import.Replay().ToView();
        Assert.Equal(ImportItemState.Failed, recovered.Items[0].State);
        Assert.Equal(1, recovered.Failed);
    }

    [Fact]
    public async Task Unknown_libraries_and_hostile_batch_ids_are_refused()
    {
        await using var harness = await LibraryHarness.CreateAsync();
        var id = await harness.SynchroniseAsync();
        var service = harness.Services.GetRequiredService<ImportService>();

        Assert.Equal(404, (await service.ImportAsync(id + 9, harness.Scratch, new HashSet<string>(), Admin, Ct)).Error!.StatusCode);
        Assert.Equal(404, service.StagingDirectory(id + 9).Error!.StatusCode);
        Assert.False(service.Accepts(id + 9, "dune.epub"));
        Assert.False(ImportStore.IsValidBatchId(null));
        Assert.False(ImportStore.IsValidBatchId("../../../etc/passwd"));
        Assert.False(ImportStore.IsValidBatchId(new string('A', 32)));
        Assert.True(ImportStore.IsValidBatchId(new string('0', 32)));
    }

    [Fact]
    public async Task Hidden_files_and_links_in_the_upload_are_ignored()
    {
        await using var harness = await ImportHarness.CreateAsync();
        var import = await ImportHarness.ForAsync(harness);
        import.Add(".hidden.epub", OrganisationFolderTests.Book("Hidden", "Someone"));
        import.Add(".secret/inner.epub", OrganisationFolderTests.Book("Inner", "Someone"));
        var outside = import.Harness.AddBook("../outside.epub", OrganisationFolderTests.Book("Outside", "Someone"));
        if (!OperatingSystem.IsWindows())
        {
            File.CreateSymbolicLink(Path.Combine(import.Source, "link.epub"), outside);
            Directory.CreateSymbolicLink(Path.Combine(import.Source, "linked"), Path.GetDirectoryName(outside)!);
        }

        var result = await import.ImportAsync(".hidden.epub", ".secret/inner.epub", "link.epub", "linked/outside.epub");

        Assert.Empty(result.Items);
    }

    [Fact]
    public async Task The_journal_survives_a_torn_final_line()
    {
        var mover = new CrashingMover(CrashKind.AfterMove, crashOn: 0);
        await using var harness = await ImportHarness.CreateAsync(mover);
        var import = await ImportHarness.ForAsync(harness);
        import.Add("a.epub", OrganisationFolderTests.Book("Alpha", "Author One"));
        await Assert.ThrowsAsync<SimulatedCrashException>(import.ImportAsync);
        await File.AppendAllTextAsync(Path.Combine(import.Store.BatchDirectory(import.Store.BatchIds().Single()), ImportStore.JournalFileName), "{\"Op\":\"mov", Ct);

        Assert.Equal(ImportBatchState.Running, import.Replay().State);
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
                Assert.Matches("\"Op\":\"move\"", last);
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

        public string Source => Path.Combine(Harness.Scratch, "staging");

        public ImportService Service => Harness.Services.GetRequiredService<ImportService>();

        public ImportStore Store => Harness.Services.GetRequiredService<ImportStore>();

        public static Task<LibraryHarness> CreateAsync(IFileMover? mover = null) =>
            LibraryHarness.CreateAsync(
                s =>
                {
                    s["Opdsy:Libraries:0:Name"] = "Managed";
                    s["Opdsy:Libraries:0:Mode"] = "Managed";
                    s["Opdsy:Libraries:0:Template"] = "{author}/{series}/{title}";
                },
                services: mover is null ? null : c => c.AddSingleton(mover));

        public static async Task<ImportHarness> ForAsync(LibraryHarness harness)
        {
            Directory.CreateDirectory(Path.Combine(harness.Scratch, "staging"));
            return new ImportHarness(harness, await harness.SynchroniseAsync());
        }

        public void Add(string relativePath, EpubBuilder? builder)
        {
            var path = Path.Combine(Source, relativePath);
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

        public async Task<ImportBatchView> ImportAsync() =>
            await ImportAsync([.. Directory.EnumerateFiles(Source, "*", SearchOption.AllDirectories).Select(f => Path.GetRelativePath(Source, f).Replace('\\', '/'))]);

        public async Task<ImportBatchView> ImportAsync(params string[] sources)
        {
            var result = await Service.ImportAsync(LibraryId, Source, sources.ToHashSet(StringComparer.Ordinal), Admin, Ct);
            Assert.Null(result.Error);
            return result.Value!;
        }

        public ImportReplay Replay()
        {
            var executor = Harness.Services.GetRequiredService<ImportExecutor>();
            return executor.Replay(Store.LoadPlan(Store.BatchIds().Single())!);
        }
    }
}
