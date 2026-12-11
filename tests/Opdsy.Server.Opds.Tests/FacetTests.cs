using System.Diagnostics;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Opdsy.Server.Data;
using Opdsy.Server.Data.Entities;
using static Opdsy.Server.Opds.Tests.PaginationTests;
using static Opdsy.Server.Opds.Tests.SearchTests;

namespace Opdsy.Server.Opds.Tests;

public sealed class FacetTests
{
    private const string Epub = "application/epub+zip";
    private const string Pdf = "application/pdf";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Every_facet_count_matches_the_database_and_the_followed_feed()
    {
        await using var host = await StartAsync();

        using var feed = await GetAsync(host, "/opds/v2/libraries/1");
        var groups = Groups(feed);

        Assert.Equal(["Format", "Language", "Series", "Read status", "Sort by"], groups.Keys);
        await using var scope = host.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<OpdsyDbContext>();
        var visible = db.Publications.Where(p => p.Files.Any(f => !f.IsMissing && f.LibraryId == 1));
        Assert.Equal(await visible.CountAsync(Token), Count(feed));
        Assert.Equal(await visible.CountAsync(p => p.Files.Any(f => !f.IsMissing && f.LibraryId == 1 && f.MediaType == Pdf), Token), Advertised(groups["Format"], "PDF"));
        Assert.Equal(await visible.CountAsync(p => p.Files.Any(f => !f.IsMissing && f.LibraryId == 1 && f.MediaType == Epub), Token), Advertised(groups["Format"], "EPUB"));
        Assert.Equal(await visible.CountAsync(p => p.Language == "fr", Token), Advertised(groups["Language"], Language("fr")));
        Assert.Equal(await visible.CountAsync(p => p.Language == "en" || p.Language == "en-GB", Token), Advertised(groups["Language"], Language("en")));
        Assert.Equal(await visible.CountAsync(p => p.Series!.Name == "Alpha", Token), Advertised(groups["Series"], "Alpha"));
        Assert.Equal(await visible.CountAsync(Token), Advertised(groups["Read status"], "Unread"));

        foreach (var (_, links) in groups)
        {
            foreach (var link in links)
            {
                using var followed = await GetAsync(host, link.Href);
                Assert.Equal(link.Count, Count(followed));
            }
        }
    }

    [Fact]
    public async Task Active_facets_are_marked_and_counts_exclude_their_own_group()
    {
        await using var host = await StartAsync();

        using var feed = await GetAsync(host, "/opds/v2/libraries/1?format=" + Uri.EscapeDataString(Pdf) + "&language=fr");
        var groups = Groups(feed);

        Assert.Equal("PDF", Assert.Single(groups["Format"], l => l.Self).Title);
        Assert.Equal(Language("fr"), Assert.Single(groups["Language"], l => l.Self).Title);
        Assert.Equal("All", Assert.Single(groups["Series"], l => l.Self).Title);
        Assert.Equal("Title", Assert.Single(groups["Sort by"], l => l.Self).Title);
        Assert.Equal(Count(feed), Advertised(groups["Format"], "PDF"));
        Assert.Equal(Count(feed), Advertised(groups["Language"], Language("fr")));
        Assert.True(Advertised(groups["Format"], "All") >= Count(feed));
        Assert.All(groups["Sort by"], link => Assert.Equal(Count(feed), link.Count));
    }

