using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Opdsy.Server.Admin.OnlineMetadata;
using Opdsy.Server.Metadata.Online;
using Opdsy.Server.Testing;

namespace Opdsy.Server.Host.Tests;

public sealed class OnlineMetadataEndpointTests
{
    private const string Admin = "admin";
    private const string AdminPassword = "correct horse battery";
    private const string GoogleKey = "google-secret-key-1234";

    private static readonly string[] PublisherField = ["publisher"];
    private static readonly string[] RatingField = ["rating"];
    private static readonly string[] OpenLibraryOnly = ["openlibrary"];
    private static readonly string[] GoogleOnly = ["googlebooks"];
    private static readonly string[] GooglePriority = ["googlebooks", "hardcover"];
    private static readonly string[] RepeatedPriority = ["hardcover", "hardcover"];
    private static readonly string[] IsbnField = ["isbn"];
    private static readonly string[] TitleField = ["title"];
    private static readonly string[] TagsField = ["tags"];
    private static readonly string[] ApplyFields = ["description", "publisher", "tags"];
    private static readonly int[] UnknownPublication = [99999];

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Online_metadata_is_off_by_default_and_makes_no_requests()
    {
        using var books = new TestDirectory("opdsy-online-");
        using var fake = Fake();
        await using var factory = CreateServer(books, fake);
        using var admin = factory.CreateClient(Admin, AdminPassword);
        var (hobbit, _) = await WaitForPublicationsAsync(admin);

        using var settings = await JsonAsync(await admin.GetAsync(Path("/api/admin/metadata/settings"), Token));
        using var search = await admin.PostAsJsonAsync(Path($"/api/admin/publications/{Id(hobbit)}/metadata/search"), new { }, Token);
        using var job = await admin.PostAsJsonAsync(Path("/api/admin/metadata/jobs"), new { publicationIds = new[] { hobbit }, mode = "fillEmpty" }, Token);
        using var test = await JsonAsync(await admin.PostAsync(Path("/api/admin/metadata/providers/openlibrary/test"), null, Token));

        Assert.False(settings.RootElement.GetProperty("enabled").GetBoolean());
        Assert.False(settings.RootElement.GetProperty("autoFillEnabled").GetBoolean());
        Assert.True(settings.RootElement.GetProperty("checkNewEnabled").GetBoolean());
        Assert.True(settings.RootElement.GetProperty("fastScanEnabled").GetBoolean());
        Assert.Equal(6, settings.RootElement.GetProperty("providers").GetArrayLength());
        Assert.All(settings.RootElement.GetProperty("providers").EnumerateArray(), p => Assert.False(p.GetProperty("enabled").GetBoolean()));
        Assert.Equal(HttpStatusCode.Conflict, search.StatusCode);
        Assert.Equal("application/problem+json", search.Content.Headers.ContentType?.MediaType);
        Assert.Equal(HttpStatusCode.Conflict, job.StatusCode);
        Assert.Equal("disabled", test.RootElement.GetProperty("status").GetString());
        Assert.Empty(fake.Requests);
    }

    [Fact]
    public async Task Api_keys_are_write_only_and_masked()
    {
        using var books = new TestDirectory("opdsy-online-");
        using var fake = Fake();
        await using var factory = CreateServer(books, fake);
        using var admin = factory.CreateClient(Admin, AdminPassword);
        await WaitForPublicationsAsync(admin);

        using var put = await admin.PutAsJsonAsync(Path("/api/admin/metadata/settings"), new
        {
            enabled = true,
            autoFillThreshold = 0.9,
            providers = new Dictionary<string, object> { ["googlebooks"] = new { enabled = true, apiKey = GoogleKey } },
            preferences = new Dictionary<string, string[]> { ["description"] = ["openlibrary"] },
            priority = GooglePriority,
        }, Token);
        var putText = await put.Content.ReadAsStringAsync(Token);
        var getText = await admin.GetStringAsync(Path("/api/admin/metadata/settings"), Token);
        using var badThreshold = await admin.PutAsJsonAsync(Path("/api/admin/metadata/settings"), new { autoFillThreshold = 2 }, Token);
        using var badProvider = await admin.PutAsJsonAsync(Path("/api/admin/metadata/settings"), new { providers = new Dictionary<string, object> { ["scraper"] = new { enabled = true } } }, Token);
        using var badPreference = await admin.PutAsJsonAsync(Path("/api/admin/metadata/settings"), new { preferences = new Dictionary<string, string[]> { ["isbn"] = ["openlibrary"] } }, Token);
        using var badPriority = await admin.PutAsJsonAsync(Path("/api/admin/metadata/settings"), new { priority = RepeatedPriority }, Token);
        using var keyless = await admin.PutAsJsonAsync(Path("/api/admin/metadata/settings"), new { providers = new Dictionary<string, object> { ["openlibrary"] = new { apiKey = "nope-nope-nope" } } }, Token);

        Assert.Equal(HttpStatusCode.OK, put.StatusCode);
        Assert.DoesNotContain(GoogleKey, putText, StringComparison.Ordinal);
        Assert.DoesNotContain(GoogleKey, getText, StringComparison.Ordinal);
        using var view = JsonDocument.Parse(getText);
        var google = view.RootElement.GetProperty("providers").EnumerateArray().Single(p => p.GetProperty("id").GetString() == "googlebooks");
        Assert.True(google.GetProperty("apiKeySet").GetBoolean());
        Assert.Equal("****1234", google.GetProperty("apiKeyHint").GetString());
        Assert.Equal("settings", google.GetProperty("apiKeySource").GetString());
        Assert.Equal(0.9, view.RootElement.GetProperty("autoFillThreshold").GetDouble());
        Assert.Equal("openlibrary", view.RootElement.GetProperty("preferences").GetProperty("description")[0].GetString());
        Assert.Equal("googlebooks", view.RootElement.GetProperty("preferences").GetProperty("title")[0].GetString());
        Assert.True(view.RootElement.GetProperty("priorityCustomised").GetBoolean());
        Assert.Equal(["googlebooks", "hardcover", "openlibrary"], view.RootElement.GetProperty("priority").EnumerateArray().Take(3).Select(p => p.GetString()));
        Assert.Equal("googlebooks", view.RootElement.GetProperty("providers")[0].GetProperty("id").GetString());
        Assert.Equal(HttpStatusCode.BadRequest, badPriority.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, badThreshold.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, badProvider.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, badPreference.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, keyless.StatusCode);

        var audit = await admin.GetStringAsync(Path("/api/admin/audit"), Token);
        Assert.Contains("metadata.settings-changed", audit, StringComparison.Ordinal);
        Assert.DoesNotContain(GoogleKey, audit, StringComparison.Ordinal);
        Assert.DoesNotContain(factory.LogEvents, e => e.RenderMessage(CultureInfo.InvariantCulture).Contains(GoogleKey, StringComparison.Ordinal));

        using (var cleared = await admin.PutAsJsonAsync(Path("/api/admin/metadata/settings"), new { providers = new Dictionary<string, object> { ["googlebooks"] = new { apiKey = "" } } }, Token))
        {
            using var body = await JsonAsync(cleared);
            Assert.False(body.RootElement.GetProperty("providers").EnumerateArray().Single(p => p.GetProperty("id").GetString() == "googlebooks").GetProperty("apiKeySet").GetBoolean());
        }
    }

