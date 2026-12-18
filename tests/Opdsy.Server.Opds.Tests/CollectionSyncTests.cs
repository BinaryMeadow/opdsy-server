using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Opdsy.Server.Data;
using Opdsy.Server.Data.Entities;

namespace Opdsy.Server.Opds.Tests;

public sealed class CollectionSyncTests
{
    private const string Id = "6f1c2a8e-3b4d-4e5f-8a9b-0c1d2e3f4a5b";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_collection_round_trips_with_its_ordered_items_and_feeds_show_it_only_to_its_owner()
    {
        await using var host = await StartAsync();

        using var created = await PutAsync(host, Id, Body("Weekend", "2026-01-02T03:04:05.678Z", items: [(2, 1), (1, 0), (999, 2), (4, 3), (1, 4)]));
        using var stored = await JsonAsync(created);
        using var list = await GetJsonAsync(host, "/opds/v2/me/collections");
        using var feed = await GetJsonAsync(host, "/opds/v2/collections");
        host.Access.UserId = 2;
        using var other = await GetJsonAsync(host, "/opds/v2/me/collections");
        using var otherFeed = await host.Client.GetAsync(new Uri("/opds/v2/collections/1", UriKind.Relative), Token);
        using var hijack = await PutAsync(host, Id, Body("Mine", "2026-01-03T00:00:00Z"));

        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var collection = Assert.Single(list.RootElement.GetProperty("collections").EnumerateArray());
        Assert.Equal(Id, collection.GetProperty("id").GetString());
        Assert.Equal("Weekend", collection.GetProperty("name").GetString());
        Assert.Equal("A few books", collection.GetProperty("description").GetString());
        Assert.True(collection.GetProperty("showOnHome").GetBoolean());
        Assert.Equal(3, collection.GetProperty("homeOrder").GetInt32());
        Assert.Equal(new DateTimeOffset(2026, 1, 2, 3, 4, 5, 678, TimeSpan.Zero), collection.GetProperty("updatedAt").GetDateTimeOffset());
        Assert.Equal(JsonValueKind.Null, collection.GetProperty("deletedAt").ValueKind);
        Assert.Equal([(1, 0), (2, 1), (4, 2)], Items(collection));
        Assert.Equal(Items(stored.RootElement), Items(collection));
        Assert.Equal("Weekend", Assert.Single(feed.RootElement.GetProperty("navigation").EnumerateArray()).GetProperty("title").GetString());
        Assert.Empty(other.RootElement.GetProperty("collections").EnumerateArray());
        Assert.Equal(HttpStatusCode.NotFound, otherFeed.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, hijack.StatusCode);
    }

    [Fact]
    public async Task The_latest_update_wins_and_older_writes_return_the_stored_collection()
    {
        await using var host = await StartAsync();
        using var first = await PutAsync(host, Id, Body("Second", "2026-01-02T00:00:00Z", items: [(1, 0)]));

        using var older = await PutAsync(host, Id, Body("First", "2026-01-01T00:00:00Z", items: [(2, 0)]));
        using var olderBody = await JsonAsync(older);
        using var newer = await PutAsync(host, Id, Body("Third", "2026-01-03T00:00:00Z", items: [(3, 0), (1, 1)]));
        using var newerBody = await JsonAsync(newer);
        using var future = await PutAsync(host, Id, Body("Later", DateTimeOffset.UtcNow.AddDays(1).ToString("O")));

        Assert.Equal(HttpStatusCode.OK, older.StatusCode);
        Assert.Equal("Second", olderBody.RootElement.GetProperty("name").GetString());
        Assert.Equal([(1, 0)], Items(olderBody.RootElement));
        Assert.Equal(HttpStatusCode.OK, newer.StatusCode);
        Assert.Equal("Third", newerBody.RootElement.GetProperty("name").GetString());
        Assert.Equal([(3, 0), (1, 1)], Items(newerBody.RootElement));
        Assert.Equal(HttpStatusCode.BadRequest, future.StatusCode);
    }