    [Fact]
    public async Task Facet_and_paging_links_preserve_other_parameters()
    {
        await using var host = await StartAsync(pageSize: 3);

        using var feed = await GetAsync(host, "/opds/v2/libraries/1?language=fr&sort=added");
        var groups = Groups(feed);
        var pdf = groups["Format"].Single(l => l.Title == "PDF").Href;
        var next = Link(feed, "next");

        Assert.Equal("http://localhost/opds/v2/libraries/1?language=fr&format=application%2Fpdf&sort=added", pdf);
        Assert.Equal("http://localhost/opds/v2/libraries/1?language=fr&sort=added", groups["Format"].Single(l => l.Title == "All").Href);
        Assert.Equal("http://localhost/opds/v2/libraries/1?language=fr", groups["Sort by"].Single(l => l.Title == "Title").Href);
        Assert.NotNull(next);
        Assert.StartsWith("http://localhost/opds/v2/libraries/1?language=fr&sort=added&", next, StringComparison.Ordinal);
        Assert.Equal(Link(feed, "self"), Link(feed, "first"));

        var seen = new List<string>();
        string? cursor = Link(feed, "self");
        while (cursor is not null)
        {
            using var page = await GetAsync(host, cursor);
            Assert.Equal(Count(feed), Count(page));
            Assert.All(Groups(page)["Format"], link => Assert.DoesNotContain("page=", link.Href, StringComparison.Ordinal));
            seen.AddRange(Publications(page));
            cursor = Link(page, "next");
        }

        Assert.Equal(Count(feed), seen.Count);
        Assert.Equal(seen.Count, seen.Distinct().Count());
    }

    [Fact]
    public async Task Facets_combine_with_search()
    {
        await using var host = await StartAsync();

        using var feed = await GetAsync(host, "/opds/v2/search?query=volume&format=" + Uri.EscapeDataString(Pdf));
        var groups = Groups(feed);

        Assert.All(Publications(feed), title => Assert.Contains("Volume", title, StringComparison.Ordinal));
        Assert.Equal(Count(feed), Advertised(groups["Format"], "PDF"));
        Assert.Equal("Relevance", Assert.Single(groups["Sort by"], l => l.Self).Title);
        Assert.All(groups.Values.SelectMany(l => l), link => Assert.Contains("query=volume", link.Href, StringComparison.Ordinal));
        foreach (var link in groups["Language"])
        {
            using var followed = await GetAsync(host, link.Href);
            Assert.Equal(link.Count, Count(followed));
        }
    }

    [Fact]
    public async Task Read_status_uses_stored_progress_for_the_signed_in_user()
    {
        await using var host = await StartAsync();
        await host.SeedAsync(async db =>
        {
            var reader = new User { UserName = "reader", PasswordHash = "x", CreatedAt = Seed.Time };
            var other = new User { UserName = "other", PasswordHash = "x", CreatedAt = Seed.Time };
            db.Users.AddRange(reader, other);
            await db.SaveChangesAsync(Token);
            var ids = await db.Publications.OrderBy(p => p.Id).Select(p => p.Id).Take(4).ToListAsync(Token);
            db.ReadingProgress.AddRange(
                Progress(reader, ids[0], 1),
                Progress(reader, ids[1], 0.4),
                Progress(reader, ids[2], null),
                Progress(other, ids[3], 1));
        });
        host.Access.UserId = 1;

        using var feed = await GetAsync(host, "/opds/v2/libraries/1");
        var status = Groups(feed)["Read status"];

        Assert.Equal(1, Advertised(status, "Read"));
        Assert.Equal(2, Advertised(status, "Reading"));
        Assert.Equal(Count(feed) - 3, Advertised(status, "Unread"));
        foreach (var link in status)
        {
            using var followed = await GetAsync(host, link.Href);
            Assert.Equal(link.Count, Count(followed));
        }

        host.Access.IsAnonymous = true;
        using var anonymous = await GetAsync(host, "/opds/v2/libraries/1?status=read");
        Assert.Equal(0, Count(anonymous));
    }

