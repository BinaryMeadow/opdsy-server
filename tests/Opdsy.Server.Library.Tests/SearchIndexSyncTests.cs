using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Opdsy.Server.Data.Search;
using Opdsy.Server.Library.Publications;
using Opdsy.Server.Testing;

namespace Opdsy.Server.Library.Tests;

public sealed class SearchIndexSyncTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Scanned_books_are_indexed_with_every_searchable_field()
    {
        await using var harness = await LibraryHarness.CreateAsync();
        var builder = new EpubBuilder
        {
            Title = "Ünïcode Story",
            Subtitle = "Second Part",
            Publisher = "Harbour Press",
            Description = "<p>A keeper &amp; the <b>lighthouse</b></p>",
            CalibreSeries = ("Tidewater", "2"),
        };
        builder.Authors.Clear();
        builder.Authors.Add(new EpubAuthor("Олег Писатель"));
        builder.Subjects.Add("Seafaring");
        harness.AddBook("a.epub", builder);

        await harness.ScanAsync();
        var id = (await harness.PublicationsAsync()).Single().Id;

        foreach (var query in new[] { "unicode", "second", "harbour", "lighthouse", "tidewater", "олег", "seafaring" })
        {
            Assert.Equal([id], await MatchAsync(harness, Quoted(query)));
        }

        Assert.Empty(await MatchAsync(harness, "\"amp\""));
        Assert.Empty(await MatchAsync(harness, "\"b\""));
        Assert.Equal(1, await RowsAsync(harness));
    }

    [Fact]
    public async Task Changed_moved_missing_and_purged_files_keep_the_index_in_step()
    {
        await using var harness = await LibraryHarness.CreateAsync(s => s["Opdsy:Scanning:MissingGracePeriod"] = "1.00:00:00");
        harness.AddBook("a.epub", new EpubBuilder { Title = "Harbour Lights" });
        harness.AddBook("b.epub", new EpubBuilder { Title = "Inland Roads" });
        await harness.ScanAsync();
        var id = (await harness.PublicationsAsync()).Single(p => p.Title == "Harbour Lights").Id;

        harness.AddBook("a.epub", new EpubBuilder { Title = "Harbour Darkness", Body = "changed" });
        File.SetLastWriteTimeUtc(harness.Book("a.epub"), DateTime.UtcNow.AddMinutes(1));
        await harness.ScanAsync();
        Assert.Empty(await MatchAsync(harness, Quoted("lights")));
        Assert.Equal([id], await MatchAsync(harness, Quoted("darkness")));

        Directory.CreateDirectory(harness.Book("moved"));
        File.Move(harness.Book("a.epub"), harness.Book("moved/a.epub"));
        await harness.ScanAsync();
        Assert.Equal([id], await MatchAsync(harness, Quoted("darkness")));
        Assert.Equal(2, await RowsAsync(harness));

        File.Delete(harness.Book("moved/a.epub"));
        await harness.ScanAsync();
        Assert.Equal([id], await MatchAsync(harness, Quoted("darkness")));

        harness.Clock.Advance(TimeSpan.FromDays(2));
        await harness.ScanAsync();
        Assert.Empty(await MatchAsync(harness, Quoted("darkness")));
        Assert.Equal(1, await RowsAsync(harness));
        Assert.Single(await MatchAsync(harness, Quoted("inland")));
    }

    [Fact]
    public async Task Metadata_overrides_are_searchable_and_clearing_restores_the_original()
    {
        await using var harness = await LibraryHarness.CreateAsync();
        harness.AddBook("a.epub", new EpubBuilder { Title = "Original Voyage" });
        await harness.ScanAsync();
        var id = (await harness.PublicationsAsync()).Single().Id;

        await WithOverridesAsync(harness, s => s.SetAsync(id, new MetadataOverride { Title = "Corrected Voyage", Authors = ["Mira Stone"], Tags = ["Curated"] }, Ct));
        Assert.Equal([id], await MatchAsync(harness, Quoted("corrected")));
        Assert.Equal([id], await MatchAsync(harness, "{contributors} : \"stone\""));
        Assert.Equal([id], await MatchAsync(harness, "{subjects} : \"curated\""));
        Assert.Empty(await MatchAsync(harness, Quoted("original")));

        await WithOverridesAsync(harness, s => s.ClearAsync(id, Ct));
        Assert.Equal([id], await MatchAsync(harness, Quoted("original")));
        Assert.Empty(await MatchAsync(harness, Quoted("corrected")));
        Assert.Empty(await MatchAsync(harness, "{contributors} : \"stone\""));
    }

    [Fact]
    public async Task Rebuild_matches_incremental_indexing()
    {
        await using var harness = await LibraryHarness.CreateAsync();
        harness.AddBook("a.epub", new EpubBuilder { Title = "東京物語" });
        harness.AddBook("b.epub", new EpubBuilder { Title = "Café Society" });
        await harness.ScanAsync();
        var before = await DocumentsAsync(harness);

        await harness.QueryAsync(async db =>
        {
            await SearchIndex.RebuildAsync(db, Ct);
            return 0;
        });

        Assert.Equal(before, await DocumentsAsync(harness));
        Assert.Single(await MatchAsync(harness, "\"京 物\""));
        Assert.Single(await MatchAsync(harness, Quoted("cafe")));
        Assert.True(await harness.QueryAsync(db => SearchIndex.IsCurrentAsync(db, Ct)));
    }

    private static string Quoted(string term) => "\"" + term + "\"";

    private static Task<List<int>> MatchAsync(LibraryHarness harness, string match) =>
        harness.QueryAsync(db => db.Database.SqlQuery<int>($"SELECT rowid AS Value FROM PublicationSearch WHERE PublicationSearch MATCH {match}").ToListAsync(Ct));

    private static Task<int> RowsAsync(LibraryHarness harness) =>
        harness.QueryAsync(db => db.Database.SqlQuery<int>($"SELECT COUNT(*) AS Value FROM PublicationSearch").SingleAsync(Ct));

    private static Task<List<string>> DocumentsAsync(LibraryHarness harness) =>
        harness.QueryAsync(db => db.Database.SqlQuery<string>($"SELECT rowid || '|' || title || '|' || contributors || '|' || ifnull(series, '') || '|' || ifnull(subjects, '') || '|' || ifnull(description, '') AS Value FROM PublicationSearch ORDER BY rowid").ToListAsync(Ct));

    private static async Task<T> WithOverridesAsync<T>(LibraryHarness harness, Func<MetadataOverrideService, Task<T>> action)
    {
        await using var scope = harness.Services.CreateAsyncScope();
        return await action(scope.ServiceProvider.GetRequiredService<MetadataOverrideService>());
    }
}
