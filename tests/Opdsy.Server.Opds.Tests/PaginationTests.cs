using System.Diagnostics;
using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Opdsy.Server.Data.Search;

namespace Opdsy.Server.Opds.Tests;

public sealed class PaginationTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(0, 0, false)]
    [InlineData(1, 1, false)]
    [InlineData(50, 50, false)]
    [InlineData(51, 50, true)]
    public async Task First_page_boundaries(int total, int onFirstPage, bool hasNext)
    {
        await using var host = await OpdsTestHost.StartAsync();
        await SeedBooksAsync(host, total);

        using var page = await GetAsync(host, "/opds/v2/libraries/1");
        var metadata = page.RootElement.GetProperty("metadata");
        Assert.Equal(total, metadata.GetProperty("numberOfItems").GetInt32());
        Assert.Equal(50, metadata.GetProperty("itemsPerPage").GetInt32());
        Assert.Equal(1, metadata.GetProperty("currentPage").GetInt32());
        Assert.Equal(onFirstPage, Publications(page).Count);
        Assert.Equal(hasNext, Link(page, "next") is not null);
        Assert.Null(Link(page, "previous"));
        Assert.NotNull(Link(page, "first"));
        Assert.Equal(hasNext ? "http://localhost/opds/v2/libraries/1?page=2" : "http://localhost/opds/v2/libraries/1", Link(page, "last"));
        if (total == 0)
        {
            Assert.False(page.RootElement.TryGetProperty("publications", out _));
            Assert.Single(page.RootElement.GetProperty("navigation").EnumerateArray());
        }
    }

    [Fact]
    public async Task Fifty_one_items_put_one_on_the_second_page_with_links_back()
    {
        await using var host = await OpdsTestHost.StartAsync();
        await SeedBooksAsync(host, 51);

        using var first = await GetAsync(host, "/opds/v2/libraries/1");
        using var second = await GetAsync(host, Link(first, "next")!);
        Assert.Equal(2, second.RootElement.GetProperty("metadata").GetProperty("currentPage").GetInt32());
        Assert.Equal(["Book 00051"], Publications(second));
        Assert.Null(Link(second, "next"));
        Assert.Equal("http://localhost/opds/v2/libraries/1", Link(second, "previous"));

        using var last = await GetAsync(host, Link(first, "last")!);
        Assert.Equal(["Book 00051"], Publications(last));
    }

    [Fact]
    public async Task Walking_next_then_previous_visits_every_item_once_in_order()
    {
        await using var host = await OpdsTestHost.StartAsync(pageSize: 7);
        await SeedBooksAsync(host, 30);
        var expected = Enumerable.Range(1, 30).Select(i => $"Book {i:D5}").ToList();

        var forward = new List<string>();
        var pages = new List<List<string>>();
        string? next = "/opds/v2/libraries/1";
        string? previous = null;
        while (next is not null)
        {
            using var page = await GetAsync(host, next);
            pages.Add(Publications(page));
            forward.AddRange(pages[^1]);
            next = Link(page, "next");
            previous = Link(page, "previous");
        }

        Assert.Equal(expected, forward);
        Assert.Equal(5, pages.Count);

        var backward = new List<List<string>>();
        while (previous is not null)
        {
            using var page = await GetAsync(host, previous);
            backward.Add(Publications(page));
            previous = Link(page, "previous");
        }

        backward.Reverse();
        Assert.Equal(pages.Take(4), backward);
    }

    [Fact]
    public async Task Page_numbers_without_anchors_use_offsets_and_tail_reads()
    {
        await using var host = await OpdsTestHost.StartAsync(pageSize: 7);
        await SeedBooksAsync(host, 30);

        using var third = await GetAsync(host, "/opds/v2/libraries/1?page=3");
        Assert.Equal(Enumerable.Range(15, 7).Select(i => $"Book {i:D5}"), Publications(third));

        using var last = await GetAsync(host, "/opds/v2/libraries/1?page=5");
        Assert.Equal(["Book 00029", "Book 00030"], Publications(last));

        using var stale = await GetAsync(host, "/opds/v2/libraries/1?page=2&after=99999");
        Assert.Equal(Enumerable.Range(8, 7).Select(i => $"Book {i:D5}"), Publications(stale));

        using var staleBefore = await GetAsync(host, "/opds/v2/libraries/1?page=2&before=99999");
        Assert.Equal(Enumerable.Range(8, 7).Select(i => $"Book {i:D5}"), Publications(staleBefore));
    }

    [Theory]
    [InlineData("/opds/v2/libraries/1?page=0", HttpStatusCode.BadRequest)]
    [InlineData("/opds/v2/libraries/1?page=abc", HttpStatusCode.BadRequest)]
    [InlineData("/opds/v2/libraries/1?page=1&page=2", HttpStatusCode.BadRequest)]
    [InlineData("/opds/v2/libraries/1?after=1&before=2", HttpStatusCode.BadRequest)]
    [InlineData("/opds/v2/libraries/1?page=9", HttpStatusCode.NotFound)]
    [InlineData("/opds/v2/authors?page=9", HttpStatusCode.NotFound)]
    [InlineData("/opds/v2/authors?page=-1", HttpStatusCode.BadRequest)]
    [InlineData("/opds/v2/libraries/99", HttpStatusCode.NotFound)]
    public async Task Invalid_page_requests_return_problem_details(string path, HttpStatusCode status)
    {
        await using var host = await OpdsTestHost.StartAsync();
        await SeedBooksAsync(host, 3);

        using var response = await host.Client.GetAsync(new Uri(path, UriKind.Relative), Token);

        Assert.Equal(status, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task Titles_sort_case_insensitively_by_sort_title()
    {
        await using var host = await OpdsTestHost.StartAsync();
        await host.SeedAsync(db =>
        {
            var library = Seed.Library(db, "Mixed", host.Directory.Combine("mixed"));
            Seed.Book(db, library, "cherry", 1);
            Seed.Book(db, library, "Banana", 2);
            Seed.Book(db, library, "The Apple", 3, "apple");
            return Task.CompletedTask;
        });

        using var page = await GetAsync(host, "/opds/v2/libraries/1");

        Assert.Equal(["The Apple", "Banana", "cherry"], Publications(page));
    }

    [Fact]
    public async Task Fifty_thousand_items_page_quickly_at_both_ends()
    {
        await using var host = await OpdsTestHost.StartAsync();
        await SeedBooksAsync(host, 50_000);
        var timer = Stopwatch.StartNew();

        using var first = await GetAsync(host, "/opds/v2/libraries/1");
        using var second = await GetAsync(host, Link(first, "next")!);
        using var last = await GetAsync(host, Link(first, "last")!);
        using var beforeLast = await GetAsync(host, Link(last, "previous")!);

        Assert.Equal(50_000, first.RootElement.GetProperty("metadata").GetProperty("numberOfItems").GetInt32());
        Assert.Equal("Book 00051", Publications(second)[0]);
        Assert.Equal(1000, last.RootElement.GetProperty("metadata").GetProperty("currentPage").GetInt32());
        Assert.Equal("Book 50000", Publications(last)[^1]);
        Assert.Equal("Book 49901", Publications(beforeLast)[0]);
        Assert.True(timer.Elapsed < TimeSpan.FromSeconds(10), $"Paging took {timer.Elapsed}.");
    }

    internal static async Task SeedBooksAsync(OpdsTestHost host, int count, bool index = false)
    {
        await host.SeedAsync(db =>
        {
            Seed.Library(db, "Fiction", host.Directory.Combine("fiction"));
            return Task.CompletedTask;
        });
        if (count == 0)
        {
            return;
        }

        await host.SeedAsync(async db =>
        {
            await db.Database.ExecuteSqlAsync($"""
                WITH RECURSIVE n(i) AS (SELECT 1 UNION ALL SELECT i + 1 FROM n WHERE i < {count})
                INSERT INTO Publications (Identifier, Title, SortTitle, Modified, Added)
                SELECT 'urn:uuid:book-' || i, 'Book ' || printf('%05d', i), 'Book ' || printf('%05d', i), '2025-03-04 05:06:07+00:00', '2025-03-04 05:06:07+00:00' FROM n
                """, Token);
            await db.Database.ExecuteSqlAsync($"""
                INSERT INTO LibraryFiles (LibraryId, RelativePath, MediaType, Length, LastModified, IsMissing, PublicationId)
                SELECT 1, 'book-' || Id || '.epub', 'application/epub+zip', 1000, '2025-03-04 05:06:07+00:00', 0, Id FROM Publications
                """, Token);
            if (index)
            {
                await SearchIndex.RebuildAsync(db, Token);
            }
        });
    }

    internal static async Task<JsonDocument> GetAsync(OpdsTestHost host, string path)
    {
        using var response = await host.Client.GetAsync(new Uri(path, UriKind.RelativeOrAbsolute), Token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return JsonDocument.Parse(await response.Content.ReadAsStringAsync(Token));
    }

    internal static string? Link(JsonDocument feed, string rel) =>
        feed.RootElement.GetProperty("links").EnumerateArray()
            .Where(l => l.GetProperty("rel").GetString() == rel)
            .Select(l => l.GetProperty("href").GetString())
            .FirstOrDefault();

    internal static List<string> Publications(JsonDocument feed) =>
        feed.RootElement.TryGetProperty("publications", out var publications)
            ? [.. publications.EnumerateArray().Select(p => p.GetProperty("metadata").GetProperty("title").GetString()!)]
            : [];
}