    [Fact]
    public async Task Catalogue_modified_time_is_reused_until_a_catalogue_progress_or_scan_write()
    {
        await using var host = await OpdsTestHost.StartAsync();
        var cache = host.Services.GetRequiredService<Feeds.CatalogueModifiedCache>();
        var loads = 0;
        Task<DateTimeOffset> Load(CancellationToken _)
        {
            loads++;
            return Task.FromResult(DateTimeOffset.UnixEpoch);
        }

        await cache.GetAsync(Load, Token);
        await cache.GetAsync(Load, Token);
        Assert.Equal(1, loads);

        await host.SeedAsync(db =>
        {
            db.Libraries.Add(new Library { Name = "Scanned", RootPath = "scanned", CreatedAt = Seed.Time });
            return Task.CompletedTask;
        });
        await cache.GetAsync(Load, Token);
        Assert.Equal(2, loads);

        await host.SeedAsync(async db =>
        {
            var library = await db.Libraries.FirstAsync(Token);
            db.LibraryScans.Add(new LibraryScan { LibraryId = library.Id, StartedAt = Seed.Time, CompletedAt = Seed.Time });
        });
        await cache.GetAsync(Load, Token);
        await cache.GetAsync(Load, Token);
        Assert.Equal(3, loads);
    }

    [Fact]
    public async Task Cached_feed_summaries_follow_catalogue_and_progress_writes()
    {
        await using var host = await StartAsync();
        await host.SeedAsync(db =>
        {
            db.Users.Add(new User { UserName = "reader", PasswordHash = "x", CreatedAt = Seed.Time });
            return Task.CompletedTask;
        });
        host.Access.UserId = 1;
        var version = host.Services.GetRequiredService<CatalogueVersion>();
        using var before = await GetAsync(host, "/opds/v2/libraries/1");
        using var unreadBefore = await GetAsync(host, "/opds/v2/libraries/1?status=unread");
        var catalogue = version.Catalogue;

        await host.SeedAsync(async db =>
        {
            var first = await db.Publications.OrderBy(p => p.Id).FirstAsync(Token);
            db.ReadingProgress.Add(new ReadingProgress { UserId = 1, PublicationId = first.Id, Progression = 0.5, Modified = Seed.Time, UpdatedAt = Seed.Time });
        });
        using var afterProgress = await GetAsync(host, "/opds/v2/libraries/1");
        using var unreadAfter = await GetAsync(host, "/opds/v2/libraries/1?status=unread");

        Assert.Equal(catalogue, version.Catalogue);
        Assert.Equal(Count(before), Count(afterProgress));
        Assert.Equal(1, Advertised(Groups(afterProgress)["Read status"], "Reading"));
        Assert.Equal(Count(unreadBefore) - 1, Count(unreadAfter));

        await host.SeedAsync(async db =>
        {
            var first = await db.LibraryFiles.Where(f => f.LibraryId == 1 && !f.IsMissing).MinAsync(f => f.PublicationId, Token);
            await foreach (var file in db.LibraryFiles.Where(f => f.PublicationId == first && f.LibraryId == 1).AsAsyncEnumerable())
            {
                file.IsMissing = true;
            }
        });
        using var afterRemoval = await GetAsync(host, "/opds/v2/libraries/1");

        Assert.True(version.Catalogue > catalogue);
        Assert.Equal(Count(before) - 1, Count(afterRemoval));
        Assert.Equal(Count(afterRemoval), Advertised(Groups(afterRemoval)["Format"], "All"));
    }

    [Fact]
    public async Task Without_a_user_everything_is_unread()
    {
        await using var host = await StartAsync();

        using var unread = await GetAsync(host, "/opds/v2/libraries/1?status=unread");
        using var reading = await GetAsync(host, "/opds/v2/libraries/1?status=reading");
        var status = Groups(unread)["Read status"];

        Assert.Equal(Advertised(status, "All"), Count(unread));
        Assert.Equal(0, Count(reading));
        Assert.Equal(0, Advertised(status, "Reading"));
        Assert.Equal(0, Advertised(status, "Read"));
    }

    [Fact]
    public async Task Series_feeds_offer_series_order_and_no_series_facet()
    {
        await using var host = await StartAsync();

        using var feed = await GetAsync(host, "/opds/v2/series/1");
        using var byTitle = await GetAsync(host, "/opds/v2/series/1?sort=title");
        var groups = Groups(feed);

        Assert.DoesNotContain("Series", groups.Keys);
        Assert.Equal("Series order", Assert.Single(groups["Sort by"], l => l.Self).Title);
        Assert.Equal(Publications(feed).Order(StringComparer.Ordinal), Publications(byTitle));
        await AssertProblemAsync(host, "/opds/v2/libraries/1?sort=position");
        await AssertProblemAsync(host, "/opds/v2/libraries/1?sort=relevance");
    }

