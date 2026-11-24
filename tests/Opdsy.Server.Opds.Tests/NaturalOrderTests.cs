using Opdsy.Server.Data;
using Opdsy.Server.Data.Entities;
using static Opdsy.Server.Opds.Tests.PaginationTests;

namespace Opdsy.Server.Opds.Tests;

public sealed class NaturalOrderTests : IAsyncLifetime
{
    private OpdsTestHost host = null!;

    public async ValueTask InitializeAsync()
    {
        host = await OpdsTestHost.StartAsync(pageSize: 2);
        await host.SeedAsync(db =>
        {
            var shelf = Seed.Library(db, "Comics", host.Directory.Combine("books", "comics"));
            Place(Seed.Book(db, shelf, "Volume 10", 1), "Saga/10");
            Place(Seed.Book(db, shelf, "Volume 2", 2), "Saga/2");
            Place(Seed.Book(db, shelf, "Volume 1", 3), "Saga/1");
            Place(Seed.Book(db, shelf, "issue 11", 4), "Run");
            Place(Seed.Book(db, shelf, "Issue 10", 5), "Run");
            Place(Seed.Book(db, shelf, "Issue 9", 6), "Run");
            Place(Seed.Book(db, shelf, "Issue 1", 7), "Run");
            return Task.CompletedTask;
        });
    }

    public async ValueTask DisposeAsync() => await host.DisposeAsync();

    [Fact]
    public async Task Subfolders_are_listed_in_natural_order()
    {
        using var json = await GetAsync(host, "/opds/v2/libraries/1/folders/Saga");

        Assert.Equal(["1", "2", "10"], json.RootElement.GetProperty("navigation").EnumerateArray().Select(n => n.GetProperty("title").GetString()));
    }

    [Fact]
    public async Task Titles_page_in_natural_order()
    {
        var titles = new List<string?>();
        string? href = "/opds/v2/libraries/1/folders/Run";
        while (href is not null)
        {
            using var page = await GetAsync(host, href);
            titles.AddRange(page.RootElement.GetProperty("publications").EnumerateArray().Select(p => p.GetProperty("metadata").GetProperty("title").GetString()));
            href = page.RootElement.GetProperty("links").EnumerateArray()
                .Where(l => l.GetProperty("rel").GetString() == "next")
                .Select(l => l.GetProperty("href").GetString())
                .FirstOrDefault();
        }

        Assert.Equal(["Issue 1", "Issue 9", "Issue 10", "issue 11"], titles);
    }

    [Theory]
    [InlineData("Issue 2", "Issue 10", -1)]
    [InlineData("issue 2", "Issue 2", 1)]
    [InlineData("Issue 02", "Issue 2", 0)]
    [InlineData("Book", "Book 1", -1)]
    public void Collation_compares_numbers_by_value(string x, string y, int expected)
    {
        var actual = Math.Sign(NaturalCollation.Comparer.Compare(x, y));

        if (expected == 0)
        {
            Assert.NotEqual(0, actual);
            Assert.Equal(actual, -Math.Sign(NaturalCollation.Comparer.Compare(y, x)));
        }
        else
        {
            Assert.Equal(expected, actual);
        }
    }

    private static void Place(Publication publication, string folder) => publication.Files.First().FolderPath = folder;
}
