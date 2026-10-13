using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Opdsy.Server.Data;
using Opdsy.Server.Data.Entities;
using Opdsy.Server.Opds.Endpoints;

namespace Opdsy.Server.Opds.Tests;

public sealed class PageEndpointTests
{
    private const string ComicZip = "application/vnd.comicbook+zip";
    private const string Divina = "application/divina+json";
    private const string SampleRel = "http://opds-spec.org/acquisition/sample";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Comic_publications_link_a_divina_manifest_and_a_sample()
    {
        await using var host = await StartAsync();

        using var document = await GetJsonAsync(host, "/opds/v2/publications/1");
        var links = document.RootElement.GetProperty("links").EnumerateArray().ToList();

        var manifest = links.Single(l => l.GetProperty("rel").GetString() == "alternate" && l.GetProperty("type").GetString() == Divina);
        var sample = links.Single(l => l.GetProperty("rel").GetString() == SampleRel);
        Assert.Equal(Divina, manifest.GetProperty("type").GetString());
        Assert.Equal("http://localhost/opds/v2/publications/1/divina", manifest.GetProperty("href").GetString());
        Assert.Equal("http://localhost/opds/v2/publications/1/divina/sample", sample.GetProperty("href").GetString());
        Assert.True(links.FindIndex(l => l.GetProperty("rel").GetString() == "http://opds-spec.org/acquisition/open-access") < links.IndexOf(manifest));
        using var pdf = await GetJsonAsync(host, "/opds/v2/publications/3");
        Assert.DoesNotContain(pdf.RootElement.GetProperty("links").EnumerateArray(), l => l.GetProperty("type").GetString() == Divina);
    }

