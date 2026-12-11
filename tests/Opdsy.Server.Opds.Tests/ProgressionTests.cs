using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Opdsy.Server.Data;
using Opdsy.Server.Data.Entities;
using Opdsy.Server.Opds.Endpoints;
using Opdsy.Server.Opds.Feeds;
using Opdsy.Server.Opds.Progress;

namespace Opdsy.Server.Opds.Tests;

public sealed class ProgressionTests
{
    private const string MediaType = "application/opds-progression+json";
    private const string Rel = "http://opds-spec.org/progression";
    private const string Registry = "https://registry.opds.io/error#";
    private const string ComicZip = "application/vnd.comicbook+zip";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(0, 1)]
    [InlineData(-0.5, 1)]
    [InlineData(0.5, 7)]
    [InlineData(0.99, 12)]
    [InlineData(1, 12)]
    [InlineData(double.NaN, 1)]
    public void Progression_maps_to_a_page(double progression, int page) =>
        Assert.Equal(page, ProgressPosition.FromProgression(progression, 12));

    [Theory]
    [InlineData("/opds/v2/publications/4/pages/0", 1)]
    [InlineData("http://example.com/opds/v2/publications/4/pages/5?x=1", 6)]
    [InlineData("https://example.com/opds/v2/publications/4/pages/11/", 12)]
    [InlineData("/opds/v2/publications/4/pages/40", 12)]
    [InlineData("chapter.xhtml#page=3", 3)]
    [InlineData("chapter.xhtml#t=10&page=9", 9)]
    public void Page_references_win_over_progression(string reference, int page) =>
        Assert.Equal(page, ProgressPosition.Page(4, 0.1, 12, [reference]));

    [Theory]
    [InlineData("/opds/v2/publications/5/pages/3")]
    [InlineData("/opds/v2/publications/4/pages/x")]
    [InlineData("#page=0")]
    [InlineData("")]
    public void Unrelated_references_fall_back_to_progression(string reference) =>
        Assert.Equal(2, ProgressPosition.Page(4, 0.1, 12, [reference]));

    [Fact]
    public void Without_a_page_count_only_references_give_a_page()
    {
        Assert.Null(ProgressPosition.Page(4, 0.5, null, []));
        Assert.Equal(3, ProgressPosition.Page(4, 0.5, 0, ["#page=3"]));
        Assert.True(ProgressPosition.IsFinished(1));
        Assert.False(ProgressPosition.IsFinished(0.999));
    }

    [Theory]
    [InlineData("2025-01-02T03:04:05Z", true)]
    [InlineData("2025-01-02t03:04:05.123456789+01:30", true)]
    [InlineData("2025-01-02 03:04:05Z", false)]
    [InlineData("2025-01-02T03:04:05", false)]
    [InlineData("2025-13-02T03:04:05Z", false)]
    [InlineData("२०२५-01-02T03:04:05Z", false)]
    public void Dates_follow_rfc_3339(string value, bool valid) =>
        Assert.Equal(valid, ProgressionValidator.TryParseDate(value, out _));

    [Theory]
    [InlineData("[]", "object")]
    [InlineData("{", "valid JSON")]
    [InlineData("""{"progression":0.5}""", "modified")]
    [InlineData("""{"modified":"yesterday","progression":0.5}""", "modified")]
    [InlineData("""{"device":{"id":"urn:uuid:1","name":"Phone"},"modified":"2025-01-02T03:04:05Z"}""", "progression")]
    [InlineData("""{"device":{"id":"urn:uuid:1","name":"Phone"},"modified":"2025-01-02T03:04:05Z","progression":1.5}""", "progression")]
    [InlineData("""{"device":{"id":"urn:uuid:1","name":"Phone"},"modified":"2025-01-02T03:04:05Z","progression":"0.5"}""", "progression")]
    [InlineData("""{"modified":"2025-01-02T03:04:05Z","progression":0.5,"device":{"id":"phone","name":"Phone"}}""", "device")]
    [InlineData("""{"modified":"2025-01-02T03:04:05Z","progression":0.5,"device":{"id":"urn:uuid:1"}}""", "device")]
    [InlineData("""{"modified":"2025-01-02T03:04:05Z","progression":0.5,"device":{"id":"urn:uuid:1","name":""}}""", "device")]
    [InlineData("""{"device":{"id":"urn:uuid:1","name":"Phone"},"modified":"2025-01-02T03:04:05Z","progression":0.5,"title":7}""", "title")]
    [InlineData("""{"device":{"id":"urn:uuid:1","name":"Phone"},"modified":"2025-01-02T03:04:05Z","progression":0.5,"references":"a"}""", "references")]
    [InlineData("""{"device":{"id":"urn:uuid:1","name":"Phone"},"modified":"2025-01-02T03:04:05Z","progression":0.5,"references":[1]}""", "references")]
    [InlineData("""{"modified":"2025-01-02T03:04:05Z","modified":"2025-01-02T03:04:05Z","progression":0.5}""", "valid JSON")]
    public void Invalid_documents_are_rejected(string json, string mentions)
    {
        var error = ProgressionValidator.TryParse(Encoding.UTF8.GetBytes(json), out var document);

        Assert.Null(document);
        Assert.Contains(mentions, error, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Valid_documents_are_compacted_and_keep_unknown_members()
    {
        var json = """
            {
              "modified": "2025-01-02T03:04:05.5+01:00",
              "progression": 0.25,
              "device": { "id": "urn:uuid:7a0b1d2c-0000-4000-8000-000000000001", "name": "Café reader" },
              "title": "Chapter 2",
              "references": ["chapter2.xhtml#page=4", "/opds/v2/publications/1/pages/3"],
              "extension": { "kept": true }
            }
            """;

        var error = ProgressionValidator.TryParse(Encoding.UTF8.GetBytes(json), out var document);

        Assert.Null(error);
        Assert.Equal(new DateTimeOffset(2025, 1, 2, 2, 4, 5, 500, TimeSpan.Zero), document!.Modified.ToUniversalTime());
        Assert.Equal(0.25, document.Progression);
        Assert.Equal(2, document.References.Count);
        var text = Encoding.UTF8.GetString(document.Json);
        Assert.DoesNotContain('\n', text);
        Assert.Contains("Café reader", text, StringComparison.Ordinal);
        Assert.Contains("\"kept\":true", text, StringComparison.Ordinal);
    }

    [Fact]
    public void Readium_comic_locators_are_normalised_to_a_page_reference()
    {
        var json = """
            {"modified":"2025-01-02T03:04:05.000Z","device":{"id":"5f0c7a1e-1111-4222-8333-944455556666","name":"Opdsy"},
             "locator":{"href":"/opds/v1.2/publications/4/pse/6?maxWidth=1080","type":"image/jpeg","locations":{"position":7,"totalProgression":0.5}}}
            """;

        var error = ProgressionValidator.TryParse(Encoding.UTF8.GetBytes(json), out var document);

        Assert.Null(error);
        Assert.Equal(0.5, document!.Progression);
        Assert.Equal(["#page=7"], document.References);
        Assert.Equal(7, ProgressPosition.Page(4, document.Progression, 12, document.References));
        using var stored = JsonDocument.Parse(document.Json);
        Assert.Equal(0.5, stored.RootElement.GetProperty("progression").GetDouble());
        Assert.Equal("#page=7", stored.RootElement.GetProperty("references")[0].GetString());
        Assert.Equal("image/jpeg", stored.RootElement.GetProperty("locator").GetProperty("type").GetString());
    }

    [Fact]
    public void Readium_epub_locators_keep_the_chapter_reference()
    {
        var json = """
            {"modified":"2025-01-02T03:04:05Z","device":{"id":"phone","name":"Opdsy"},
             "locator":{"href":"OEBPS/ch2.xhtml","type":"application/xhtml+xml","locations":{"progression":0,"totalProgression":0.25}}}
            """;

        var error = ProgressionValidator.TryParse(Encoding.UTF8.GetBytes(json), out var document);

        Assert.Null(error);
        Assert.Equal(0.25, document!.Progression);
        Assert.Equal(["OEBPS/ch2.xhtml"], document.References);
    }

    [Theory]
    [InlineData("""{"modified":"2025-01-02T03:04:05Z","device":{"id":"phone","name":"Opdsy"},"locator":{"href":"a","locations":{}}}""", "totalProgression")]
    [InlineData("""{"modified":"2025-01-02T03:04:05Z","device":{"id":"phone","name":"Opdsy"},"locator":{"href":"a","locations":{"totalProgression":2}}}""", "totalProgression")]
    [InlineData("""{"modified":"2025-01-02T03:04:05Z","device":{"id":"","name":"Opdsy"},"locator":{"href":"a","locations":{"totalProgression":0.1}}}""", "device")]
    public void Invalid_readium_locators_are_rejected(string json, string mentions)
    {
        var error = ProgressionValidator.TryParse(Encoding.UTF8.GetBytes(json), out var document);

        Assert.Null(document);
        Assert.Contains(mentions, error, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData(MediaType, true)]
    [InlineData("application/json; charset=utf-8", true)]
    [InlineData("application/opds-progression+json; charset=UTF-8", true)]
    [InlineData("application/json; charset=latin1", false)]
    [InlineData("text/plain", false)]
    [InlineData(null, false)]
    public void Content_types_are_checked(string? contentType, bool accepted) =>
        Assert.Equal(accepted, ProgressionHandlers.IsAcceptedContentType(contentType));

    [Fact]
    public async Task Get_without_progress_returns_an_empty_body()
    {
        await using var host = await StartAsync();

        using var response = await host.Client.GetAsync(Url(1), Token);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Empty(await response.Content.ReadAsByteArrayAsync(Token));
        Assert.Contains("no-cache", response.Headers.CacheControl?.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Put_creates_then_updates_and_get_returns_the_stored_document()
    {
        await using var host = await StartAsync();

        using var created = await PutAsync(host, 1, Document("2025-01-02T03:04:05Z", 0.5));
        using var updated = await PutAsync(host, 1, Document("2025-01-02T03:05:05Z", 0.75));
        using var read = await host.Client.GetAsync(Url(1), Token);
        var body = await read.Content.ReadAsStringAsync(Token);

        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        Assert.Equal(HttpStatusCode.OK, updated.StatusCode);
        Assert.Equal(MediaType, updated.Content.Headers.ContentType?.MediaType);
        Assert.Equal(HttpStatusCode.OK, read.StatusCode);
        Assert.Equal(MediaType, read.Content.Headers.ContentType?.MediaType);
        using var document = JsonDocument.Parse(body);
        Assert.Equal(0.75, document.RootElement.GetProperty("progression").GetDouble());
        var stored = await StoredAsync(host, 1);
        Assert.Equal(10, stored.Page);
        Assert.False(stored.IsFinished);

        using var conditional = new HttpRequestMessage(HttpMethod.Get, Url(1));
        conditional.Headers.TryAddWithoutValidation("If-None-Match", read.Headers.ETag!.ToString());
        using var notModified = await host.Client.SendAsync(conditional, Token);
        Assert.Equal(HttpStatusCode.NotModified, notModified.StatusCode);
    }

    [Fact]
    public async Task Older_writes_are_rejected_and_equal_timestamps_are_accepted()
    {
        await using var host = await StartAsync();
        using var first = await PutAsync(host, 1, Document("2025-01-02T03:04:05Z", 0.5));

        using var stale = await PutAsync(host, 1, Document("2025-01-02T04:04:04+01:00", 0.9));
        var afterStale = await StoredAsync(host, 1);
        using var equal = await PutAsync(host, 1, Document("2025-01-02T03:04:05Z", 0.6));

        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
        Assert.Equal(Registry + "progression-date", await TypeAsync(stale));
        Assert.Equal(0.5, afterStale.Progression);
        Assert.Equal(HttpStatusCode.OK, equal.StatusCode);
        Assert.Equal(0.6, (await StoredAsync(host, 1)).Progression);
    }

    [Fact]
    public async Task Finished_books_are_flagged_and_leave_continue_reading()
    {
        await using var host = await StartAsync();

        using var reading = await PutAsync(host, 1, Document("2025-01-02T03:04:05Z", 0.4));
        using var feed = await PaginationTests.GetAsync(host, "/opds/v2/reading");
        using var root = await PaginationTests.GetAsync(host, "/opds/v2");
        var group = ContinueReading(root);
        using var finished = await PutAsync(host, 1, Document("2025-01-02T03:05:05Z", 1));
        using var after = await PaginationTests.GetAsync(host, "/opds/v2");

        Assert.Equal(["Panels"], PaginationTests.Publications(feed));
        Assert.Equal("Continue reading", feed.RootElement.GetProperty("metadata").GetProperty("title").GetString());
        Assert.DoesNotContain(feed.RootElement.GetProperty("facets").EnumerateArray(), f => f.GetProperty("metadata").GetProperty("title").GetString() == "Read status");
        var continueReading = Assert.NotNull(group);
        Assert.Equal(1, continueReading.GetProperty("metadata").GetProperty("numberOfItems").GetInt32());
        Assert.Equal("http://localhost/opds/v2/reading", continueReading.GetProperty("links")[0].GetProperty("href").GetString());
        Assert.Equal("Panels", continueReading.GetProperty("publications")[0].GetProperty("metadata").GetProperty("title").GetString());
        Assert.True((await StoredAsync(host, 1)).IsFinished);
        Assert.Equal(FakePageSource.PageCount, (await StoredAsync(host, 1)).Page);
        Assert.Null(ContinueReading(after));
    }

    [Fact]
    public async Task Finished_feed_lists_finished_books_until_their_progress_is_cleared()
    {
        await using var host = await StartAsync();

        using var reading = await PutAsync(host, 1, Document("2025-01-02T03:04:05Z", 0.4));
        using var before = await PaginationTests.GetAsync(host, "/opds/v2/finished");
        using var finished = await PutAsync(host, 1, Document("2025-01-02T03:05:05Z", 1));
        using var feed = await PaginationTests.GetAsync(host, "/opds/v2/finished");
        using var cleared = await host.Client.DeleteAsync(new Uri("/opds/v2/publications/1/progression", UriKind.Relative), Token);
        using var after = await PaginationTests.GetAsync(host, "/opds/v2/finished");

        Assert.Empty(PaginationTests.Publications(before));
        Assert.Equal(["Panels"], PaginationTests.Publications(feed));
        Assert.Equal("Finished", feed.RootElement.GetProperty("metadata").GetProperty("title").GetString());
        Assert.Equal(HttpStatusCode.NoContent, cleared.StatusCode);
        Assert.Empty(PaginationTests.Publications(after));
    }

    [Fact]
    public async Task Continue_reading_lists_the_most_recent_first_and_is_bounded()
    {
        await using var host = await StartAsync(extraBooks: ContinueReadingGroup.Size + 2);
        var ids = await host.Services.CreateAsyncScope().ServiceProvider.GetRequiredService<OpdsyDbContext>()
            .Publications.Where(p => p.Title.StartsWith("Extra")).OrderBy(p => p.Id).Select(p => p.Id).ToListAsync(Token);
        var time = new DateTimeOffset(2025, 1, 1, 0, 0, 0, TimeSpan.Zero);
        foreach (var (id, index) in ids.Select((id, index) => (id, index)))
        {
            using var response = await PutAsync(host, id, Document(time.AddMinutes(index).ToString("O", CultureInfo.InvariantCulture), 0.2));
            Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        }

        using var root = await PaginationTests.GetAsync(host, "/opds/v2");
        using var feed = await PaginationTests.GetAsync(host, "/opds/v2/reading");
        var group = ContinueReading(root)!.Value;
        var titles = group.GetProperty("publications").EnumerateArray().Select(p => p.GetProperty("metadata").GetProperty("title").GetString()).ToList();

        Assert.Equal(ids.Count, group.GetProperty("metadata").GetProperty("numberOfItems").GetInt32());
        Assert.Equal(ids.Count, feed.RootElement.GetProperty("metadata").GetProperty("numberOfItems").GetInt32());
        Assert.Equal(ContinueReadingGroup.Size, titles.Count);
        Assert.Equal($"Extra {ids.Count:D2}", titles[0]);
        Assert.Equal($"Extra {ids.Count:D2}", PaginationTests.Publications(feed)[0]);
    }

    [Fact]
    public async Task Invalid_bodies_return_problem_details()
    {
        await using var host = await StartAsync();

        using var invalid = await PutAsync(host, 1, """{"modified":"2025-01-02T03:04:05Z"}""");
        using var future = await PutAsync(host, 1, Document(DateTimeOffset.UtcNow.AddHours(1).ToString("O", CultureInfo.InvariantCulture), 0.5));
        using var nearFuture = await PutAsync(host, 1, Document(DateTimeOffset.UtcNow.AddMinutes(1).ToString("O", CultureInfo.InvariantCulture), 0.5));
        using var large = await PutAsync(host, 1, Document("2025-01-02T03:04:05Z", 0.5, new string('x', ProgressionValidator.MaximumBytes)));
        using var wrongType = await PutAsync(host, 1, Document("2025-01-02T03:04:05Z", 0.5), "text/plain");

        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        Assert.Equal("application/problem+json", invalid.Content.Headers.ContentType?.MediaType);
        Assert.Equal(Registry + "progression-invalid-payload", await TypeAsync(invalid));
        Assert.Equal(HttpStatusCode.BadRequest, future.StatusCode);
        Assert.Equal(Registry + "progression-invalid-payload", await TypeAsync(future));
        Assert.Equal(HttpStatusCode.Created, nearFuture.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, large.StatusCode);
        Assert.Equal(HttpStatusCode.UnsupportedMediaType, wrongType.StatusCode);
    }

    [Fact]
    public async Task Access_is_limited_to_the_user_and_their_libraries()
    {
        await using var host = await StartAsync();
        using var mine = await PutAsync(host, 1, Document("2025-01-02T03:04:05Z", 0.5));
        var comics = await host.Services.CreateAsyncScope().ServiceProvider.GetRequiredService<OpdsyDbContext>()
            .Libraries.Where(l => l.Name == "Comics").Select(l => l.Id).SingleAsync(Token);
        host.Access.LibraryIds = new HashSet<int> { comics };

        using var hidden = await PutAsync(host, 4, Document("2025-01-02T03:04:05Z", 0.5));
        using var hiddenGet = await host.Client.GetAsync(Url(4), Token);
        using var missing = await host.Client.GetAsync(Url(999), Token);
        host.Access.UserId = 2;
        using var other = await host.Client.GetAsync(Url(1), Token);
        host.Access.UserId = null;
        host.Access.IsAnonymous = true;
        using var anonymous = await PutAsync(host, 1, Document("2025-01-02T03:04:05Z", 0.5));
        using var anonymousFeed = await host.Client.GetAsync(new Uri("/opds/v2/reading", UriKind.Relative), Token);
        using var root = await PaginationTests.GetAsync(host, "/opds/v2");

        Assert.Equal(HttpStatusCode.Forbidden, hidden.StatusCode);
        Assert.Equal(Registry + "progression-incorrect-user", await TypeAsync(hidden));
        Assert.Equal(HttpStatusCode.Forbidden, hiddenGet.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        Assert.Equal(HttpStatusCode.OK, other.StatusCode);
        Assert.Empty(await other.Content.ReadAsByteArrayAsync(Token));
        Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, anonymousFeed.StatusCode);
        Assert.Null(ContinueReading(root));
    }

    [Fact]
    public async Task Concurrent_writes_keep_the_newest_document()
    {
        await using var host = await StartAsync();
        var time = new DateTimeOffset(2025, 1, 1, 0, 0, 0, TimeSpan.Zero);

        var responses = await Task.WhenAll(Enumerable.Range(0, 20).Select(i =>
            PutAsync(host, 1, Document(time.AddSeconds(i).ToString("O", CultureInfo.InvariantCulture), i / 100d))));
        var stored = await StoredAsync(host, 1);
        foreach (var response in responses)
        {
            response.Dispose();
        }

        Assert.Single(responses, r => r.StatusCode == HttpStatusCode.Created);
        Assert.All(responses, r => Assert.Contains(r.StatusCode, new[] { HttpStatusCode.Created, HttpStatusCode.OK, HttpStatusCode.Conflict }));
        Assert.Equal(0.19, stored.Progression);
        Assert.Equal(time.AddSeconds(19), stored.Modified);
        Assert.Contains("0.19", stored.Document, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Read_status_counts_follow_stored_progress()
    {
        await using var host = await StartAsync();
        using var a = await PutAsync(host, 1, Document("2025-01-02T03:04:05Z", 1));
        using var b = await PutAsync(host, 2, Document("2025-01-02T03:04:05Z", 0.3));
        using var c = await PutAsync(host, 3, Document("2025-01-02T03:04:05Z", 0));

        using var feed = await PaginationTests.GetAsync(host, "/opds/v2/libraries/1");
        var status = feed.RootElement.GetProperty("facets").EnumerateArray()
            .Single(f => f.GetProperty("metadata").GetProperty("title").GetString() == "Read status")
            .GetProperty("links").EnumerateArray()
            .ToDictionary(l => l.GetProperty("title").GetString()!, l => l.GetProperty("properties").GetProperty("numberOfItems").GetInt32());
        var db = host.Services.CreateAsyncScope().ServiceProvider.GetRequiredService<OpdsyDbContext>();
        var library = await db.Publications.Where(p => p.Files.Any(f => f.LibraryId == 1 && !f.IsMissing)).Select(p => p.Id).ToListAsync(Token);
        var progress = await db.ReadingProgress.Where(r => r.UserId == 1 && library.Contains(r.PublicationId)).ToListAsync(Token);

        Assert.Equal(progress.Count(r => r.IsFinished), status["Read"]);
        Assert.Equal(progress.Count(r => !r.IsFinished), status["Reading"]);
        Assert.Equal(library.Count - progress.Count, status["Unread"]);
        Assert.Equal(1, status["Read"]);
        Assert.Equal(2, status["Reading"]);
    }

    [Fact]
    public async Task Every_publication_links_progression_and_samples_never_record_it()
    {
        await using var host = await StartAsync();

        using var feed = await PaginationTests.GetAsync(host, "/opds/v2/libraries/1");
        using var publication = await PaginationTests.GetAsync(host, "/opds/v2/publications/1");
        using var sample = await host.Client.GetAsync(new Uri("/opds/v2/publications/1/divina/sample", UriKind.Relative), Token);
        using var page = await host.Client.GetAsync(new Uri("/opds/v2/publications/1/pages/2", UriKind.Relative), Token);
        var db = host.Services.CreateAsyncScope().ServiceProvider.GetRequiredService<OpdsyDbContext>();

        var publications = feed.RootElement.GetProperty("publications").EnumerateArray().Append(publication.RootElement).ToList();
        Assert.NotEmpty(publications);
        foreach (var item in publications)
        {
            var link = item.GetProperty("links").EnumerateArray().Single(l => l.GetProperty("rel").GetString() == Rel);
            Assert.Equal(MediaType, link.GetProperty("type").GetString());
            var authenticate = link.GetProperty("properties").GetProperty("authenticate");
            Assert.Equal("http://localhost/opds/auth", authenticate.GetProperty("href").GetString());
            Assert.Equal("application/opds-authentication+json", authenticate.GetProperty("type").GetString());
        }

        Assert.Equal(HttpStatusCode.OK, sample.StatusCode);
        Assert.Equal(HttpStatusCode.OK, page.StatusCode);
        Assert.False(await db.ReadingProgress.AnyAsync(Token));
    }

    private static JsonElement? ContinueReading(JsonDocument root) =>
        root.RootElement.TryGetProperty("groups", out var groups)
            ? groups.EnumerateArray().Where(g => g.GetProperty("metadata").GetProperty("title").GetString() == "Continue reading").Cast<JsonElement?>().FirstOrDefault()
            : null;

    private static Uri Url(int id) => new($"/opds/v2/publications/{id}/progression", UriKind.Relative);

    private static string Document(string modified, double progression, string? title = null) =>
        JsonSerializer.Serialize(new Dictionary<string, object?>
        {
            ["modified"] = modified,
            ["progression"] = progression,
            ["device"] = new Dictionary<string, string> { ["id"] = "urn:uuid:7a0b1d2c-0000-4000-8000-000000000001", ["name"] = "Test reader" },
            ["title"] = title,
        }.Where(p => p.Value is not null).ToDictionary());

    private static async Task<HttpResponseMessage> PutAsync(OpdsTestHost host, int id, string body, string contentType = MediaType)
    {
        using var request = new HttpRequestMessage(HttpMethod.Put, Url(id));
        request.Content = new StringContent(body, Encoding.UTF8);
        request.Content.Headers.Remove("Content-Type");
        request.Content.Headers.TryAddWithoutValidation("Content-Type", contentType);
        return await host.Client.SendAsync(request, Token);
    }

    private static async Task<string?> TypeAsync(HttpResponseMessage response)
    {
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Token));
        return document.RootElement.GetProperty("type").GetString();
    }

    private static async Task<ReadingProgress> StoredAsync(OpdsTestHost host, int id)
    {
        await using var scope = host.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<OpdsyDbContext>().ReadingProgress.AsNoTracking()
            .SingleAsync(r => r.UserId == 1 && r.PublicationId == id, Token);
    }

    private static async Task<OpdsTestHost> StartAsync(int extraBooks = 0)
    {
        var host = await OpdsTestHost.StartAsync();
        await host.SeedAsync(async db =>
        {
            db.Users.AddRange(
                new User { UserName = "reader", PasswordHash = "x", CreatedAt = Seed.Time },
                new User { UserName = "other", PasswordHash = "x", CreatedAt = Seed.Time });
            var comics = Seed.Library(db, "Comics", host.Directory.Combine("books", "comics"));
            var secret = Seed.Library(db, "Secret", host.Directory.Combine("books", "secret"));
            Comic(db, comics, "Panels", 1);
            Seed.Book(db, comics, "Words", 2);
            Seed.Book(db, comics, "Prose", 3);
            Comic(db, secret, "Hidden", 4);
            for (var i = 1; i <= extraBooks; i++)
            {
                Seed.Book(db, comics, $"Extra {i:D2}", 10 + i);
            }

            await db.SaveChangesAsync(Token);
        });
        host.Access.UserId = 1;
        return host;
    }

    private static void Comic(OpdsyDbContext db, Library library, string title, int number)
    {
        var publication = Seed.Book(db, library, title, number);
        publication.NumberOfPages = FakePageSource.PageCount;
        var file = publication.Files.Single();
        file.MediaType = ComicZip;
        file.RelativePath = $"{title.ToLowerInvariant()}.cbz";
    }
}
