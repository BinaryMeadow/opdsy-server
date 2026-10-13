using System.Net;
using System.Xml.Linq;
using Microsoft.Extensions.DependencyInjection;
using Opdsy.Server.Data;
using Opdsy.Server.Data.Entities;
using static Opdsy.Server.Opds.Tests.AtomFeedTests;

namespace Opdsy.Server.Opds.Tests;

public sealed class AtomPseTests
{
    private const string ComicZip = "application/vnd.comicbook+zip";
    private const string StreamRel = "http://vaemendis.net/opds-pse/stream";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Comic_entries_carry_a_templated_stream_link_with_the_page_count()
    {
        await using var host = await StartAsync();

        var feed = await GetXmlAsync(host, "/opds/v1.2/libraries/1");
        var stream = StreamLink(feed, "Panels");

        Assert.Equal("http://localhost/opds/v1.2/publications/1/pse/{pageNumber}?maxWidth={maxWidth}", (string?)stream.Attribute("href"));
        Assert.Equal("image/jpeg", (string?)stream.Attribute("type"));
        Assert.Equal("12", (string?)stream.Attribute(Pse + "count"));
        Assert.Null(stream.Attribute(Pse + "lastRead"));
        Assert.DoesNotContain(Entry(feed, "Words").Elements(AtomNs + "link"), l => (string?)l.Attribute("rel") == StreamRel);
        Assert.DoesNotContain(Entry(feed, "Paper").Elements(AtomNs + "link"), l => (string?)l.Attribute("rel") == StreamRel);
        Assert.DoesNotContain(Entry(feed, "Undecodable").Elements(AtomNs + "link"), l => (string?)l.Attribute("rel") == StreamRel);
        Assert.DoesNotContain(Entry(feed, "Unindexed").Elements(AtomNs + "link"), l => (string?)l.Attribute("rel") == StreamRel);
    }

    [Fact]
    public async Task Indexed_page_counts_take_precedence_over_the_declared_count()
    {
        await using var host = await StartAsync();
        await host.SeedAsync(db =>
        {
            db.PageIndexes.Add(new PageIndex
            {
                LibraryFileId = 1,
                Signature = "s",
                CreatedAt = Seed.Time,
                Pages = [.. Enumerable.Range(0, 3).Select(i => new PageEntry { Index = i, EntryName = $"{i}.png", MediaType = "image/png" })],
            });
            return Task.CompletedTask;
        });

        var entry = await GetXmlAsync(host, "/opds/v1.2/publications/1");

        Assert.Equal("3", (string?)AtomLinks(entry.Root!).Single(l => (string?)l.Attribute("rel") == StreamRel).Attribute(Pse + "count"));
    }

    [Fact]
    public async Task Last_read_comes_from_the_signed_in_users_progression()
    {
        await using var host = await StartAsync();
        await host.SeedAsync(async db =>
        {
            var reader = new User { UserName = "reader", PasswordHash = "x", CreatedAt = Seed.Time };
            var other = new User { UserName = "other", PasswordHash = "x", CreatedAt = Seed.Time };
            db.Users.AddRange(reader, other);
            await db.SaveChangesAsync(Token);
            db.ReadingProgress.Add(new ReadingProgress { UserId = reader.Id, PublicationId = 1, Progression = 0.5, Modified = Seed.Time.AddMilliseconds(1500), UpdatedAt = Seed.Time.AddDays(2) });
            db.ReadingProgress.Add(new ReadingProgress { UserId = reader.Id, PublicationId = 6, Progression = 0.1, Page = 4, Modified = Seed.Time, UpdatedAt = Seed.Time });
            db.ReadingProgress.Add(new ReadingProgress { UserId = other.Id, PublicationId = 7, Progression = 0.9, Modified = Seed.Time, UpdatedAt = Seed.Time });
        });
        host.Access.UserId = 1;

        var feed = await GetXmlAsync(host, "/opds/v1.2/libraries/1");
        var derived = StreamLink(feed, "Panels");
        var explicitPage = StreamLink(feed, "Pages");
        var someoneElse = StreamLink(feed, "Theirs");
        using var entry = await host.Client.GetAsync(new Uri("/opds/v1.2/publications/1", UriKind.Relative), Token);

        Assert.Equal("7", (string?)derived.Attribute(Pse + "lastRead"));
        Assert.Equal("2025-03-04T05:06:08Z", (string?)derived.Attribute(Pse + "lastReadDate"));
        Assert.Equal("4", (string?)explicitPage.Attribute(Pse + "lastRead"));
        Assert.Null(someoneElse.Attribute(Pse + "lastRead"));
        Assert.Equal(Seed.Time.AddDays(2), entry.Content.Headers.LastModified);
    }