    [Fact]
    public async Task Configured_api_keys_take_precedence_and_are_masked()
    {
        using var books = new TestDirectory("opdsy-online-");
        using var fake = Fake();
        await using var factory = CreateServer(books, fake, new Dictionary<string, string?> { ["Opdsy:Metadata:Providers:ComicVine:ApiKey"] = "configured-comicvine-key" });
        using var admin = factory.CreateClient(Admin, AdminPassword);
        await WaitForPublicationsAsync(admin);

        var text = await admin.GetStringAsync(Path("/api/admin/metadata/settings"), Token);

        Assert.DoesNotContain("configured-comicvine-key", text, StringComparison.Ordinal);
        using var view = JsonDocument.Parse(text);
        var comicvine = view.RootElement.GetProperty("providers").EnumerateArray().Single(p => p.GetProperty("id").GetString() == "comicvine");
        Assert.True(comicvine.GetProperty("apiKeySet").GetBoolean());
        Assert.Equal("configuration", comicvine.GetProperty("apiKeySource").GetString());
    }

    [Fact]
    public async Task Administrators_search_apply_lock_and_roll_back_candidates()
    {
        using var books = new TestDirectory("opdsy-online-");
        using var fake = Fake();
        await using var factory = CreateServer(books, fake);
        using var admin = factory.CreateClient(Admin, AdminPassword);
        var (hobbit, _) = await WaitForPublicationsAsync(admin);
        await EnableAsync(admin, "openlibrary", "googlebooks");
        var path = $"/api/admin/publications/{Id(hobbit)}";

        using var search = await JsonAsync(await admin.PostAsJsonAsync(Path(path + "/metadata/search"), new { }, Token));
        var candidates = search.RootElement.GetProperty("candidates").EnumerateArray().ToList();
        Assert.Equal(MetadataFixtures.HobbitIsbn13, search.RootElement.GetProperty("query").GetProperty("isbn").GetString());
        Assert.Equal(2, candidates.Count);
        Assert.All(candidates, c => Assert.True(c.GetProperty("score").GetDouble() >= 0.9));
        var openLibrary = candidates.Single(c => c.GetProperty("provider").GetString() == "openlibrary");
        Assert.Equal(1, openLibrary.GetProperty("breakdown").GetProperty("agreement").GetInt32());
        var description = openLibrary.GetProperty("fields").EnumerateArray().Single(f => f.GetProperty("field").GetString() == "description");
        Assert.True(description.GetProperty("currentEmpty").GetBoolean());
        Assert.True(description.GetProperty("changed").GetBoolean());
        Assert.All(search.RootElement.GetProperty("providers").EnumerateArray().Where(p => p.GetProperty("provider").GetString() is "comicvine" or "hardcover"),
            p => Assert.Equal("skipped", p.GetProperty("status").GetString()));

        using (var edit = await admin.PutAsJsonAsync(Path(path + "/metadata"), new { subtitle = "Manual subtitle" }, Token))
        {
            Assert.Equal(HttpStatusCode.OK, edit.StatusCode);
        }

        using (var locks = await JsonAsync(await admin.PutAsJsonAsync(Path(path + "/metadata/locks"), new { fields = PublisherField }, Token)))
        {
            Assert.Equal("publisher", locks.RootElement.GetProperty("locks")[0].GetProperty("field").GetString());
        }

        using var badLock = await admin.PutAsJsonAsync(Path(path + "/metadata/locks"), new { fields = IsbnField }, Token);
        Assert.Equal(HttpStatusCode.BadRequest, badLock.StatusCode);

        using var apply = await admin.PostAsJsonAsync(Path(path + "/metadata/apply"), new
        {
            provider = "openlibrary",
            candidateId = openLibrary.GetProperty("candidateId").GetString(),
            fields = ApplyFields,
            includeCover = true,
        }, Token);
        var applyText = await apply.Content.ReadAsStringAsync(Token);
        Assert.True(apply.StatusCode == HttpStatusCode.OK, applyText);
        using (var applied = JsonDocument.Parse(applyText))
        {
            Assert.Equal(["description", "tags", "cover"], applied.RootElement.GetProperty("applied").EnumerateArray().Select(a => a.GetString()));
            var skipped = Assert.Single(applied.RootElement.GetProperty("skipped").EnumerateArray());
            Assert.Equal("publisher", skipped.GetProperty("field").GetString());
            Assert.Equal("locked", skipped.GetProperty("reason").GetString());
            Assert.True(applied.RootElement.GetProperty("coverUpdated").GetBoolean());
        }

        using (var detail = await JsonAsync(await admin.GetAsync(Path(path), Token)))
        {
            var effective = detail.RootElement.GetProperty("metadata").GetProperty("effective");
            Assert.Contains("Bilbo", effective.GetProperty("description").GetString(), StringComparison.Ordinal);
            Assert.Equal("Manual subtitle", effective.GetProperty("subtitle").GetString());
            var match = detail.RootElement.GetProperty("match");
            Assert.Equal("openlibrary", match.GetProperty("provider").GetString());
            Assert.Equal("Open Library", match.GetProperty("providerName").GetString());
            Assert.NotEqual(JsonValueKind.Null, match.GetProperty("matchedAt").ValueKind);
        }

        using var cover = await admin.GetAsync(Path(path + "/cover"), Token);
        Assert.Equal(HttpStatusCode.OK, cover.StatusCode);

        using var history = await JsonAsync(await admin.GetAsync(Path(path + "/metadata/history"), Token));
        var edits = history.RootElement.EnumerateArray().ToList();
        Assert.Contains(edits, e => e.GetProperty("editedBy").GetString() == "admin via Open Library");
        var manual = edits.Single(e => e.GetProperty("editedBy").GetString() == Admin);
        using (var rollback = await admin.PostAsync(Path($"{path}/metadata/history/{manual.GetProperty("id").GetInt64().ToString(CultureInfo.InvariantCulture)}/rollback"), null, Token))
        {
            Assert.Equal(HttpStatusCode.OK, rollback.StatusCode);
        }

        using (var detail = await JsonAsync(await admin.GetAsync(Path(path), Token)))
        {
            var effective = detail.RootElement.GetProperty("metadata").GetProperty("effective");
            Assert.Equal(JsonValueKind.Null, effective.GetProperty("description").ValueKind);
            Assert.Equal("Manual subtitle", effective.GetProperty("subtitle").GetString());
        }

        using var unknown = await admin.PostAsJsonAsync(Path(path + "/metadata/apply"), new { provider = "openlibrary", candidateId = "OL1M", fields = TitleField }, Token);
        using var badIsbn = await admin.PostAsJsonAsync(Path(path + "/metadata/search"), new { isbn = "9780261103345" }, Token);
        using var missing = await admin.PostAsJsonAsync(Path("/api/admin/publications/99999/metadata/search"), new { }, Token);
        Assert.Equal(HttpStatusCode.Conflict, unknown.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, badIsbn.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);

        var audit = await admin.GetStringAsync(Path("/api/admin/audit"), Token);
        Assert.Contains("metadata.applied", audit, StringComparison.Ordinal);
        Assert.Contains("metadata.locks-changed", audit, StringComparison.Ordinal);
        Assert.All(fake.Requests, u => Assert.Equal(Uri.UriSchemeHttps, u.Scheme));
        Assert.DoesNotContain(fake.Requests, u => u.Host is not ("openlibrary.org" or "covers.openlibrary.org" or "www.googleapis.com"));
    }