    [Fact]
    public async Task Deleting_leaves_a_tombstone_that_a_newer_write_can_restore()
    {
        await using var host = await StartAsync();
        using var created = await PutAsync(host, Id, Body("Weekend", "2026-01-02T00:00:00Z", items: [(1, 0)]));

        using var deleted = await host.Client.DeleteAsync(new Uri($"/opds/v2/me/collections/{Id}", UriKind.Relative), Token);
        using var again = await host.Client.DeleteAsync(new Uri($"/opds/v2/me/collections/{Id}", UriKind.Relative), Token);
        using var unknown = await host.Client.DeleteAsync(new Uri($"/opds/v2/me/collections/{Guid.NewGuid()}", UriKind.Relative), Token);
        using var list = await GetJsonAsync(host, "/opds/v2/me/collections");
        using var feed = await GetJsonAsync(host, "/opds/v2/collections");
        using var stale = await PutAsync(host, Id, Body("Weekend", "2026-01-02T00:00:00Z", items: [(1, 0)]));
        using var restored = await PutAsync(host, Id, Body("Back", DateTimeOffset.UtcNow.ToString("O"), items: [(2, 0)]));
        using var restoredBody = await JsonAsync(restored);

        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, again.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, unknown.StatusCode);
        var tombstone = Assert.Single(list.RootElement.GetProperty("collections").EnumerateArray());
        Assert.Equal(JsonValueKind.String, tombstone.GetProperty("deletedAt").ValueKind);
        Assert.Empty(Items(tombstone));
        Assert.DoesNotContain(feed.RootElement.GetProperty("navigation").EnumerateArray(), n => n.GetProperty("title").GetString() == "Weekend");
        Assert.Equal(HttpStatusCode.OK, stale.StatusCode);
        Assert.Equal(JsonValueKind.Null, restoredBody.RootElement.GetProperty("deletedAt").ValueKind);
        Assert.Equal([(2, 0)], Items(restoredBody.RootElement));
    }

    [Fact]
    public async Task The_list_supports_conditional_requests()
    {
        await using var host = await StartAsync();
        using var created = await PutAsync(host, Id, Body("Weekend", "2026-01-02T00:00:00Z"));

        using var first = await host.Client.GetAsync(new Uri("/opds/v2/me/collections", UriKind.Relative), Token);
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri("/opds/v2/me/collections", UriKind.Relative));
        request.Headers.IfNoneMatch.Add(first.Headers.ETag!);
        using var cached = await host.Client.SendAsync(request, Token);

        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.NotNull(first.Headers.ETag);
        Assert.Equal(HttpStatusCode.NotModified, cached.StatusCode);
    }

    [Fact]
    public async Task Items_outside_the_users_libraries_are_dropped_and_anonymous_users_are_challenged()
    {
        await using var host = await StartAsync();
        int comics;
        await using (var scope = host.Services.CreateAsyncScope())
        {
            comics = await scope.ServiceProvider.GetRequiredService<OpdsyDbContext>().Libraries.Where(l => l.Name == "Comics").Select(l => l.Id).SingleAsync(Token);
        }

        host.Access.LibraryIds = new HashSet<int> { comics };

        using var created = await PutAsync(host, Id, Body("Weekend", "2026-01-02T00:00:00Z", items: [(4, 0), (1, 1)]));
        using var stored = await JsonAsync(created);
        using var plain = new StringContent("{}", Encoding.UTF8, "text/plain");
        using var wrongType = await host.Client.PutAsync(new Uri($"/opds/v2/me/collections/{Id}", UriKind.Relative), plain, Token);
        using var missingName = await PutAsync(host, Id, "{\"updatedAt\":\"2026-01-02T00:00:00Z\"}");
        host.Access.UserId = null;
        host.Access.IsAnonymous = true;
        using var anonymous = await host.Client.GetAsync(new Uri("/opds/v2/me/collections", UriKind.Relative), Token);
        using var anonymousPut = await PutAsync(host, Id, Body("Weekend", "2026-01-02T00:00:00Z"));

        Assert.Equal([(1, 0)], Items(stored.RootElement));
        Assert.Equal(HttpStatusCode.UnsupportedMediaType, wrongType.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, missingName.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, anonymousPut.StatusCode);
    }

    private static string Body(string name, string updatedAt, (int Id, int Position)[]? items = null) =>
        JsonSerializer.Serialize(new
        {
            id = Id,
            name,
            description = "A few books",
            showOnHome = true,
            homeOrder = 3,
            updatedAt,
            items = (items ?? []).Select(i => new { publicationId = i.Id, position = i.Position, addedAt = "2026-01-01T00:00:00Z" }),
        });

    private static (int, int)[] Items(JsonElement collection) =>
        [.. collection.GetProperty("items").EnumerateArray().Select(i => (i.GetProperty("publicationId").GetInt32(), i.GetProperty("position").GetInt32()))];

    private static async Task<HttpResponseMessage> PutAsync(OpdsTestHost host, string id, string body)
    {
        using var content = new StringContent(body, Encoding.UTF8, new MediaTypeHeaderValue("application/json"));
        return await host.Client.PutAsync(new Uri($"/opds/v2/me/collections/{id}", UriKind.Relative), content, Token);
    }

    private static async Task<JsonDocument> JsonAsync(HttpResponseMessage response) =>
        JsonDocument.Parse(await response.Content.ReadAsStringAsync(Token));

    private static async Task<JsonDocument> GetJsonAsync(OpdsTestHost host, string path)
    {
        using var response = await host.Client.GetAsync(new Uri(path, UriKind.Relative), Token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await JsonAsync(response);
    }

    private static async Task<OpdsTestHost> StartAsync()
    {
        var host = await OpdsTestHost.StartAsync();
        await host.SeedAsync(async db =>
        {
            db.Users.AddRange(
                new User { UserName = "reader", PasswordHash = "x", CreatedAt = Seed.Time },
                new User { UserName = "other", PasswordHash = "x", CreatedAt = Seed.Time });
            var comics = Seed.Library(db, "Comics", host.Directory.Combine("books", "comics"));
            var secret = Seed.Library(db, "Secret", host.Directory.Combine("books", "secret"));
            Seed.Book(db, comics, "Panels", 1);
            Seed.Book(db, comics, "Words", 2);
            Seed.Book(db, comics, "Prose", 3);
            Seed.Book(db, secret, "Hidden", 4);
            await db.SaveChangesAsync(Token);
        });
        host.Access.UserId = 1;
        return host;
    }
}
