using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Opdsy.Server.Data;
using Opdsy.Server.Data.Entities;

namespace Opdsy.Server.Opds.Tests;

public sealed class AnnotationTests
{
    private static readonly Guid First = Guid.Parse("4c3b1d2e-9f61-4a7e-8d0b-6a1f2e3d4c5b");
    private static readonly Guid Second = Guid.Parse("7e2a6b10-5c9d-4f3e-a1b2-c3d4e5f60718");

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Annotations_are_created_updated_and_listed_per_user()
    {
        await using var host = await StartAsync();
        var created = DateTimeOffset.UtcNow.AddHours(-2);

        using var create = await PutAsync(host, First, Document(First, 1, created, created, "Gold"));
        using var update = await PutAsync(host, First, Document(First, 1, created, created.AddMinutes(5), "Silver"));
        using var bookmark = await PutAsync(host, Second, Document(Second, 2, created.AddMinutes(1), null, null));
        using var list = await GetAsync(host, "/opds/v2/annotations");
        using var set = await GetAsync(host, "/opds/v2/publications/1/annotations");
        host.Access.UserId = 2;
        using var other = await GetAsync(host, "/opds/v2/annotations");

        Assert.Equal(HttpStatusCode.Created, create.StatusCode);
        Assert.Equal(HttpStatusCode.OK, update.StatusCode);
        Assert.Equal(HttpStatusCode.Created, bookmark.StatusCode);
        Assert.StartsWith("application/ld+json", list.Content.Headers.ContentType?.ToString(), StringComparison.Ordinal);
        Assert.Equal("application/rd-annotations+json", set.Content.Headers.ContentType?.MediaType);

        var collection = await ReadAsync(list);
        Assert.Equal(2, collection.RootElement.GetProperty("total").GetInt32());
        var items = collection.RootElement.GetProperty("first").GetProperty("items").EnumerateArray().ToList();
        Assert.Equal($"urn:uuid:{First}", items[0].GetProperty("id").GetString());
        Assert.Equal("Silver", items[0].GetProperty("body").GetProperty("value").GetString());
        Assert.Equal("commenting", items[0].GetProperty("motivation").GetString());
        Assert.Equal("highlighting", items[1].GetProperty("motivation").GetString());

        var annotationSet = await ReadAsync(set);
        Assert.Equal("AnnotationSet", annotationSet.RootElement.GetProperty("type").GetString());
        Assert.Equal("Panels", annotationSet.RootElement.GetProperty("about").GetProperty("dc:title").GetString());
        Assert.Single(annotationSet.RootElement.GetProperty("items").EnumerateArray());

        Assert.Equal(0, (await ReadAsync(other)).RootElement.GetProperty("total").GetInt32());
    }