    [Fact]
    public async Task Provider_ratings_are_compared_and_applied()
    {
        using var books = new TestDirectory("opdsy-online-");
        using var fake = Fake();
        await using var factory = CreateServer(books, fake);
        using var admin = factory.CreateClient(Admin, AdminPassword);
        var (hobbit, _) = await WaitForPublicationsAsync(admin);
        await EnableAsync(admin, "googlebooks");
        var path = $"/api/admin/publications/{Id(hobbit)}";

        using var search = await JsonAsync(await admin.PostAsJsonAsync(Path(path + "/metadata/search"), new { }, Token));
        var google = search.RootElement.GetProperty("candidates").EnumerateArray().Single();
        var rating = google.GetProperty("fields").EnumerateArray().Single(f => f.GetProperty("field").GetString() == "rating");
        Assert.True(rating.GetProperty("currentEmpty").GetBoolean());
        Assert.True(rating.GetProperty("changed").GetBoolean());

        using var apply = await admin.PostAsJsonAsync(Path(path + "/metadata/apply"), new
        {
            provider = "googlebooks",
            candidateId = google.GetProperty("candidateId").GetString(),
            fields = RatingField,
        }, Token);
        Assert.Equal(HttpStatusCode.OK, apply.StatusCode);

        using var detail = await JsonAsync(await admin.GetAsync(Path(path), Token));
        var effective = detail.RootElement.GetProperty("metadata").GetProperty("effective").GetProperty("rating");
        Assert.Equal(4.5, effective.GetProperty("value").GetDouble());
        Assert.Equal(1203, effective.GetProperty("count").GetInt32());
        Assert.Equal("Google Books", effective.GetProperty("source").GetString());
        Assert.Equal(JsonValueKind.Null, detail.RootElement.GetProperty("match").ValueKind);

        using (var off = await admin.PutAsJsonAsync(Path("/api/admin/metadata/settings"), new { fastScanEnabled = false }, Token))
        {
            using var saved = await JsonAsync(off);
            Assert.False(saved.RootElement.GetProperty("fastScanEnabled").GetBoolean());
        }
    }

    [Fact]
    public async Task Fast_searches_skip_busy_sources_unless_nothing_else_answers()
    {
        using var books = new TestDirectory("opdsy-online-");
        using var fake = Fake();
        await using var factory = CreateServer(books, fake, interval: TimeSpan.FromSeconds(1));
        using var admin = factory.CreateClient(Admin, AdminPassword);
        await WaitForPublicationsAsync(admin);
        await EnableAsync(admin, "openlibrary", "googlebooks");
        var client = factory.Services.GetRequiredService<OnlineMetadataClient>();
        var fast = new MetadataSearchOptions(SkipBusy: true);
        var hobbit = new MetadataQuery { Isbn = MetadataFixtures.HobbitIsbn13, Title = "The Hobbit", Authors = ["J.R.R. Tolkien"] };

        await client.SearchAsync(new MetadataQuery { Isbn = "9780141439518" }, GoogleOnly, Token);
        var skipped = await client.SearchAsync(hobbit, null, Token, fast);

        Assert.Equal("ok", skipped.Providers.Single(p => p.Provider == "openlibrary").Status);
        var google = skipped.Providers.Single(p => p.Provider == "googlebooks");
        Assert.Equal("skipped", google.Status);
        Assert.Contains("busy", google.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(fake.Requests, u => u.Host == "www.googleapis.com" && u.AbsoluteUri.Contains(MetadataFixtures.HobbitIsbn13, StringComparison.Ordinal));

        await client.SearchAsync(new MetadataQuery { Isbn = "9780451524935" }, GoogleOnly, Token);
        var waited = await client.SearchAsync(new MetadataQuery { Isbn = "9780743273565" }, GoogleOnly, Token, fast);

        Assert.Equal("ok", Assert.Single(waited.Providers).Status);
        Assert.Equal(1, fake.Count("9780743273565"));
    }

    [Fact]
    public async Task Repeated_searches_are_served_from_the_cache()
    {
        using var books = new TestDirectory("opdsy-online-");
        using var fake = Fake();
        await using var factory = CreateServer(books, fake);
        using var admin = factory.CreateClient(Admin, AdminPassword);
        var (hobbit, _) = await WaitForPublicationsAsync(admin);
        await EnableAsync(admin, "openlibrary");
        var path = Path($"/api/admin/publications/{Id(hobbit)}/metadata/search");

        (await admin.PostAsJsonAsync(path, new { }, Token)).Dispose();
        var first = fake.Requests.Count;
        (await admin.PostAsJsonAsync(path, new { }, Token)).Dispose();
        Assert.Equal(first, fake.Requests.Count);

        using var cleared = await JsonAsync(await admin.DeleteAsync(Path("/api/admin/metadata/cache"), Token));
        Assert.True(cleared.RootElement.GetProperty("removed").GetInt32() > 0);
        (await admin.PostAsJsonAsync(path, new { }, Token)).Dispose();
        Assert.Equal(first * 2, fake.Requests.Count);
    }

    [Fact]
    public async Task Candidate_covers_are_served_only_for_remembered_candidates()
    {
        using var books = new TestDirectory("opdsy-online-");
        using var fake = Fake();
        await using var factory = CreateServer(books, fake);
        using var admin = factory.CreateClient(Admin, AdminPassword);
        var (hobbit, _) = await WaitForPublicationsAsync(admin);
        await EnableAsync(admin, "openlibrary");
        var path = $"/api/admin/publications/{Id(hobbit)}/metadata";

        using var search = await JsonAsync(await admin.PostAsJsonAsync(Path(path + "/search"), new { }, Token));
        var candidate = search.RootElement.GetProperty("candidates").EnumerateArray()
            .First(c => c.GetProperty("values").GetProperty("coverUrl").ValueKind == JsonValueKind.String);
        var id = Uri.EscapeDataString(candidate.GetProperty("candidateId").GetString()!);

        using var cover = await admin.GetAsync(Path($"{path}/cover?provider=openlibrary&candidate={id}"), Token);
        Assert.Equal(HttpStatusCode.OK, cover.StatusCode);
        Assert.Equal("image/png", cover.Content.Headers.ContentType?.MediaType);

        using var unknown = await admin.GetAsync(Path($"{path}/cover?provider=openlibrary&candidate=unknown"), Token);
        Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);
    }

