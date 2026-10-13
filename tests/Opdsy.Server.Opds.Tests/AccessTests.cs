using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Opdsy.Server.Data;

namespace Opdsy.Server.Opds.Tests;

public sealed class AccessTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("/opds/v2")]
    [InlineData("/opds/v2/libraries/1")]
    [InlineData("/opds/v2/publications/1")]
    [InlineData("/opds/v2/publications/1/files/1")]
    [InlineData("/opds/v2/publications/1/images/cover")]
    public async Task A_challenge_outcome_stops_every_route(string path)
    {
        await using var host = await StartAsync();
        host.Access.Challenge = true;

        using var response = await host.Client.GetAsync(new Uri(path, UriKind.Relative), Token);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Without_a_policy_the_catalogue_fails_closed()
    {
        await using var host = await OpdsTestHost.StartAsync(configure: s =>
        {
            foreach (var policy in s.Where(d => d.ServiceType == typeof(Access.ICatalogueAccessPolicy)).ToList())
            {
                s.Remove(policy);
            }

            s.AddOpdsyOpds();
        });

        using var response = await host.Client.GetAsync(new Uri("/opds/v2", UriKind.Relative), Token);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Root_links_to_the_authentication_document()
    {
        await using var host = await StartAsync();

        using var document = await GetJsonAsync(host, "/opds/v2");

        var link = document.RootElement.GetProperty("links").EnumerateArray()
            .Single(l => l.GetProperty("rel").GetString() == "http://opds-spec.org/auth/document");
        Assert.Equal("http://localhost/opds/auth", link.GetProperty("href").GetString());
        Assert.Equal("application/opds-authentication+json", link.GetProperty("type").GetString());
    }

    [Fact]
    public async Task Navigation_and_counts_only_include_permitted_libraries()
    {
        await using var host = await StartAsync();
        host.Access.LibraryIds = new HashSet<int> { 2 };

        using var root = await GetJsonAsync(host, "/opds/v2");
        var counts = root.RootElement.GetProperty("navigation").EnumerateArray()
            .ToDictionary(n => n.GetProperty("title").GetString()!, n => n.GetProperty("properties").GetProperty("numberOfItems").GetInt32());
        Assert.Equal(1, counts["Libraries"]);
        Assert.Equal(0, counts["Authors"]);
        Assert.Equal(0, counts["Series"]);
        Assert.Equal(1, counts["Tags"]);
        Assert.Equal(1, counts["Languages"]);

        using var libraries = await GetJsonAsync(host, "/opds/v2/libraries");
        var titles = libraries.RootElement.GetProperty("navigation").EnumerateArray().Select(n => n.GetProperty("title").GetString()).ToList();
        Assert.Equal(["Archive"], titles);

        using var tags = await GetJsonAsync(host, "/opds/v2/tags");
        var adventure = tags.RootElement.GetProperty("navigation").EnumerateArray().Single();
        Assert.Equal("Adventure", adventure.GetProperty("title").GetString());
        Assert.Equal(1, adventure.GetProperty("properties").GetProperty("numberOfItems").GetInt32());
    }

    [Fact]
    public async Task Hidden_navigation_entries_are_not_found()
    {
        await using var host = await StartAsync();
        host.Access.LibraryIds = new HashSet<int> { 2 };
        var (writer, series) = await IdsAsync(host);

        using var contributor = await host.Client.GetAsync(new Uri($"/opds/v2/contributors/{writer}", UriKind.Relative), Token);
        using var seriesFeed = await host.Client.GetAsync(new Uri($"/opds/v2/series/{series}", UriKind.Relative), Token);
        using var language = await host.Client.GetAsync(new Uri("/opds/v2/languages/en_GB", UriKind.Relative), Token);

        Assert.Equal(HttpStatusCode.NotFound, contributor.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, seriesFeed.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, language.StatusCode);
    }

    [Theory]
    [InlineData(false, HttpStatusCode.Forbidden)]
    [InlineData(true, HttpStatusCode.Unauthorized)]
    public async Task Resources_in_other_libraries_are_denied(bool anonymous, HttpStatusCode expected)
    {
        await using var host = await StartAsync();
        host.Access.LibraryIds = new HashSet<int> { 2 };
        host.Access.IsAnonymous = anonymous;

        foreach (var path in new[] { "/opds/v2/libraries/1", "/opds/v2/publications/1", "/opds/v2/publications/1/files/1", "/opds/v2/publications/1/images/cover" })
        {
            using var response = await host.Client.GetAsync(new Uri(path, UriKind.Relative), Token);
            Assert.Equal(expected, response.StatusCode);
        }
    }

    [Fact]
    public async Task Forbidden_responses_are_problem_details()
    {
        await using var host = await StartAsync();
        host.Access.LibraryIds = new HashSet<int>();

        using var response = await host.Client.GetAsync(new Uri("/opds/v2/publications/1", UriKind.Relative), Token);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }

    [Theory]
    [InlineData("/opds/v2/libraries/99")]
    [InlineData("/opds/v2/publications/99")]
    [InlineData("/opds/v2/publications/99/files/1")]
    [InlineData("/opds/v2/publications/99/images/cover")]
    public async Task Unknown_resources_remain_not_found(string path)
    {
        await using var host = await StartAsync();
        host.Access.LibraryIds = new HashSet<int> { 2 };

        using var response = await host.Client.GetAsync(new Uri(path, UriKind.Relative), Token);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Publication_documents_only_list_files_in_permitted_libraries()
    {
        await using var host = await StartAsync();
        await host.SeedAsync(async db =>
        {
            var archive = await db.Libraries.SingleAsync(l => l.Name == "Archive");
            archive.IsOffline = false;
            var book = await db.Publications.SingleAsync(p => p.Title == "The Lantern Keeper");
            db.LibraryFiles.Add(new Data.Entities.LibraryFile
            {
                Library = archive,
                Publication = book,
                RelativePath = "copy.epub",
                MediaType = "application/epub+zip",
                Length = 10,
                LastModified = Seed.Time,
            });
        });
        host.Access.LibraryIds = new HashSet<int> { 2 };

        using var document = await GetJsonAsync(host, "/opds/v2/publications/1");

        var acquisitions = document.RootElement.GetProperty("links").EnumerateArray()
            .Where(l => l.GetProperty("rel").GetString()!.StartsWith("http://opds-spec.org/acquisition", StringComparison.Ordinal))
            .Select(l => l.GetProperty("href").GetString())
            .ToList();
        Assert.Single(acquisitions);
        Assert.DoesNotContain("/files/1", acquisitions[0], StringComparison.Ordinal);
    }

    private static async Task<(int Writer, int Series)> IdsAsync(OpdsTestHost host)
    {
        await using var scope = host.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<OpdsyDbContext>();
        var writer = await db.Contributors.Where(c => c.Name == "Ada Quill").Select(c => c.Id).SingleAsync(Token);
        var series = await db.Series.Select(s => s.Id).SingleAsync(Token);
        return (writer, series);
    }

    private static async Task<JsonDocument> GetJsonAsync(OpdsTestHost host, string path)
    {
        using var response = await host.Client.GetAsync(new Uri(path, UriKind.Relative), Token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return JsonDocument.Parse(await response.Content.ReadAsStringAsync(Token));
    }

    private static async Task<OpdsTestHost> StartAsync()
    {
        var host = await OpdsTestHost.StartAsync();
        await StandardCatalogue.SeedAsync(host);
        return host;
    }
}
