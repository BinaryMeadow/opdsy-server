using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Opdsy.Server.Data;
using Opdsy.Server.Data.Entities;

namespace Opdsy.Server.Opds.Tests;

public sealed class FavouriteTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Favourites_are_stored_per_user_and_listed_in_feeds()
    {
        await using var host = await StartAsync();
        using var before = await PaginationTests.GetAsync(host, "/opds/v2/favourites");

        using var first = await SendAsync(host, HttpMethod.Put, 2);
        using var again = await SendAsync(host, HttpMethod.Put, 2);
        using var second = await SendAsync(host, HttpMethod.Put, 1);
        using var feed = await PaginationTests.GetAsync(host, "/opds/v2/favourites");
        using var root = await PaginationTests.GetAsync(host, "/opds/v2");
        using var atom = await host.Client.GetAsync(new Uri("/opds/v1.2/favourites", UriKind.Relative), Token);
        host.Access.UserId = 2;
        using var other = await PaginationTests.GetAsync(host, "/opds/v2/favourites");
        using var otherRoot = await PaginationTests.GetAsync(host, "/opds/v2");

        Assert.Empty(Titles(before));
        Assert.Equal(HttpStatusCode.NoContent, first.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, again.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, second.StatusCode);
        Assert.Equal(["Panels", "Words"], Titles(feed));
        Assert.Equal(2, FavouritesCount(root));
        Assert.Equal(HttpStatusCode.OK, atom.StatusCode);
        Assert.Contains("<title>Words</title>", await atom.Content.ReadAsStringAsync(Token), StringComparison.Ordinal);
        Assert.Empty(Titles(other));
        Assert.Equal(0, FavouritesCount(otherRoot));
    }

    [Fact]
    public async Task Removing_a_favourite_is_idempotent()
    {
        await using var host = await StartAsync();
        using var added = await SendAsync(host, HttpMethod.Put, 1);
        using var populated = await PaginationTests.GetAsync(host, "/opds/v2/favourites");

        using var removed = await SendAsync(host, HttpMethod.Delete, 1);
        using var removedAgain = await SendAsync(host, HttpMethod.Delete, 1);
        using var feed = await PaginationTests.GetAsync(host, "/opds/v2/favourites");

        Assert.Equal(["Panels"], Titles(populated));
        Assert.Equal(HttpStatusCode.NoContent, removed.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, removedAgain.StatusCode);
        Assert.Empty(Titles(feed));
    }

    [Fact]
    public async Task Access_is_limited_to_the_user_and_their_libraries()
    {
        await using var host = await StartAsync();
        var comics = await LibraryIdAsync(host, "Comics");
        host.Access.LibraryIds = new HashSet<int> { comics };

        using var hidden = await SendAsync(host, HttpMethod.Put, 4);
        using var missing = await SendAsync(host, HttpMethod.Put, 999);
        host.Access.UserId = null;
        host.Access.IsAnonymous = true;
        using var anonymous = await SendAsync(host, HttpMethod.Put, 1);
        using var anonymousDelete = await SendAsync(host, HttpMethod.Delete, 1);
        using var anonymousFeed = await host.Client.GetAsync(new Uri("/opds/v2/favourites", UriKind.Relative), Token);
        using var root = await PaginationTests.GetAsync(host, "/opds/v2");

        Assert.Equal(HttpStatusCode.Forbidden, hidden.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, anonymousDelete.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, anonymousFeed.StatusCode);
        Assert.Null(FavouritesCount(root));
    }

    private static string?[] Titles(JsonDocument feed) =>
        feed.RootElement.TryGetProperty("publications", out var publications)
            ? [.. publications.EnumerateArray().Select(p => p.GetProperty("metadata").GetProperty("title").GetString())]
            : [];

    private static int? FavouritesCount(JsonDocument root) =>
        root.RootElement.GetProperty("navigation").EnumerateArray()
            .Where(n => n.GetProperty("title").GetString() == "Favourites")
            .Select(n => (int?)n.GetProperty("properties").GetProperty("numberOfItems").GetInt32())
            .FirstOrDefault();

    private static async Task<HttpResponseMessage> SendAsync(OpdsTestHost host, HttpMethod method, int id)
    {
        using var request = new HttpRequestMessage(method, new Uri($"/opds/v2/publications/{id}/favourite", UriKind.Relative));
        return await host.Client.SendAsync(request, Token);
    }

    private static async Task<int> LibraryIdAsync(OpdsTestHost host, string name)
    {
        await using var scope = host.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<OpdsyDbContext>().Libraries.Where(l => l.Name == name).Select(l => l.Id).SingleAsync(Token);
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