    [Fact]
    public async Task Fill_empty_jobs_only_fill_empty_unlocked_fields()
    {
        using var books = new TestDirectory("opdsy-online-");
        using var fake = Fake();
        await using var factory = CreateServer(books, fake);
        using var admin = factory.CreateClient(Admin, AdminPassword);
        var (hobbit, emma) = await WaitForPublicationsAsync(admin);
        await EnableAsync(admin, "openlibrary");
        var path = $"/api/admin/publications/{Id(hobbit)}";
        (await admin.PutAsJsonAsync(Path(path + "/metadata/locks"), new { fields = TagsField }, Token)).Dispose();

        using var tooMany = await admin.PostAsJsonAsync(Path("/api/admin/metadata/jobs"), new { publicationIds = Enumerable.Range(1, 501).ToArray() }, Token);
        using var badMode = await admin.PostAsJsonAsync(Path("/api/admin/metadata/jobs"), new { publicationIds = new[] { hobbit }, mode = "overwrite" }, Token);
        using var none = await admin.PostAsJsonAsync(Path("/api/admin/metadata/jobs"), new { publicationIds = UnknownPublication }, Token);
        Assert.Equal(HttpStatusCode.BadRequest, tooMany.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, badMode.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, none.StatusCode);

        using var queued = await admin.PostAsJsonAsync(Path("/api/admin/metadata/jobs"), new { publicationIds = new[] { hobbit, emma }, mode = "fillEmpty" }, Token);
        Assert.Equal(HttpStatusCode.Accepted, queued.StatusCode);
        var location = queued.Headers.Location!.OriginalString;
        using var job = await WaitForJobAsync(admin, location);

        Assert.Equal(2, job.RootElement.GetProperty("total").GetInt32());
        Assert.Equal(1, job.RootElement.GetProperty("applied").GetInt32());
        var items = job.RootElement.GetProperty("items").EnumerateArray().ToDictionary(i => i.GetProperty("publicationId").GetInt32());
        Assert.Equal("applied", items[hobbit].GetProperty("status").GetString());
        var fields = items[hobbit].GetProperty("fields").EnumerateArray().Select(f => f.GetString()).ToList();
        Assert.Contains("description", fields);
        Assert.Contains("publisher", fields);
        Assert.DoesNotContain("title", fields);
        Assert.DoesNotContain("authors", fields);
        Assert.DoesNotContain("language", fields);
        Assert.DoesNotContain("tags", fields);
        Assert.NotEqual("applied", items[emma].GetProperty("status").GetString());

        using var detail = await JsonAsync(await admin.GetAsync(Path(path), Token));
        var effective = detail.RootElement.GetProperty("metadata").GetProperty("effective");
        Assert.Equal("The Hobbit", effective.GetProperty("title").GetString());
        Assert.Equal("HarperCollins", effective.GetProperty("publisher").GetString());
        Assert.Empty(effective.GetProperty("subjects").EnumerateArray());

        using var list = await JsonAsync(await admin.GetAsync(Path("/api/admin/metadata/jobs"), Token));
        Assert.Equal(1, list.RootElement.GetArrayLength());
        using var unknownJob = await admin.GetAsync(Path("/api/admin/metadata/jobs/nope"), Token);
        Assert.Equal(HttpStatusCode.NotFound, unknownJob.StatusCode);
    }

    [Fact]
    public async Task Contributor_metadata_is_fetched_from_author_providers()
    {
        using var books = new TestDirectory("opdsy-online-");
        using var fake = Fake();
        await using var factory = CreateServer(books, fake);
        using var admin = factory.CreateClient(Admin, AdminPassword);
        await WaitForPublicationsAsync(admin);

        using var list = await JsonAsync(await admin.GetAsync(Path("/api/admin/contributors?q=tolkien"), Token));
        var id = Assert.Single(list.RootElement.EnumerateArray()).GetProperty("id").GetInt32();
        var path = $"/api/admin/contributors/{Id(id)}";
        using var disabled = await admin.PostAsync(Path(path + "/metadata/refresh"), null, Token);
        Assert.Equal(HttpStatusCode.Conflict, disabled.StatusCode);

        await EnableAsync(admin, "openlibrary");
        using var refreshed = await admin.PostAsync(Path(path + "/metadata/refresh"), null, Token);
        var text = await refreshed.Content.ReadAsStringAsync(Token);
        Assert.True(refreshed.StatusCode == HttpStatusCode.OK, text);
        using var body = JsonDocument.Parse(text);
        var contributor = body.RootElement.GetProperty("contributor");
        Assert.True(body.RootElement.GetProperty("updated").GetBoolean());
        Assert.Contains("philologist", contributor.GetProperty("biography").GetString(), StringComparison.Ordinal);
        Assert.True(contributor.GetProperty("hasPhoto").GetBoolean());
        Assert.Equal("openlibrary", contributor.GetProperty("metadataSource").GetString());

        using var photo = await admin.GetAsync(Path(contributor.GetProperty("photoUrl").GetString()!), Token);
        using var get = await JsonAsync(await admin.GetAsync(Path(path), Token));
        using var missing = await admin.GetAsync(Path("/api/admin/contributors/99999"), Token);
        Assert.Equal(HttpStatusCode.OK, photo.StatusCode);
        Assert.StartsWith("image/", photo.Content.Headers.ContentType?.MediaType, StringComparison.Ordinal);
        Assert.Equal(1, get.RootElement.GetProperty("publicationCount").GetInt32());
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        Assert.Contains("contributor.metadata-refreshed", await admin.GetStringAsync(Path("/api/admin/audit"), Token), StringComparison.Ordinal);

        using (var on = await admin.PutAsJsonAsync(Path("/api/admin/settings"), new { webLibrary = true }, Token))
        {
            Assert.Equal(HttpStatusCode.OK, on.StatusCode);
        }

        using var session = factory.CreateClient();
        using (var signIn = await session.PostAsJsonAsync(Path("/api/session"), new { userName = Admin, password = AdminPassword }, Token))
        {
            Assert.Equal(HttpStatusCode.OK, signIn.StatusCode);
        }

        using var author = await JsonAsync(await session.GetAsync(Path($"/api/library/authors/{Id(id)}"), Token));
        Assert.Contains("philologist", author.RootElement.GetProperty("biography").GetString(), StringComparison.Ordinal);
        using var webPhoto = await session.GetAsync(Path(author.RootElement.GetProperty("photo").GetString()!), Token);
        using var noPhoto = await session.GetAsync(Path("/api/library/authors/99999/photo"), Token);
        Assert.Equal(HttpStatusCode.OK, webPhoto.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, noPhoto.StatusCode);
    }