    [Fact]
    public async Task Unknown_active_values_are_still_marked()
    {
        await using var host = await StartAsync();

        using var feed = await GetAsync(host, "/opds/v2/libraries/1?format=application%2Fx-unknown&series=999");
        var groups = Groups(feed);

        Assert.Equal(0, Count(feed));
        var format = Assert.Single(groups["Format"], l => l.Self);
        Assert.Equal("application/x-unknown", format.Title);
        Assert.Equal(0, format.Count);
        Assert.Equal("999", Assert.Single(groups["Series"], l => l.Self).Title);
    }

    [Theory]
    [InlineData("format=epub")]
    [InlineData("format=")]
    [InlineData("series=0")]
    [InlineData("series=abc")]
    [InlineData("status=finished")]
    [InlineData("status=Unread")]
    [InlineData("sort=newest")]
    [InlineData("language=en&language=fr")]
    public async Task Invalid_parameters_are_rejected(string query)
    {
        await using var host = await StartAsync();

        await AssertProblemAsync(host, "/opds/v2/libraries/1?" + query);
    }

    [Fact]
    public async Task Recent_feed_lists_newest_first_and_feeds_the_root_group()
    {
        await using var host = await OpdsTestHost.StartAsync(pageSize: 4);
        await host.SeedAsync(db =>
        {
            var library = Seed.Library(db, "Fiction", host.Directory.Combine("fiction"));
            for (var i = 1; i <= 12; i++)
            {
                Seed.Book(db, library, $"Book {i:D2}", i).Added = Seed.Time.AddDays(i);
            }

            return Task.CompletedTask;
        });

        var titles = new List<string>();
        string? next = "/opds/v2/recent";
        while (next is not null)
        {
            using var page = await GetAsync(host, next);
            titles.AddRange(Publications(page));
            next = Link(page, "next");
        }

        using var root = await GetAsync(host, "/opds/v2");
        var group = Assert.Single(root.RootElement.GetProperty("groups").EnumerateArray());

        Assert.Equal(Enumerable.Range(1, 12).Reverse().Select(i => $"Book {i:D2}"), titles);
        Assert.Equal("Recently added", group.GetProperty("metadata").GetProperty("title").GetString());
        Assert.Equal(12, group.GetProperty("metadata").GetProperty("numberOfItems").GetInt32());
        Assert.Equal("http://localhost/opds/v2/recent", group.GetProperty("links")[0].GetProperty("href").GetString());
        Assert.Equal(titles.Take(10), group.GetProperty("publications").EnumerateArray().Select(p => p.GetProperty("metadata").GetProperty("title").GetString()));
    }

    [Fact]
    public async Task Root_has_no_groups_when_nothing_is_visible()
    {
        await using var host = await StartAsync();
        host.Access.LibraryIds = new HashSet<int>();

        using var root = await GetAsync(host, "/opds/v2");

        Assert.False(root.RootElement.TryGetProperty("groups", out _));
    }

