using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Opdsy.Server.Data.Entities;
using Opdsy.Server.Library.Organisation;
using Opdsy.Server.Library.Scanning;
using Opdsy.Server.Testing;

namespace Opdsy.Server.Library.Tests;

public sealed class OrganisationFolderTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Filesystem_mode_indexes_the_directory_tree()
    {
        await using var harness = await LibraryHarness.CreateAsync();
        AddFixtureTree(harness);

        await harness.ScanAsync();
        var folders = await FoldersAsync(harness);

        Assert.Equal("", folders["loose.epub"]);
        Assert.Equal("Shelf", folders["Shelf/top.epub"]);
        Assert.Equal("Shelf/Deep/Deeper", folders["Shelf/Deep/Deeper/bottom.epub"]);
        Assert.Equal("Comics/Marvel", folders["Comics/Marvel/hero.epub"]);
        Assert.Equal("Audio", folders["Audio/Spoken/1.mp3"]);
        Assert.Equal("Audio", folders["Audio/Spoken/2.mp3"]);
    }

    [Fact]
    public async Task Moving_a_file_on_disk_updates_its_folder_on_rescan()
    {
        await using var harness = await LibraryHarness.CreateAsync();
        harness.AddBook("Old/book.epub");
        await harness.ScanAsync();
        Directory.CreateDirectory(harness.Book("New"));
        File.Move(harness.Book("Old/book.epub"), harness.Book("New/book.epub"));

        await harness.ScanAsync();

        Assert.Equal("New", (await FoldersAsync(harness))["New/book.epub"]);
    }

    [Fact]
    public async Task Read_only_libraries_are_scanned_and_indexed_without_any_writes()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        await using var harness = await LibraryHarness.CreateAsync();
        AddFixtureTree(harness);
        var before = Snapshot(harness.Books);
        SetReadOnly(harness.Books, readOnly: true);
        try
        {
            var result = await harness.ScanAsync();
            var folders = await FoldersAsync(harness);

            Assert.Equal(ScanOutcome.Completed, result.Outcome);
            Assert.Equal(7, folders.Count);
            Assert.Equal("Shelf/Deep/Deeper", folders["Shelf/Deep/Deeper/bottom.epub"]);
        }
        finally
        {
            SetReadOnly(harness.Books, readOnly: false);
        }

        Assert.Equal(before, Snapshot(harness.Books));
    }

    [Fact]
    public async Task Managed_mode_derives_the_hierarchy_from_the_template_without_moving_files()
    {
        await using var harness = await LibraryHarness.CreateAsync(s =>
        {
            s["Opdsy:Libraries:0:Name"] = "Managed";
            s["Opdsy:Libraries:0:Mode"] = "Managed";
            s["Opdsy:Libraries:0:Template"] = "{author}/{series}/{title}";
        });
        AddFixtureTree(harness);
        var before = Snapshot(harness.Books);

        await harness.ScanAsync();
        var folders = await FoldersAsync(harness);

        Assert.Equal("Ada Quill/Lantern Cycle", folders["Shelf/top.epub"]);
        Assert.Equal("Ada Quill", folders["Shelf/Deep/Deeper/bottom.epub"]);
        Assert.Equal("Jane Writer", folders["loose.epub"]);
        Assert.Equal("Narrator Person", folders["Audio/Spoken/1.mp3"]);
        Assert.Equal(before, Snapshot(harness.Books));
    }

    [Fact]
    public async Task Metadata_overrides_move_publications_between_template_folders()
    {
        await using var harness = await LibraryHarness.CreateAsync(s =>
        {
            s["Opdsy:Libraries:0:Name"] = "Managed";
            s["Opdsy:Libraries:0:Mode"] = "Managed";
            s["Opdsy:Libraries:0:Template"] = "{author}/{title}";
        });
        harness.AddBook("loose.epub");
        await harness.ScanAsync();
        var id = (await harness.PublicationsAsync()).Single().Id;

        await using (var scope = harness.Services.CreateAsyncScope())
        {
            var overrides = scope.ServiceProvider.GetRequiredService<Publications.MetadataOverrideService>();
            Assert.NotNull(await overrides.SetAsync(id, new Publications.MetadataOverride { Authors = ["New Person"] }, Ct));
        }

        Assert.Equal("New Person", (await FoldersAsync(harness))["loose.epub"]);
    }

    [Fact]
    public async Task Hybrid_preview_equals_the_applied_result()
    {
        Action<Dictionary<string, string?>> hybrid = s =>
        {
            s["Opdsy:Libraries:0:Name"] = "Hybrid";
            s["Opdsy:Libraries:0:Mode"] = "Hybrid";
            s["Opdsy:Libraries:0:Rules:0:Directory"] = "Comics";
            s["Opdsy:Libraries:0:Rules:0:GroupBy"] = "{series}";
            s["Opdsy:Libraries:0:Rules:2:Field"] = "tag";
            s["Opdsy:Libraries:0:Rules:2:Value"] = "fantasy";
            s["Opdsy:Libraries:0:Rules:2:GroupBy"] = "Fantasy/{author}";
            s["Opdsy:Libraries:0:Rules:1:Directory"] = "Shelf/Deep";
            s["Opdsy:Libraries:0:Rules:1:Flatten"] = "true";
        };
        await using var plain = await LibraryHarness.CreateAsync();
        await using var applied = await LibraryHarness.CreateAsync(hybrid);
        AddFixtureTree(plain);
        AddFixtureTree(applied);
        await plain.ScanAsync();
        await applied.ScanAsync();
        var request = new OrganisationPreviewRequest
        {
            Mode = OrganisationMode.Hybrid,
            Rules =
            [
                new HybridRuleDefinition { Directory = "Comics", GroupBy = "{series}" },
                new HybridRuleDefinition { Directory = "Shelf/Deep", Flatten = true },
                new HybridRuleDefinition { Field = "tag", Value = "fantasy", GroupBy = "Fantasy/{author}" },
            ],
        };

        var preview = await PreviewAsync(plain, request);
        var self = await PreviewAsync(applied, request);
        var folders = await FoldersAsync(applied);

        Assert.Equal(folders.Where(f => !f.Key.EndsWith("2.mp3", StringComparison.Ordinal)).Select(f => KeyValuePair.Create(f.Key, f.Value ?? "")).OrderBy(f => f.Key, StringComparer.Ordinal).ToList(),
            preview.Files.Select(f => KeyValuePair.Create(f.Path, f.ProposedFolder)).OrderBy(f => f.Key, StringComparer.Ordinal).ToList());
        Assert.Equal(0, self.Changed);
        Assert.True(preview.Changed > 0);
        Assert.Equal("Comics/Heroes", folders["Comics/Marvel/hero.epub"]);
        Assert.Equal("Fantasy/Ada Quill", folders["Shelf/top.epub"]);
        Assert.Equal("Shelf/Deep", folders["Shelf/Deep/Deeper/bottom.epub"]);
        Assert.Equal("Shelf", folders["Shelf/mid.epub"]);
        Assert.Equal(folders.Values.Distinct().Count(), preview.Folders.Count);
        Assert.Equal(6, preview.Folders.Sum(f => f.Count));
    }

    [Fact]
    public async Task Preview_rejects_invalid_requests_and_unknown_libraries()
    {
        await using var harness = await LibraryHarness.CreateAsync();
        var id = await harness.SynchroniseAsync();
        var service = harness.Services.GetRequiredService<OrganisationPreviewService>();

        var invalid = await service.PreviewAsync(id, new OrganisationPreviewRequest { Mode = OrganisationMode.Managed, Template = "{author}" }, Ct);
        var missing = await service.PreviewAsync(id + 50, new OrganisationPreviewRequest(), Ct);
        var empty = await service.PreviewAsync(id, new OrganisationPreviewRequest { Mode = OrganisationMode.Managed, Template = "{author}/{title}" }, Ct);

        Assert.Equal(400, invalid.Error!.StatusCode);
        Assert.Contains("{title}", invalid.Error.Message, StringComparison.Ordinal);
        Assert.Equal(404, missing.Error!.StatusCode);
        Assert.Equal(0, empty.Value!.Publications);
        Assert.Throws<ArgumentNullException>(() => service.PreviewAsync(id, null!, Ct).GetAwaiter().GetResult());
    }

    internal static void AddFixtureTree(LibraryHarness harness)
    {
        harness.AddBook("loose.epub");
        harness.AddBook("Shelf/top.epub", Book("Top", "Ada Quill", series: "Lantern Cycle", tag: "Fantasy"));
        harness.AddBook("Shelf/mid.epub", Book("Mid", "Bo Reed"));
        harness.AddBook("Shelf/Deep/Deeper/bottom.epub", Book("Bottom", "Ada Quill", tag: "Fantasy"));
        harness.AddBook("Comics/Marvel/hero.epub", Book("Hero", "Cy Ink", series: "Heroes", tag: "Fantasy"));
        new AudioBuilder { Title = "Part One", Album = "Spoken", Artist = "Narrator Person", TrackNumber = 1 }.WriteTo(harness.Book("Audio/Spoken/1.mp3"));
        new AudioBuilder { Title = "Part Two", Album = "Spoken", Artist = "Narrator Person", TrackNumber = 2 }.WriteTo(harness.Book("Audio/Spoken/2.mp3"));
    }

    internal static EpubBuilder Book(string title, string author, string? series = null, string? tag = null)
    {
        var builder = new EpubBuilder { Title = title };
        builder.Authors.Clear();
        builder.Authors.Add(new EpubAuthor(author));
        if (series is not null)
        {
            builder.CalibreSeries = (series, "1");
        }

        if (tag is not null)
        {
            builder.Subjects.Add(tag);
        }

        return builder;
    }

    internal static Task<Dictionary<string, string?>> FoldersAsync(LibraryHarness harness) =>
        harness.QueryAsync(db => db.LibraryFiles.AsNoTracking().ToDictionaryAsync(f => f.RelativePath, f => f.FolderPath, Ct));

    internal static SortedDictionary<string, string> Snapshot(string root)
    {
        var entries = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (var entry in new DirectoryInfo(root).EnumerateFileSystemInfos("*", SearchOption.AllDirectories))
        {
            var detail = entry is FileInfo file ? $"{file.Length}:{file.LastWriteTimeUtc.Ticks}" : "dir";
            entries[Path.GetRelativePath(root, entry.FullName)] = detail;
        }

        return entries;
    }

    private static async Task<OrganisationPreview> PreviewAsync(LibraryHarness harness, OrganisationPreviewRequest request)
    {
        var id = await harness.SynchroniseAsync();
        var result = await harness.Services.GetRequiredService<OrganisationPreviewService>().PreviewAsync(id, request, Ct);
        return result.Value!;
    }

    private static void SetReadOnly(string root, bool readOnly)
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        var directoryMode = readOnly ? UnixFileMode.UserRead | UnixFileMode.UserExecute : UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;
        var fileMode = readOnly ? UnixFileMode.UserRead : UnixFileMode.UserRead | UnixFileMode.UserWrite;
        foreach (var file in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories))
        {
            File.SetUnixFileMode(file, fileMode);
        }

        foreach (var directory in Directory.EnumerateDirectories(root, "*", SearchOption.AllDirectories).Append(root))
        {
            File.SetUnixFileMode(directory, directoryMode);
        }
    }
}