    [Fact]
    public async Task Online_metadata_endpoints_require_an_administrator()
    {
        using var books = new TestDirectory("opdsy-online-");
        using var fake = Fake();
        await using var factory = CreateServer(books, fake);
        using var admin = factory.CreateClient(Admin, AdminPassword);
        var (hobbit, _) = await WaitForPublicationsAsync(admin);
        (await admin.PostAsJsonAsync(Path("/api/admin/users"), new { userName = "reader", password = "reader password 1", role = "reader" }, Token)).Dispose();
        using var reader = factory.CreateClient("reader", "reader password 1");
        using var anonymous = factory.CreateClient();

        foreach (var (method, route) in new[]
        {
            (HttpMethod.Get, "/api/admin/metadata/settings"),
            (HttpMethod.Put, "/api/admin/metadata/settings"),
            (HttpMethod.Post, "/api/admin/metadata/providers/openlibrary/test"),
            (HttpMethod.Delete, "/api/admin/metadata/cache"),
            (HttpMethod.Post, $"/api/admin/publications/{Id(hobbit)}/metadata/search"),
            (HttpMethod.Post, $"/api/admin/publications/{Id(hobbit)}/metadata/apply"),
            (HttpMethod.Get, $"/api/admin/publications/{Id(hobbit)}/metadata/cover?provider=openlibrary&candidate=x"),
            (HttpMethod.Get, $"/api/admin/publications/{Id(hobbit)}/metadata/locks"),
            (HttpMethod.Put, $"/api/admin/publications/{Id(hobbit)}/metadata/locks"),
            (HttpMethod.Get, "/api/admin/metadata/jobs"),
            (HttpMethod.Post, "/api/admin/metadata/jobs"),
            (HttpMethod.Get, "/api/admin/contributors"),
            (HttpMethod.Post, "/api/admin/contributors/1/metadata/refresh"),
        })
        {
            using var readerRequest = new HttpRequestMessage(method, Path(route)) { Content = JsonContent.Create(new { }) };
            using var anonymousRequest = new HttpRequestMessage(method, Path(route)) { Content = JsonContent.Create(new { }) };
            using var readerResponse = await reader.SendAsync(readerRequest, Token);
            using var anonymousResponse = await anonymous.SendAsync(anonymousRequest, Token);
            Assert.Equal(HttpStatusCode.Forbidden, readerResponse.StatusCode);
            Assert.Equal(HttpStatusCode.Unauthorized, anonymousResponse.StatusCode);
        }
    }