    [Fact]
    public async Task Facets_and_search_stay_fast_on_a_large_library()
    {
        await using var host = await OpdsTestHost.StartAsync();
        await SeedBooksAsync(host, 10_000, index: true);
        await host.SeedAsync(async db =>
        {
            await db.Database.ExecuteSqlAsync($"UPDATE Publications SET Language = CASE Id % 3 WHEN 0 THEN 'en' WHEN 1 THEN 'fr' ELSE 'de' END", Token);
            await db.Database.ExecuteSqlAsync($"INSERT INTO LibraryFiles (LibraryId, RelativePath, MediaType, Length, LastModified, IsMissing, PublicationId) SELECT 1, 'book-' || Id || '.pdf', 'application/pdf', 1000, '2025-03-04 05:06:07+00:00', 0, Id FROM Publications WHERE Id % 4 = 0", Token);
        });
        using (await GetAsync(host, "/opds/v2/libraries/1"))
        {
        }

        var timer = Stopwatch.StartNew();
        using var all = await GetAsync(host, "/opds/v2/libraries/1");
        using var filtered = await GetAsync(host, "/opds/v2/libraries/1?language=fr&format=application%2Fpdf&sort=added");
        using var search = await GetAsync(host, "/opds/v2/search?query=book%2001");
        using var recent = await GetAsync(host, "/opds/v2/recent?language=de");
        timer.Stop();

        Assert.Equal(10_000, Count(all));
        Assert.Equal(2500, Advertised(Groups(all)["Format"], "PDF"));
        Assert.Equal(3334, Advertised(Groups(all)["Language"], Language("fr")));
        Assert.Equal(Enumerable.Range(1, 10_000).Count(i => i % 3 == 1 && i % 4 == 0), Count(filtered));
        Assert.Equal(1000, Count(search));
        Assert.True(timer.Elapsed < TimeSpan.FromSeconds(5), $"Facet queries took {timer.Elapsed}.");
    }

    private static ReadingProgress Progress(User user, int publicationId, double? progression) => new()
    {
        User = user,
        PublicationId = publicationId,
        Progression = progression,
        IsFinished = progression >= 1,
        Modified = Seed.Time,
        UpdatedAt = Seed.Time,
    };

    private static string Language(string code) => Opdsy.Server.Opds.Feeds.PublicationMapper.LanguageTitle(code);

    private static int Advertised(IReadOnlyList<FacetLink> links, string title) => links.Single(l => l.Title == title).Count;

    private static Dictionary<string, IReadOnlyList<FacetLink>> Groups(JsonDocument feed) =>
        feed.RootElement.GetProperty("facets").EnumerateArray().ToDictionary<JsonElement, string, IReadOnlyList<FacetLink>>(
            f => f.GetProperty("metadata").GetProperty("title").GetString()!,
            f => [.. f.GetProperty("links").EnumerateArray().Select(l => new FacetLink(
                l.GetProperty("href").GetString()!,
                l.GetProperty("title").GetString()!,
                l.GetProperty("properties").GetProperty("numberOfItems").GetInt32(),
                l.TryGetProperty("rel", out var rel) && rel.GetString() == "self"))]);

    private static async Task<OpdsTestHost> StartAsync(int? pageSize = null)
    {
        var host = await OpdsTestHost.StartAsync(pageSize: pageSize);
        await host.SeedAsync(db =>
        {
            var library = Seed.Library(db, "Fiction", host.Directory.Combine("fiction"));
            var other = Seed.Library(db, "Other", host.Directory.Combine("other"));
            var alpha = new Series { Name = "Alpha" };
            var beta = new Series { Name = "Beta" };
            string?[] languages = ["en", "en-GB", "fr", null, "fr"];
            for (var i = 1; i <= 20; i++)
            {
                var book = Seed.Book(db, library, $"Volume {i:D2}", i);
                book.Language = languages[i % languages.Length];
                book.Series = (i % 3) switch { 0 => alpha, 1 => beta, _ => null };
                book.SeriesPosition = i;
                book.Added = Seed.Time.AddHours(i);
                if (i % 2 == 0)
                {
                    book.Files.Add(new LibraryFile { Library = library, RelativePath = $"v{i}.pdf", MediaType = Pdf, Length = 1, LastModified = Seed.Time, IsMissing = i % 8 == 0 });
                }

                if (i % 5 == 0)
                {
                    book.Files.Add(new LibraryFile { Library = other, RelativePath = $"v{i}.cbz", MediaType = "application/vnd.comicbook+zip", Length = 1, LastModified = Seed.Time });
                }
            }

            Seed.Book(db, other, "Elsewhere", 99).Language = "de";
            return Task.CompletedTask;
        });
        return host;
    }

    private sealed record FacetLink(string Href, string Title, int Count, bool Self);
}