    [Fact]
    public async Task Older_versions_are_rejected_and_deletes_are_idempotent()
    {
        await using var host = await StartAsync();
        var created = DateTimeOffset.UtcNow.AddHours(-2);
        using var create = await PutAsync(host, First, Document(First, 1, created, created.AddMinutes(10), "New"));

        using var stale = await PutAsync(host, First, Document(First, 1, created, created.AddMinutes(1), "Old"));
        using var future = await PutAsync(host, First, Document(First, 1, created, DateTimeOffset.UtcNow.AddDays(1), "Future"));
        using var removed = await SendAsync(host, HttpMethod.Delete, First);
        using var removedAgain = await SendAsync(host, HttpMethod.Delete, First);
        using var list = await GetAsync(host, "/opds/v2/annotations");

        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, future.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, removed.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, removedAgain.StatusCode);
        Assert.Equal(0, (await ReadAsync(list)).RootElement.GetProperty("total").GetInt32());
    }

    [Fact]
    public async Task Invalid_documents_and_unreachable_publications_are_rejected()
    {
        await using var host = await StartAsync();
        var created = DateTimeOffset.UtcNow.AddHours(-1);
        var comics = await LibraryIdAsync(host);
        host.Access.LibraryIds = new HashSet<int> { comics };

        using var mismatched = await PutAsync(host, Second, Document(First, 1, created, null, null));
        using var unknown = await PutAsync(host, First, Document(First, 999, created, null, null));
        using var hidden = await PutAsync(host, First, Document(First, 4, created, null, null));
        using var notJson = await PutAsync(host, First, "nope");
        var badMotivation = JsonNode.Parse(Document(First, 1, created, null, null))!;
        badMotivation["motivation"] = "editing";
        using var motivation = await PutAsync(host, First, badMotivation.ToJsonString());
        using var wrongType = await PutAsync(host, First, Document(First, 1, created, null, null), "text/plain");
        using var hiddenSet = await GetAsync(host, "/opds/v2/publications/3/annotations");
        host.Access.UserId = null;
        host.Access.IsAnonymous = true;
        using var anonymous = await GetAsync(host, "/opds/v2/annotations");

        Assert.Equal(HttpStatusCode.BadRequest, mismatched.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, unknown.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, hidden.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, notJson.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, motivation.StatusCode);
        Assert.Equal(HttpStatusCode.UnsupportedMediaType, wrongType.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, hiddenSet.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);
    }

    [Fact]
    public async Task Annotation_reads_are_never_cached_or_answered_with_not_modified()
    {
        await using var host = await StartAsync();
        using var empty = await GetAsync(host, "/opds/v2/annotations");
        var created = DateTimeOffset.UtcNow.AddHours(-1);
        using var create = await PutAsync(host, First, Document(First, 1, created, created, "Note"));

        foreach (var path in new[] { "/opds/v2/annotations", "/opds/v2/publications/1/annotations" })
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(path, UriKind.Relative));
            request.Headers.TryAddWithoutValidation("If-None-Match", "*");
            request.Headers.IfModifiedSince = DateTimeOffset.UtcNow.AddDays(1);
            using var response = await host.Client.SendAsync(request, Token);

            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.True(response.Headers.CacheControl?.NoStore);
            Assert.Null(response.Headers.ETag);
            Assert.Null(response.Content.Headers.LastModified);
        }

        Assert.True(empty.Headers.CacheControl?.NoStore);
        Assert.Equal(0, (await ReadAsync(empty)).RootElement.GetProperty("total").GetInt32());
    }

    [Fact]
    public async Task Annotations_on_publications_the_user_cannot_reach_are_not_listed()
    {
        await using var host = await StartAsync();
        var created = DateTimeOffset.UtcNow.AddHours(-1);
        using var visible = await PutAsync(host, First, Document(First, 1, created, null, null));
        using var secret = await PutAsync(host, Second, Document(Second, 4, created, null, null));
        host.Access.LibraryIds = new HashSet<int> { await LibraryIdAsync(host) };

        using var list = await GetAsync(host, "/opds/v2/annotations");

        Assert.Equal(HttpStatusCode.Created, secret.StatusCode);
        Assert.Equal(1, (await ReadAsync(list)).RootElement.GetProperty("total").GetInt32());
    }

    private static string Document(Guid id, int publication, DateTimeOffset created, DateTimeOffset? modified, string? note)
    {
        var node = new JsonObject
        {
            ["@context"] = "http://www.w3.org/ns/anno.jsonld",
            ["id"] = $"urn:uuid:{id}",
            ["type"] = "Annotation",
            ["created"] = created.ToString("O"),
            ["target"] = new JsonObject
            {
                ["source"] = "chapter1.xhtml",
                ["scope"] = $"urn:uuid:00000000-0000-0000-0000-{publication:D12}",
                ["selector"] = new JsonArray(
                    new JsonObject { ["type"] = "FragmentSelector", ["conformsTo"] = "http://www.idpf.org/epub/linking/cfi/epub-cfi.html", ["value"] = "epubcfi(/6/4!/4/2,/1:0,/1:4)" },
                    new JsonObject { ["type"] = "TextQuoteSelector", ["exact"] = "Gold" }),
            },
        };
        if (modified is { } value)
        {
            node["modified"] = value.ToString("O");
        }

        if (note is not null)
        {
            node["body"] = new JsonObject { ["type"] = "TextualBody", ["value"] = note, ["color"] = "yellow" };
        }

        return node.ToJsonString();
    }

    private static async Task<HttpResponseMessage> PutAsync(OpdsTestHost host, Guid id, string body, string mediaType = "application/ld+json")
    {
        using var request = new HttpRequestMessage(HttpMethod.Put, new Uri($"/opds/v2/annotations/{id}", UriKind.Relative))
        {
            Content = new StringContent(body, Encoding.UTF8, mediaType),
        };
        return await host.Client.SendAsync(request, Token);
    }

    private static async Task<HttpResponseMessage> SendAsync(OpdsTestHost host, HttpMethod method, Guid id)
    {
        using var request = new HttpRequestMessage(method, new Uri($"/opds/v2/annotations/{id}", UriKind.Relative));
        return await host.Client.SendAsync(request, Token);
    }

    private static Task<HttpResponseMessage> GetAsync(OpdsTestHost host, string path) =>
        host.Client.GetAsync(new Uri(path, UriKind.Relative), Token);

    private static async Task<JsonDocument> ReadAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return JsonDocument.Parse(await response.Content.ReadAsStringAsync(Token));
    }

    private static async Task<int> LibraryIdAsync(OpdsTestHost host)
    {
        await using var scope = host.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<OpdsyDbContext>().Libraries.Where(l => l.Name == "Comics").Select(l => l.Id).SingleAsync(Token);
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
            Seed.Book(db, secret, "Hidden", 4);
            await db.SaveChangesAsync(Token);
        });
        host.Access.UserId = 1;
        return host;
    }
}