    [Fact]
    public async Task Suggestion_scans_find_matches_and_apply_to_opdsy_without_touching_files()
    {
        using var books = new TestDirectory("opdsy-online-");
        using var fake = Fake();
        await using var factory = CreateServer(books, fake);
        using var admin = factory.CreateClient(Admin, AdminPassword);
        var (hobbit, _) = await WaitForPublicationsAsync(admin);

        using var disabled = await admin.PostAsJsonAsync(Path("/api/admin/metadata/suggestions/scan"), new { }, Token);
        Assert.Equal(HttpStatusCode.Conflict, disabled.StatusCode);

        await EnableAsync(admin, "openlibrary");
        await RunSuggestionScanAsync(admin);
        var file = books.Combine("library", "hobbit.epub");
        var before = await File.ReadAllBytesAsync(file, Token);

        using var list = await JsonAsync(await admin.GetAsync(Path("/api/admin/metadata/suggestions?minScore=0.5"), Token));
        var item = Assert.Single(list.RootElement.GetProperty("items").EnumerateArray());
        Assert.Equal(1, list.RootElement.GetProperty("total").GetInt32());
        Assert.Equal(hobbit, item.GetProperty("publicationId").GetInt32());
        Assert.True(item.GetProperty("score").GetDouble() >= 0.5);
        Assert.True(item.GetProperty("canWriteFile").GetBoolean());
        var fields = item.GetProperty("fields").EnumerateArray().Select(f => f.GetString()).ToList();
        Assert.Contains("publisher", fields);
        Assert.DoesNotContain("title", fields);
        Assert.Equal("HarperCollins", item.GetProperty("proposed").GetProperty("publisher").GetString());
        Assert.Equal("https://openlibrary.org/books/OL7353617M", item.GetProperty("sourceUrl").GetString());
        var id = item.GetProperty("id").GetInt32();
        using var suggested = await JsonAsync(await admin.GetAsync(Path("/api/admin/publications?status=suggested"), Token));
        var flagged = Assert.Single(suggested.RootElement.GetProperty("items").EnumerateArray());
        Assert.Equal(hobbit, flagged.GetProperty("id").GetInt32());
        Assert.True(flagged.GetProperty("hasSuggestion").GetBoolean());
        using var badStatus = await admin.GetAsync(Path("/api/admin/publications?status=odd"), Token);
        using var badSort = await admin.GetAsync(Path("/api/admin/publications?sort=odd"), Token);
        Assert.Equal(HttpStatusCode.BadRequest, badStatus.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, badSort.StatusCode);
        Assert.Equal((await TitlesAsync(admin, "title")).Reverse(), await TitlesAsync(admin, "title-desc"));
        foreach (var sort in new[] { "author", "added", "modified" })
        {
            Assert.Equal(2, (await TitlesAsync(admin, sort)).Length);
        }

        using var badTarget = await admin.PostAsJsonAsync(Path($"/api/admin/metadata/suggestions/{Id(id)}/apply"), new { target = "elsewhere" }, Token);
        Assert.Equal(HttpStatusCode.BadRequest, badTarget.StatusCode);
        using var badEdit = await admin.PostAsJsonAsync(Path($"/api/admin/metadata/suggestions/{Id(id)}/apply"), new { target = "server", fields = PublisherField, values = new { publisher = new string('x', 1001) } }, Token);
        Assert.Equal(HttpStatusCode.BadRequest, badEdit.StatusCode);
        using var applied = await JsonAsync(await admin.PostAsJsonAsync(Path($"/api/admin/metadata/suggestions/{Id(id)}/apply"), new { target = "server", fields = PublisherField, values = new { publisher = " HarperCollins UK ", title = "Ignored" } }, Token));
        Assert.Equal(PublisherField, applied.RootElement.GetProperty("applied").EnumerateArray().Select(f => f.GetString()));
        Assert.Empty(applied.RootElement.GetProperty("written").EnumerateArray());

        using var detail = await JsonAsync(await admin.GetAsync(Path($"/api/admin/publications/{Id(hobbit)}"), Token));
        var effective = detail.RootElement.GetProperty("metadata").GetProperty("effective");
        Assert.Equal("HarperCollins UK", effective.GetProperty("publisher").GetString());
        Assert.NotEqual("Ignored", effective.GetProperty("title").GetString());
        Assert.Equal(before, await File.ReadAllBytesAsync(file, Token));

        using var again = await admin.PostAsJsonAsync(Path($"/api/admin/metadata/suggestions/{Id(id)}/apply"), new { }, Token);
        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);
        using var pending = await JsonAsync(await admin.GetAsync(Path("/api/admin/metadata/suggestions"), Token));
        Assert.Equal(0, pending.RootElement.GetProperty("total").GetInt32());
        using var done = await JsonAsync(await admin.GetAsync(Path("/api/admin/metadata/suggestions?status=applied"), Token));
        Assert.Equal(1, done.RootElement.GetProperty("total").GetInt32());
        using var noneSuggested = await JsonAsync(await admin.GetAsync(Path("/api/admin/publications?status=suggested"), Token));
        Assert.Equal(0, noneSuggested.RootElement.GetProperty("total").GetInt32());
        using var edited = await JsonAsync(await admin.GetAsync(Path("/api/admin/publications?status=edited"), Token));
        Assert.Equal(hobbit, Assert.Single(edited.RootElement.GetProperty("items").EnumerateArray()).GetProperty("id").GetInt32());