    [Fact]
    public async Task Manifest_lists_every_page_with_dimensions_for_the_exact_media_type()
    {
        await using var host = await StartAsync();

        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri("/opds/v2/publications/1/divina", UriKind.Relative));
        request.Headers.Accept.ParseAdd(Divina);
        using var response = await host.Client.SendAsync(request, Token);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Token));
        var root = document.RootElement;
        var order = root.GetProperty("readingOrder").EnumerateArray().ToList();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(Divina, response.Content.Headers.ContentType?.MediaType);
        Assert.NotNull(response.Headers.ETag);
        Assert.Equal("https://readium.org/webpub-manifest/context.jsonld", root.GetProperty("@context").GetString());
        Assert.Equal("https://readium.org/webpub-manifest/profiles/divina", root.GetProperty("metadata").GetProperty("conformsTo").GetString());
        Assert.Equal("Panels", root.GetProperty("metadata").GetProperty("title").GetString());
        Assert.Equal(FakePageSource.PageCount, root.GetProperty("metadata").GetProperty("numberOfPages").GetInt32());
        Assert.Equal(FakePageSource.PageCount, order.Count);
        Assert.Equal("http://localhost/opds/v2/publications/1/pages/0", order[0].GetProperty("href").GetString());
        Assert.Equal("image/png", order[0].GetProperty("type").GetString());
        Assert.Equal(FakePageSource.WidthOf(0), order[0].GetProperty("width").GetInt32());
        Assert.Equal(600, order[0].GetProperty("height").GetInt32());
        Assert.False(order[1].TryGetProperty("width", out _));
        Assert.Equal("self", root.GetProperty("links")[0].GetProperty("rel").GetString());

        using var conditional = new HttpRequestMessage(HttpMethod.Get, new Uri("/opds/v2/publications/1/divina", UriKind.Relative));
        conditional.Headers.IfNoneMatch.Add(response.Headers.ETag!);
        using var notModified = await host.Client.SendAsync(conditional, Token);
        Assert.Equal(HttpStatusCode.NotModified, notModified.StatusCode);
    }

    [Fact]
    public async Task Manifest_accepts_the_app_header_and_rejects_unrelated_types()
    {
        await using var host = await StartAsync();

        using var app = new HttpRequestMessage(HttpMethod.Get, new Uri("/opds/v2/publications/1/divina", UriKind.Relative));
        app.Headers.TryAddWithoutValidation("Accept", "application/divina+json, application/webpub+json;q=0.9, application/json;q=0.8, */*;q=0.5");
        using var accepted = await host.Client.SendAsync(app, Token);
        using var other = new HttpRequestMessage(HttpMethod.Get, new Uri("/opds/v2/publications/1/divina", UriKind.Relative));
        other.Headers.Accept.ParseAdd("text/html");
        using var rejected = await host.Client.SendAsync(other, Token);

        Assert.Equal(HttpStatusCode.OK, accepted.StatusCode);
        Assert.Equal(HttpStatusCode.NotAcceptable, rejected.StatusCode);
    }

    [Fact]
    public async Task Sample_lists_ten_pages_and_records_no_progress()
    {
        await using var host = await StartAsync();

        using var document = await GetJsonAsync(host, "/opds/v2/publications/1/divina/sample");
        var root = document.RootElement;

        Assert.Equal(PageHandlers.SamplePages, root.GetProperty("readingOrder").GetArrayLength());
        Assert.Equal(PageHandlers.SamplePages, root.GetProperty("metadata").GetProperty("numberOfPages").GetInt32());
        Assert.Equal("http://localhost/opds/v2/publications/1/divina/sample", root.GetProperty("links")[0].GetProperty("href").GetString());
        await using var scope = host.Services.CreateAsyncScope();
        Assert.Equal(0, await scope.ServiceProvider.GetRequiredService<OpdsyDbContext>().ReadingProgress.CountAsync(Token));
    }

    [Fact]
    public async Task Pages_are_served_with_validators_ranges_and_head()
    {
        await using var host = await StartAsync();
        var page = new Uri("/opds/v2/publications/1/pages/2", UriKind.Relative);

        using var response = await host.Client.GetAsync(page, Token);
        var body = await response.Content.ReadAsByteArrayAsync(Token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("image/png", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal(FakePageSource.WidthOf(2), Testing.TestImages.Measure(body).Width);
        Assert.True(response.Headers.CacheControl?.Private);
        Assert.Equal(TimeSpan.FromHours(1), response.Headers.CacheControl?.MaxAge);
        Assert.EndsWith("-2-o\"", response.Headers.ETag!.Tag, StringComparison.Ordinal);
        Assert.NotNull(response.Content.Headers.LastModified);

        var requests = host.Services.GetRequiredService<FakePageSource>().Requests;
        using var conditional = new HttpRequestMessage(HttpMethod.Get, page);
        conditional.Headers.IfNoneMatch.Add(response.Headers.ETag);
        using var notModified = await host.Client.SendAsync(conditional, Token);
        Assert.Equal(HttpStatusCode.NotModified, notModified.StatusCode);
        Assert.Equal(requests, host.Services.GetRequiredService<FakePageSource>().Requests);

        using var dated = new HttpRequestMessage(HttpMethod.Get, page);
        dated.Headers.IfModifiedSince = response.Content.Headers.LastModified;
        using var datedResponse = await host.Client.SendAsync(dated, Token);
        Assert.Equal(HttpStatusCode.NotModified, datedResponse.StatusCode);

        using var ranged = new HttpRequestMessage(HttpMethod.Get, page);
        ranged.Headers.Range = new RangeHeaderValue(0, 7);
        using var partial = await host.Client.SendAsync(ranged, Token);
        Assert.Equal(HttpStatusCode.PartialContent, partial.StatusCode);
        Assert.Equal(8, (await partial.Content.ReadAsByteArrayAsync(Token)).Length);

        using var head = new HttpRequestMessage(HttpMethod.Head, page);
        using var headResponse = await host.Client.SendAsync(head, Token);
        Assert.Equal(HttpStatusCode.OK, headResponse.StatusCode);
        Assert.Empty(await headResponse.Content.ReadAsByteArrayAsync(Token));
    }

    [Fact]
    public async Task Max_width_is_normalised_and_validated()
    {
        await using var host = await StartAsync();

        using var resized = await host.Client.GetAsync(new Uri("/opds/v2/publications/1/pages/0?maxWidth=350", UriKind.Relative), Token);
        Assert.Equal(HttpStatusCode.OK, resized.StatusCode);
        Assert.Equal(320, Testing.TestImages.Measure(await resized.Content.ReadAsByteArrayAsync(Token)).Width);
        Assert.EndsWith("-0-w320\"", resized.Headers.ETag!.Tag, StringComparison.Ordinal);

        foreach (var bad in new[] { "0", "-5", "abc", "1.5", "10&maxWidth=20" })
        {
            using var response = await host.Client.GetAsync(new Uri("/opds/v2/publications/1/pages/0?maxWidth=" + bad, UriKind.Relative), Token);
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        }
    }

    [Theory]
    [InlineData("/opds/v2/publications/1/pages/99")]
    [InlineData("/opds/v2/publications/1/pages/-1")]
    [InlineData("/opds/v2/publications/2/divina")]
    [InlineData("/opds/v2/publications/2/pages/0")]
    [InlineData("/opds/v2/publications/99/divina")]
    [InlineData("/opds/v2/publications/5/divina")]
    [InlineData("/opds/v2/publications/5/pages/0")]
    public async Task Missing_pages_and_publications_without_pages_return_404(string path)
    {
        await using var host = await StartAsync();
        host.Services.GetRequiredService<FakePageSource>().Unreadable.Add(5);

        using var response = await host.Client.GetAsync(new Uri(path, UriKind.Relative), Token);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Theory]
    [InlineData("/opds/v2/publications/4/divina")]
    [InlineData("/opds/v2/publications/4/divina/sample")]
    [InlineData("/opds/v2/publications/4/pages/0")]
    [InlineData("/opds/v2/publications/4/pages/0?maxWidth=320")]
    public async Task Forbidden_users_never_receive_page_bytes(string path)
    {
        await using var host = await StartAsync();
        host.Access.LibraryIds = new HashSet<int> { 1 };

        using var forbidden = await host.Client.GetAsync(new Uri(path, UriKind.Relative), Token);
        host.Access.IsAnonymous = true;
        using var anonymous = await host.Client.GetAsync(new Uri(path, UriKind.Relative), Token);

        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
        Assert.Equal("application/problem+json", forbidden.Content.Headers.ContentType?.MediaType);
        Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);
        Assert.Equal(0, host.Services.GetRequiredService<FakePageSource>().Requests);
    }

    [Fact]
    public async Task Pdf_pages_are_streamed_without_a_divina_link()
    {
        await using var host = await StartAsync();
        host.Services.GetRequiredService<FakePageSource>().MediaType = "image/jpeg";

        using var manifest = await GetJsonAsync(host, "/opds/v2/publications/3/divina");
        using var page = await host.Client.GetAsync(new Uri("/opds/v2/publications/3/pages/0", UriKind.Relative), Token);

        Assert.Equal("image/jpeg", manifest.RootElement.GetProperty("readingOrder")[0].GetProperty("type").GetString());
        Assert.Equal(HttpStatusCode.OK, page.StatusCode);
    }

    [Fact]
    public async Task Pages_with_unacceptable_types_return_406()
    {
        await using var host = await StartAsync();
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri("/opds/v2/publications/1/pages/0", UriKind.Relative));
        request.Headers.Accept.ParseAdd("image/webp");

        using var response = await host.Client.SendAsync(request, Token);

        Assert.Equal(HttpStatusCode.NotAcceptable, response.StatusCode);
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
        await host.SeedAsync(db =>
        {
            var comics = Seed.Library(db, "Comics", host.Directory.Combine("books", "comics"));
            var secret = Seed.Library(db, "Secret", host.Directory.Combine("books", "secret"));
            Comic(db, comics, "Panels", 1, ComicZip, "panels.cbz");
            Seed.Book(db, comics, "Words", 2);
            Comic(db, comics, "Paper", 3, "application/pdf", "paper.pdf");
            Comic(db, secret, "Hidden", 4, ComicZip, "hidden.cbz");
            Comic(db, comics, "Broken", 5, ComicZip, "broken.cbz");
            return Task.CompletedTask;
        });
        return host;
    }

    private static void Comic(OpdsyDbContext db, Library library, string title, int number, string mediaType, string relative)
    {
        var publication = Seed.Book(db, library, title, number);
        var file = publication.Files.Single();
        file.MediaType = mediaType;
        file.RelativePath = relative;
        db.SaveChanges();
    }
}