    [Fact]
    public async Task Stream_pages_are_zero_based_and_served_in_a_compatible_format()
    {
        await using var host = await StartAsync();
        var pages = host.Services.GetRequiredService<FakePageSource>();
        pages.MediaType = "image/webp";

        using var first = await host.Client.GetAsync(new Uri("/opds/v1.2/publications/1/pse/0?maxWidth=350", UriKind.Relative), Token);
        using var last = await host.Client.GetAsync(new Uri("/opds/v1.2/publications/1/pse/11", UriKind.Relative), Token);
        using var beyond = await host.Client.GetAsync(new Uri("/opds/v1.2/publications/1/pse/12", UriKind.Relative), Token);
        using var negative = await host.Client.GetAsync(new Uri("/opds/v1.2/publications/1/pse/-1", UriKind.Relative), Token);
        using var unbound = await host.Client.GetAsync(new Uri("/opds/v1.2/publications/1/pse/0?maxWidth=abc", UriKind.Relative), Token);

        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.Equal("image/png", first.Content.Headers.ContentType!.MediaType);
        Assert.Equal(320, Testing.TestImages.Measure(await first.Content.ReadAsByteArrayAsync(Token)).Width);
        Assert.EndsWith("-0-w320c\"", first.Headers.ETag!.Tag, StringComparison.Ordinal);
        Assert.True(first.Headers.CacheControl is { Private: true, MaxAge.TotalSeconds: 3600 });
        Assert.Equal(HttpStatusCode.OK, last.StatusCode);
        Assert.EndsWith("-11-oc\"", last.Headers.ETag!.Tag, StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.NotFound, beyond.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, negative.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, unbound.StatusCode);

        using var conditional = new HttpRequestMessage(HttpMethod.Get, new Uri("/opds/v1.2/publications/1/pse/11", UriKind.Relative));
        conditional.Headers.IfNoneMatch.Add(last.Headers.ETag!);
        using var notModified = await host.Client.SendAsync(conditional, Token);
        Assert.Equal(HttpStatusCode.NotModified, notModified.StatusCode);
    }

    [Fact]
    public async Task Pages_that_cannot_be_made_compatible_are_refused()
    {
        await using var host = await StartAsync();
        host.Services.GetRequiredService<FakePageSource>().MediaType = "image/avif";

        using var response = await host.Client.GetAsync(new Uri("/opds/v1.2/publications/1/pse/0", UriKind.Relative), Token);

        Assert.Equal(HttpStatusCode.NotAcceptable, response.StatusCode);
    }

    [Theory]
    [InlineData("/opds/v1.2/publications/2/pse/0")]
    [InlineData("/opds/v1.2/publications/3/pse/0")]
    [InlineData("/opds/v1.2/publications/4/pse/0")]
    [InlineData("/opds/v1.2/publications/99/pse/0")]
    public async Task Publications_without_a_stream_return_404(string path)
    {
        await using var host = await StartAsync();

        using var response = await host.Client.GetAsync(new Uri(path, UriKind.Relative), Token);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Theory]
    [InlineData("/opds/v1.2/publications/8/pse/0")]
    [InlineData("/opds/v1.2/publications/8/pse/0?maxWidth=320")]
    [InlineData("/opds/v1.2/publications/8")]
    [InlineData("/opds/v1.2/libraries/2")]
    public async Task Forbidden_users_never_receive_stream_pages_or_entries(string path)
    {
        await using var host = await StartAsync();
        host.Access.LibraryIds = new HashSet<int> { 1 };

        using var forbidden = await host.Client.GetAsync(new Uri(path, UriKind.Relative), Token);
        host.Access.IsAnonymous = true;
        using var anonymous = await host.Client.GetAsync(new Uri(path, UriKind.Relative), Token);
        host.Access.IsAnonymous = false;
        var feed = await GetXmlAsync(host, "/opds/v1.2/recent");

        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);
        Assert.Equal(0, host.Services.GetRequiredService<FakePageSource>().Requests);
        Assert.DoesNotContain(feed.Root!.Elements(AtomNs + "entry"), e => e.Element(AtomNs + "title")!.Value == "Hidden");
    }

    private static XElement Entry(XDocument feed, string title) =>
        feed.Root!.Elements(AtomNs + "entry").Single(e => e.Element(AtomNs + "title")!.Value == title);

    private static XElement StreamLink(XDocument feed, string title) =>
        Entry(feed, title).Elements(AtomNs + "link").Single(l => (string?)l.Attribute("rel") == StreamRel);

    private static async Task<OpdsTestHost> StartAsync()
    {
        var host = await OpdsTestHost.StartAsync();
        await host.SeedAsync(db =>
        {
            var comics = Seed.Library(db, "Comics", host.Directory.Combine("books", "comics"));
            var secret = Seed.Library(db, "Secret", host.Directory.Combine("books", "secret"));
            Comic(db, comics, "Panels", 1, ComicZip);
            Seed.Book(db, comics, "Words", 2);
            Comic(db, comics, "Paper", 3, "application/pdf");
            Comic(db, comics, "Undecodable", 4, ComicZip, undecodable: true);
            Comic(db, comics, "Unindexed", 5, ComicZip, pages: null);
            Comic(db, comics, "Pages", 6, ComicZip);
            Comic(db, comics, "Theirs", 7, ComicZip);
            Comic(db, secret, "Hidden", 8, ComicZip);
            return Task.CompletedTask;
        });
        return host;
    }

    private static void Comic(OpdsyDbContext db, Library library, string title, int number, string mediaType, int? pages = FakePageSource.PageCount, bool undecodable = false)
    {
        var publication = Seed.Book(db, library, title, number);
        publication.NumberOfPages = pages;
        var file = publication.Files.Single();
        file.MediaType = mediaType;
        file.RelativePath = $"comic-{number}.cbz";
        file.HasUndecodablePages = undecodable;
        db.SaveChanges();
    }
}