        await EnableAsync(admin, "openlibrary", "googlebooks");
        await RunSuggestionScanAsync(admin, expected: 2);
        using var rescanned = await JsonAsync(await admin.GetAsync(Path("/api/admin/metadata/suggestions?minScore=0"), Token));
        Assert.Equal(0, rescanned.RootElement.GetProperty("total").GetInt32());
    }

    [Fact]
    public async Task Books_fixed_by_hand_are_not_suggested_again()
    {
        using var books = new TestDirectory("opdsy-online-");
        using var fake = Fake();
        await using var factory = CreateServer(books, fake);
        using var admin = factory.CreateClient(Admin, AdminPassword);
        var (hobbit, _) = await WaitForPublicationsAsync(admin);
        await EnableAsync(admin, "openlibrary");
        var path = $"/api/admin/publications/{Id(hobbit)}";
        string candidateId;
        using (var search = await JsonAsync(await admin.PostAsJsonAsync(Path(path + "/metadata/search"), new { providers = OpenLibraryOnly }, Token)))
        {
            candidateId = search.RootElement.GetProperty("candidates")[0].GetProperty("candidateId").GetString()!;
        }

        using (var apply = await admin.PostAsJsonAsync(Path(path + "/metadata/apply"), new { provider = "openlibrary", candidateId, fields = PublisherField }, Token))
        {
            Assert.Equal(HttpStatusCode.OK, apply.StatusCode);
        }

        await RunSuggestionScanAsync(admin, expected: 2);

        using var pending = await JsonAsync(await admin.GetAsync(Path("/api/admin/metadata/suggestions?minScore=0"), Token));
        Assert.Equal(0, pending.RootElement.GetProperty("total").GetInt32());
        using var applied = await JsonAsync(await admin.GetAsync(Path("/api/admin/metadata/suggestions?status=applied"), Token));
        var item = Assert.Single(applied.RootElement.GetProperty("items").EnumerateArray());
        Assert.Equal(hobbit, item.GetProperty("publicationId").GetInt32());
        Assert.Equal("openlibrary", item.GetProperty("provider").GetString());
    }

    [Fact]
    public async Task Suggestion_scans_add_confident_ratings_without_asking()
    {
        using var books = new TestDirectory("opdsy-online-");
        using var fake = Fake();
        await using var factory = CreateServer(books, fake);
        using var admin = factory.CreateClient(Admin, AdminPassword);
        var (hobbit, _) = await WaitForPublicationsAsync(admin);
        await EnableAsync(admin, "openlibrary", "googlebooks");

        var scan = await RunSuggestionScanAsync(admin);
        Assert.Equal(1, scan.Rated);

        using var detail = await JsonAsync(await admin.GetAsync(Path($"/api/admin/publications/{Id(hobbit)}"), Token));
        var rating = detail.RootElement.GetProperty("metadata").GetProperty("effective").GetProperty("rating");
        Assert.Equal(4.5, rating.GetProperty("value").GetDouble());
        Assert.Equal(1203, rating.GetProperty("count").GetInt32());
        using var list = await JsonAsync(await admin.GetAsync(Path("/api/admin/metadata/suggestions?minScore=0"), Token));
        var item = Assert.Single(list.RootElement.GetProperty("items").EnumerateArray());
        Assert.DoesNotContain("rating", item.GetProperty("fields").EnumerateArray().Select(f => f.GetString()));

        var again = await RunSuggestionScanAsync(admin);
        Assert.Equal(0, again.Rated);
    }

    [Fact]
    public async Task Automatic_matching_applies_confident_suggestions_and_keeps_admin_edits()
    {
        using var books = new TestDirectory("opdsy-online-");
        using var fake = Fake();
        await using var factory = CreateServer(books, fake);
        using var admin = factory.CreateClient(Admin, AdminPassword);
        var (hobbit, _) = await WaitForPublicationsAsync(admin);
        await EnableAsync(admin, "openlibrary", "googlebooks");
        var path = $"/api/admin/publications/{Id(hobbit)}";
        using (var edit = await admin.PutAsJsonAsync(Path(path + "/metadata"), new { publisher = "My Press" }, Token))
        {
            Assert.Equal(HttpStatusCode.OK, edit.StatusCode);
        }

        var manual = await RunSuggestionScanAsync(admin);
        Assert.Equal(0, manual.Matched);
        using (var pending = await JsonAsync(await admin.GetAsync(Path("/api/admin/metadata/suggestions?minScore=0"), Token)))
        {
            Assert.Equal(1, pending.RootElement.GetProperty("total").GetInt32());
        }

        using (var on = await admin.PutAsJsonAsync(Path("/api/admin/metadata/settings"), new { autoFillEnabled = true }, Token))
        {
            Assert.Equal(HttpStatusCode.OK, on.StatusCode);
        }

        var scan = await RunSuggestionScanAsync(admin);
        Assert.Equal(1, scan.Matched);

        using var left = await JsonAsync(await admin.GetAsync(Path("/api/admin/metadata/suggestions?minScore=0"), Token));
        Assert.Equal(0, left.RootElement.GetProperty("total").GetInt32());
        using var applied = await JsonAsync(await admin.GetAsync(Path("/api/admin/metadata/suggestions?status=applied"), Token));
        Assert.Equal(hobbit, Assert.Single(applied.RootElement.GetProperty("items").EnumerateArray()).GetProperty("publicationId").GetInt32());
        using var detail = await JsonAsync(await admin.GetAsync(Path(path), Token));
        var effective = detail.RootElement.GetProperty("metadata").GetProperty("effective");
        Assert.Equal("My Press", effective.GetProperty("publisher").GetString());
        Assert.False(string.IsNullOrEmpty(effective.GetProperty("description").GetString()));
    }

    [Fact]
    public async Task Libraries_can_leave_books_in_sub_folders_out_of_suggestion_scans()
    {
        using var books = new TestDirectory("opdsy-online-");
        using var fake = Fake();
        Directory.CreateDirectory(books.Combine("library", "Series"));
        new EpubBuilder { Title = "1", Isbn = MetadataFixtures.HobbitIsbn13 }.WriteTo(books.Combine("library", "Series", "1.epub"));
        await using var factory = CreateServer(books, fake, new Dictionary<string, string?> { ["Opdsy:Libraries:0:SkipSubfolderMatching"] = "true" });
        using var admin = factory.CreateClient(Admin, AdminPassword);
        var (hobbit, _) = await WaitForPublicationsAsync(admin, expected: 3);
        await EnableAsync(admin, "openlibrary");

        await RunSuggestionScanAsync(admin);

        using var list = await JsonAsync(await admin.GetAsync(Path("/api/admin/metadata/suggestions?minScore=0"), Token));
        Assert.Equal(hobbit, Assert.Single(list.RootElement.GetProperty("items").EnumerateArray()).GetProperty("publicationId").GetInt32());
    }

    [Fact]
    public async Task Suggestions_can_be_written_into_the_epub_or_dismissed()
    {
        using var books = new TestDirectory("opdsy-online-");
        using var fake = Fake();
        await using var factory = CreateServer(books, fake);
        using var admin = factory.CreateClient(Admin, AdminPassword);
        var (hobbit, _) = await WaitForPublicationsAsync(admin);
        await EnableAsync(admin, "openlibrary");
        await RunSuggestionScanAsync(admin);

        var id = await FirstSuggestionAsync(admin);
        using (var dismissed = await admin.PostAsync(Path($"/api/admin/metadata/suggestions/{Id(id)}/dismiss"), null, Token))
        {
            Assert.Equal(HttpStatusCode.NoContent, dismissed.StatusCode);
        }

        await RunSuggestionScanAsync(admin);
        using (var none = await JsonAsync(await admin.GetAsync(Path("/api/admin/metadata/suggestions"), Token)))
        {
            Assert.Equal(0, none.RootElement.GetProperty("total").GetInt32());
        }

        using (var reopen = factory.Services.CreateScope())
        {
            var db = reopen.ServiceProvider.GetRequiredService<Opdsy.Server.Data.OpdsyDbContext>();
            await db.MetadataSuggestions.ExecuteUpdateAsync(u => u.SetProperty(s => s.Status, SuggestionStatus.Pending), Token);
        }

        using var applied = await JsonAsync(await admin.PostAsJsonAsync(Path($"/api/admin/metadata/suggestions/{Id(id)}/apply"), new { target = "file", fields = PublisherField }, Token));
        Assert.Equal(PublisherField, applied.RootElement.GetProperty("written").EnumerateArray().Select(f => f.GetString()));
        var metadata = (await new Opdsy.Server.Metadata.Epub.EpubBookReader().ReadAsync(books.Combine("library", "hobbit.epub"), Token)).Metadata;
        Assert.Equal("HarperCollins", metadata.Publisher);
        Assert.Equal("The Hobbit", metadata.Title);

        using var detail = await JsonAsync(await admin.GetAsync(Path($"/api/admin/publications/{Id(hobbit)}"), Token));
        Assert.Equal("HarperCollins", detail.RootElement.GetProperty("metadata").GetProperty("effective").GetProperty("publisher").GetString());
    }

    [Fact]
    public async Task New_books_are_checked_for_suggestions_after_the_scan_that_adds_them()
    {
        using var books = new TestDirectory("opdsy-online-");
        using var fake = Fake();
        await using var factory = CreateServer(books, fake);
        using var admin = factory.CreateClient(Admin, AdminPassword);
        await WaitForPublicationsAsync(admin);
        await EnableAsync(admin, MetadataProviderIds.OpenLibrary);

        new EpubBuilder { Title = "hobbit draft", Isbn = MetadataFixtures.HobbitIsbn13 }.WriteTo(books.Combine("library", "hobbit-draft.epub"));
        using (var scan = await admin.PostAsync(Path("/api/admin/scans"), null, Token))
        {
            Assert.True(scan.IsSuccessStatusCode);
        }

        for (var attempt = 0; attempt < 150; attempt++)
        {
            using var list = await JsonAsync(await admin.GetAsync(Path("/api/admin/metadata/suggestions"), Token));
            var titles = list.RootElement.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("title").GetString()).ToList();
            if (titles.Contains("hobbit draft"))
            {
                Assert.Single(titles);
                return;
            }

            await Task.Delay(100, Token);
        }

        throw new TimeoutException("New books were not checked for suggestions.");
    }

    private static async Task<(int Processed, int Rated, int Matched)> RunSuggestionScanAsync(HttpClient admin, int expected = 2)
    {
        using (var started = await admin.PostAsJsonAsync(Path("/api/admin/metadata/suggestions/scan"), new { }, Token))
        {
            Assert.Equal(HttpStatusCode.Accepted, started.StatusCode);
        }

        for (var attempt = 0; attempt < 150; attempt++)
        {
            using var body = await JsonAsync(await admin.GetAsync(Path("/api/admin/metadata/suggestions/scan"), Token));
            if (body.RootElement.GetProperty("status").GetString() == "completed")
            {
                Assert.Equal(expected, body.RootElement.GetProperty("processed").GetInt32());
                return (expected, body.RootElement.GetProperty("rated").GetInt32(), body.RootElement.GetProperty("matched").GetInt32());
            }

            await Task.Delay(100, Token);
        }

        throw new TimeoutException("The suggestion scan did not complete in time.");
    }

    private static async Task<int> FirstSuggestionAsync(HttpClient admin)
    {
        using var list = await JsonAsync(await admin.GetAsync(Path("/api/admin/metadata/suggestions"), Token));
        return list.RootElement.GetProperty("items")[0].GetProperty("id").GetInt32();
    }

    private static FakeHttpHandler Fake()
    {
        var fake = new FakeHttpHandler();
        fake.OnJson($"openlibrary.org/isbn/{MetadataFixtures.HobbitIsbn13}.json", MetadataFixtures.OpenLibraryEdition)
        .OnJson("openlibrary.org/works/OL262758W.json", MetadataFixtures.OpenLibraryWork)
        .OnJson("openlibrary.org/authors/OL26320A.json", MetadataFixtures.OpenLibraryAuthor)
        .OnJson("openlibrary.org/search/authors.json", MetadataFixtures.OpenLibraryAuthorSearch)
        .OnBytes("covers.openlibrary.org/", TestImages.Png(300, 450), "image/png")
        .OnJson("www.googleapis.com/books/v1/volumes?q=isbn", MetadataFixtures.GoogleBooksVolumes);
        return fake;
    }

    private static void Configure(IServiceCollection services, FakeHttpHandler fake, TimeSpan? interval)
    {
        services.AddSingleton(new MetadataHttpOptions { MinimumIntervalOverride = interval ?? TimeSpan.Zero, RetryBaseDelay = TimeSpan.Zero });
        services.AddHttpClient(OnlineMetadataClient.HttpClientName).ConfigurePrimaryHttpMessageHandler(() => fake);
    }

    private static EpubBuilder Hobbit()
    {
        var hobbit = new EpubBuilder { Title = "The Hobbit", Isbn = MetadataFixtures.HobbitIsbn13 };
        hobbit.Authors.Clear();
        hobbit.Authors.Add(new EpubAuthor("J.R.R. Tolkien"));
        return hobbit;
    }

    private static async Task<string[]> TitlesAsync(HttpClient admin, string sort)
    {
        using var body = await JsonAsync(await admin.GetAsync(Path($"/api/admin/publications?sort={sort}"), Token));
        return [.. body.RootElement.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("title").GetString()!)];
    }

    private static OpdsyServerFactory CreateServer(TestDirectory books, FakeHttpHandler fake, IDictionary<string, string?>? extra = null, TimeSpan? interval = null)
    {
        Directory.CreateDirectory(books.Combine("library"));
        Hobbit().WriteTo(books.Combine("library", "hobbit.epub"));
        new EpubBuilder { Title = "Emma" }.WriteTo(books.Combine("library", "emma.epub"));
        var settings = new Dictionary<string, string?>
        {
            ["Opdsy:Setup:AdminUser"] = Admin,
            ["Opdsy:Setup:AdminPassword"] = AdminPassword,
            ["Opdsy:BooksDirectory"] = books.Path,
            ["Opdsy:Scanning:WatcherEnabled"] = "false",
            ["Opdsy:Libraries:0:Name"] = "Books",
            ["Opdsy:Libraries:0:Path"] = "library",
        };
        foreach (var (key, value) in extra ?? new Dictionary<string, string?>())
        {
            settings[key] = value;
        }

        return new OpdsyServerFactory(settings, configureServices: s => Configure(s, fake, interval));
    }

    private static async Task EnableAsync(HttpClient admin, params string[] providers)
    {
        using var response = await admin.PutAsJsonAsync(Path("/api/admin/metadata/settings"), new
        {
            enabled = true,
            providers = providers.ToDictionary(p => p, _ => (object)new { enabled = true }),
        }, Token);
        Assert.True(response.StatusCode == HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Token));
    }

    private static async Task<JsonDocument> WaitForJobAsync(HttpClient admin, string location)
    {
        for (var attempt = 0; attempt < 150; attempt++)
        {
            var body = await JsonAsync(await admin.GetAsync(Path(location), Token));
            if (body.RootElement.GetProperty("status").GetString() == "completed")
            {
                return body;
            }

            body.Dispose();
            await Task.Delay(100, Token);
        }

        throw new TimeoutException("The metadata job did not complete in time.");
    }

    private static string Id(int id) => id.ToString(CultureInfo.InvariantCulture);

    private static Uri Path(string path) => new(path, UriKind.Relative);

    private static async Task<JsonDocument> JsonAsync(HttpResponseMessage response)
    {
        using (response)
        {
            return JsonDocument.Parse(await response.Content.ReadAsStringAsync(Token));
        }
    }

    private static async Task<(int Hobbit, int Emma)> WaitForPublicationsAsync(HttpClient client, int expected = 2)
    {
        for (var attempt = 0; attempt < 150; attempt++)
        {
            using var response = await client.GetAsync(Path("/api/admin/publications"), Token);
            if (response.StatusCode == HttpStatusCode.OK)
            {
                using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Token));
                var items = body.RootElement.GetProperty("items").EnumerateArray().ToDictionary(i => i.GetProperty("title").GetString()!, i => i.GetProperty("id").GetInt32());
                if (items.Count == expected && items.TryGetValue("The Hobbit", out var hobbit) && items.TryGetValue("Emma", out var emma))
                {
                    return (hobbit, emma);
                }
            }

            await Task.Delay(100, Token);
        }

        throw new TimeoutException("The library was not scanned in time.");
    }
}
