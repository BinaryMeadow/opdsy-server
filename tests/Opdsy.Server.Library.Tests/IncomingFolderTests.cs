using Microsoft.Extensions.DependencyInjection;
using Opdsy.Server.Library.Configuration;
using Opdsy.Server.Library.Organisation.Import;
using Opdsy.Server.Testing;

namespace Opdsy.Server.Library.Tests;

public sealed class IncomingFolderTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Books_are_filed_once_the_folder_stops_changing_and_unsupported_files_wait_with_a_reason()
    {
        await using var harness = await CreateAsync();
        var libraryId = await harness.SynchroniseAsync();
        var service = harness.Services.GetRequiredService<IncomingFolderService>();
        var incoming = Path.Join(harness.Scratch, "incoming");
        Write(Path.Join(incoming, "new", "dune.epub"), OrganisationFolderTests.Book("Dune", "Frank Herbert", series: "Dune Chronicles"));
        Directory.CreateDirectory(incoming);
        await File.WriteAllTextAsync(Path.Join(incoming, "notes.xyz"), "not a book", Ct);

        await service.CheckAllAsync(Ct);

        var settling = service.StatusOf(libraryId)!;
        Assert.Equal(2, settling.Settling);
        Assert.False(File.Exists(harness.Book("Frank Herbert/Dune Chronicles/Dune.epub")));

        await service.CheckAllAsync(Ct);

        var status = service.StatusOf(libraryId)!;
        Assert.True(File.Exists(harness.Book("Frank Herbert/Dune Chronicles/Dune.epub")));
        Assert.False(Directory.Exists(Path.Join(incoming, "new")));
        Assert.Equal(1, status.Filed);
        Assert.Equal(0, status.Settling);
        Assert.Equal("notes.xyz", Assert.Single(status.Waiting).Path);
        Assert.True(File.Exists(Path.Join(incoming, "notes.xyz")));

        await service.CheckAllAsync(Ct);

        Assert.Single(service.StatusOf(libraryId)!.Waiting);

        Write(Path.Join(incoming, "emma.epub"), OrganisationFolderTests.Book("Emma", "Jane Austen"));
        await service.CheckAllAsync(Ct);

        Assert.Equal(1, service.StatusOf(libraryId)!.Settling);
    }

    [Fact]
    public async Task Check_now_files_straight_away_and_creates_a_missing_folder()
    {
        await using var harness = await CreateAsync();
        var libraryId = await harness.SynchroniseAsync();
        var service = harness.Services.GetRequiredService<IncomingFolderService>();
        var incoming = Path.Join(harness.Scratch, "incoming");

        var empty = await service.CheckNowAsync(libraryId, Ct);

        Assert.True(Directory.Exists(incoming));
        Assert.True(empty!.Exists);
        Write(Path.Join(incoming, "emma.epub"), OrganisationFolderTests.Book("Emma", "Jane Austen"));

        var status = await service.CheckNowAsync(libraryId, Ct);

        Assert.Equal(1, status!.Filed);
        Assert.True(File.Exists(harness.Book("Jane Austen/Emma.epub")));
        Assert.Null(await service.CheckNowAsync(libraryId + 100, Ct));
    }

    [Theory]
    [InlineData("Pdfs")]
    [InlineData("Books")]
    [InlineData("Comics")]
    public async Task Pdfs_are_filed_by_their_metadata_or_file_name(string kind)
    {
        await using var harness = await LibraryHarness.CreateAsync(s =>
        {
            s["Opdsy:Libraries:0:Name"] = "Managed";
            s["Opdsy:Libraries:0:Mode"] = "Managed";
            s["Opdsy:Libraries:0:Kind"] = kind;
            s["Opdsy:Libraries:0:Template"] = "{author}/{title}";
            s["Opdsy:Libraries:0:Incoming"] = "../incoming";
        });
        var libraryId = await harness.SynchroniseAsync();
        var service = harness.Services.GetRequiredService<IncomingFolderService>();
        var incoming = Path.Join(harness.Scratch, "incoming");
        new PdfBuilder { Title = "Field Guide", Author = "Ada Writer" }.WriteTo(Path.Join(incoming, "scan-001.pdf"));
        new PdfBuilder { Title = null, Author = null }.WriteTo(Path.Join(incoming, "Tax Return 2024.pdf"));

        var status = await service.CheckNowAsync(libraryId, Ct);

        Assert.Equal(2, status!.Filed);
        Assert.Empty(status.Waiting);
        Assert.True(File.Exists(harness.Book("Ada Writer/Field Guide.pdf")));
        Assert.True(File.Exists(harness.Book("Unknown author/Tax Return 2024.pdf")));
    }

    [Fact]
    public async Task Nas_and_desktop_clutter_is_not_listed_as_waiting_and_does_not_keep_folders_behind()
    {
        await using var harness = await CreateAsync();
        var libraryId = await harness.SynchroniseAsync();
        var service = harness.Services.GetRequiredService<IncomingFolderService>();
        var incoming = Path.Join(harness.Scratch, "incoming");
        Write(Path.Join(incoming, "Frank Herbert", "Dune (1)", "Dune.epub"), OrganisationFolderTests.Book("Dune", "Frank Herbert"));
        Clutter(Path.Join(incoming, "Frank Herbert", "Dune (1)", "@eaDir", "Dune.epub@SynoEAStream"));
        Clutter(Path.Join(incoming, "Frank Herbert", "@eaDir", "Dune (1)@SynoEAStream"));
        Clutter(Path.Join(incoming, "Frank Herbert", ".DS_Store"));
        Clutter(Path.Join(incoming, "Frank Herbert", "Thumbs.db"));
        Clutter(Path.Join(incoming, "@eaDir", "Frank Herbert@SynoEAStream"));
        Clutter(Path.Join(incoming, "Kept", "notes.xyz"));
        Clutter(Path.Join(incoming, "Kept", "@eaDir", "notes.xyz@SynoEAStream"));

        var status = await service.CheckNowAsync(libraryId, Ct);

        Assert.Equal(1, status!.Filed);
        Assert.Equal("Kept/notes.xyz", Assert.Single(status.Waiting).Path);
        Assert.False(Directory.Exists(Path.Join(incoming, "Frank Herbert")));
        Assert.True(File.Exists(Path.Join(incoming, "Kept", "@eaDir", "notes.xyz@SynoEAStream")));

        File.Delete(Path.Join(incoming, "Kept", "notes.xyz"));
        Clutter(Path.Join(incoming, "Old", "@eaDir", "gone.epub@SynoEAStream"));

        status = await service.CheckNowAsync(libraryId, Ct);

        Assert.Empty(status!.Waiting);
        Assert.False(Directory.Exists(Path.Join(incoming, "Kept")));
        Assert.False(Directory.Exists(Path.Join(incoming, "Old")));
        Assert.True(Directory.Exists(incoming));
    }

    [Fact]
    public async Task A_book_that_arrives_while_a_pass_is_filing_is_picked_up_by_the_next_check()
    {
        var incoming = "";
        var mover = new ArrivingMover(() => Write(Path.Join(incoming, "late", "emma.epub"), OrganisationFolderTests.Book("Emma", "Jane Austen")));
        await using var harness = await LibraryHarness.CreateAsync(
            s =>
            {
                s["Opdsy:Libraries:0:Name"] = "Managed";
                s["Opdsy:Libraries:0:Mode"] = "Managed";
                s["Opdsy:Libraries:0:Template"] = "{author}/{title}";
                s["Opdsy:Libraries:0:Incoming"] = "../incoming";
            },
            services: c => c.AddSingleton<IFileMover>(mover));
        var libraryId = await harness.SynchroniseAsync();
        var service = harness.Services.GetRequiredService<IncomingFolderService>();
        incoming = Path.Join(harness.Scratch, "incoming");
        Write(Path.Join(incoming, "dune.epub"), OrganisationFolderTests.Book("Dune", "Frank Herbert"));

        Assert.Equal(1, (await service.CheckNowAsync(libraryId, Ct))!.Filed);
        Assert.True(File.Exists(Path.Join(incoming, "late", "emma.epub")));

        await service.CheckAllAsync(Ct);

        Assert.True(File.Exists(harness.Book("Jane Austen/Emma.epub")));
        Assert.False(Directory.Exists(Path.Join(incoming, "late")));
    }

    [Fact]
    public void An_incoming_folder_inside_a_library_or_shared_by_two_libraries_is_refused()
    {
        var options = new LibraryOptions
        {
            BooksDirectory = "/data/books",
            Libraries =
            [
                new LibraryDefinition { Name = "One", Path = "one", Incoming = "one/incoming" },
                new LibraryDefinition { Name = "Two", Path = "two", Incoming = "/data/drop" },
                new LibraryDefinition { Name = "Three", Path = "three", Incoming = "/data/drop/three" },
            ],
        };

        var failures = new LibraryOptionsValidator().Validate(null, options).Failures!.ToList();

        Assert.Contains("Opdsy:Libraries 'One' Incoming must be outside every library folder, not the same as, inside or around one.", failures);
        Assert.Contains("Opdsy:Libraries 'Two' Incoming must not overlap another library's Incoming folder.", failures);
        Assert.Contains("Opdsy:Libraries 'Three' Incoming must not overlap another library's Incoming folder.", failures);
    }

    private static Task<LibraryHarness> CreateAsync() =>
        LibraryHarness.CreateAsync(s =>
        {
            s["Opdsy:Libraries:0:Name"] = "Managed";
            s["Opdsy:Libraries:0:Mode"] = "Managed";
            s["Opdsy:Libraries:0:Template"] = "{author}/{series}/{title}";
            s["Opdsy:Libraries:0:Incoming"] = "../incoming";
        });

    private static void Write(string path, EpubBuilder builder)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        builder.WriteTo(path);
    }

    private static void Clutter(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "clutter");
    }

    private sealed class ArrivingMover(Action arrive) : IFileMover
    {
        private bool arrived;

        public void Move(string source, string target)
        {
            File.Move(source, target);
            if (!arrived)
            {
                arrived = true;
                arrive();
            }
        }
    }
}
