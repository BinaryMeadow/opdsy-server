using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Xml.Linq;
using Opdsy.Server.Testing;

namespace Opdsy.Server.Host.Tests;

public sealed class PageEndpointTests
{
    private const string Admin = "admin";
    private const string AdminPassword = "correct horse battery";

    private static readonly string[] StreamTypes = ["image/jpeg", "image/png"];

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Comic_pages_are_streamed_resized_and_described_by_a_divina_manifest()
    {
        using var books = new TestDirectory("opdsy-host-pages-");
        var root = books.Combine("comics");
        Directory.CreateDirectory(root);
        var comic = ComicBuilder.WithPages(ComicFormat.Zip, "01.png", "02.png", "03.png");
        comic.Entries[2] = ("03.png", TestImages.Png(400, 300));
        comic.WriteTo(Path.Combine(root, "comic.cbz"));
        await using var factory = new OpdsyServerFactory(new Dictionary<string, string?>
        {
            ["Opdsy:Setup:AdminUser"] = Admin,
            ["Opdsy:Setup:AdminPassword"] = AdminPassword,
            ["Opdsy:BooksDirectory"] = books.Path,
            ["Opdsy:Scanning:WatcherEnabled"] = "false",
            ["Opdsy:Libraries:0:Name"] = "Comics",
            ["Opdsy:Libraries:0:Path"] = "comics",
        });
        using var admin = factory.CreateClient(Admin, AdminPassword);

        var publication = await WaitForComicAsync(admin);
        var links = publication.GetProperty("links").EnumerateArray().ToList();
        var divina = links.Single(l => l.GetProperty("type").GetString() == "application/divina+json" && l.GetProperty("rel").GetString() == "alternate").GetProperty("href").GetString()!;
        var sample = links.Single(l => l.GetProperty("rel").GetString() == "http://opds-spec.org/acquisition/sample").GetProperty("href").GetString()!;

        using var manifest = await FetchManifestAsync(admin, divina);
        var readingOrder = manifest.RootElement.GetProperty("readingOrder");
        Assert.Equal(3, readingOrder.GetArrayLength());
        Assert.Equal(41, readingOrder[1].GetProperty("width").GetInt32());
        Assert.Equal(61, readingOrder[1].GetProperty("height").GetInt32());

        var page = await admin.GetByteArrayAsync(new Uri(readingOrder[1].GetProperty("href").GetString()!), Token);
        Assert.Equal(comic.Entries[1].Data, page);

        using var resized = await admin.GetAsync(new Uri(readingOrder[2].GetProperty("href").GetString() + "?maxWidth=200"), Token);
        Assert.Equal(HttpStatusCode.OK, resized.StatusCode);
        Assert.NotNull(resized.Headers.ETag);
        Assert.Equal(160, Opdsy.Server.Metadata.Pages.ImageHeader.Read(await resized.Content.ReadAsByteArrayAsync(Token))?.Width);

        using var sampleResponse = await admin.GetAsync(new Uri(sample), Token);
        Assert.Equal(HttpStatusCode.OK, sampleResponse.StatusCode);
        using var sampleDocument = JsonDocument.Parse(await sampleResponse.Content.ReadAsStringAsync(Token));
        Assert.Equal(3, sampleDocument.RootElement.GetProperty("readingOrder").GetArrayLength());
    }

    [Fact]
    public async Task Pse_streams_webp_comics_as_jpeg_or_png_and_omits_avif_comics()
    {
        using var books = new TestDirectory("opdsy-host-pse-");
        var root = books.Combine("comics");
        Directory.CreateDirectory(root);
        var webp = new ComicBuilder();
        webp.Entries.Add(("01.webp", TestImages.Webp(120, 180)));
        webp.Entries.Add(("02.webp", TestImages.Webp(1200, 1800)));
        webp.WriteTo(Path.Combine(root, "webp.cbz"));
        ComicBuilder.WithPages(ComicFormat.Zip, "01.png", "02.avif").WriteTo(Path.Combine(root, "avif.cbz"));
        await using var factory = new OpdsyServerFactory(new Dictionary<string, string?>
        {
            ["Opdsy:Setup:AdminUser"] = Admin,
            ["Opdsy:Setup:AdminPassword"] = AdminPassword,
            ["Opdsy:BooksDirectory"] = books.Path,
            ["Opdsy:Scanning:WatcherEnabled"] = "false",
            ["Opdsy:Libraries:0:Name"] = "Comics",
            ["Opdsy:Libraries:0:Path"] = "comics",
        });
        using var admin = factory.CreateClient(Admin, AdminPassword);

        await WaitForComicAsync(admin, 2);
        var webpEntry = await FetchAtomEntryAsync(admin, "webp");
        var avifEntry = await FetchAtomEntryAsync(admin, "avif");

        XNamespace atom = "http://www.w3.org/2005/Atom";
        XNamespace pse = "http://vaemendis.net/opds-pse/ns";
        const string streamRel = "http://vaemendis.net/opds-pse/stream";
        Assert.DoesNotContain(avifEntry.Elements(atom + "link"), l => (string?)l.Attribute("rel") == streamRel);
        var stream = Assert.Single(webpEntry.Elements(atom + "link"), l => (string?)l.Attribute("rel") == streamRel);
        Assert.Equal("2", (string?)stream.Attribute(pse + "count"));
        var template = (string)stream.Attribute("href")!;

        await AssertStreamedAsync(admin, template, 0, 1080, 120);
        await AssertStreamedAsync(admin, template, 1, 320, 320);
        await AssertStreamedAsync(admin, template, 1, 2560, 1200);
        using var beyond = await admin.GetAsync(new Uri(template.Replace("{pageNumber}", "2", StringComparison.Ordinal).Replace("{maxWidth}", "1080", StringComparison.Ordinal)), Token);
        Assert.Equal(HttpStatusCode.NotFound, beyond.StatusCode);
    }

    private static async Task AssertStreamedAsync(HttpClient client, string template, int page, int width, int expected)
    {
        var href = template.Replace("{pageNumber}", page.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal).Replace("{maxWidth}", width.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal);
        using var response = await client.GetAsync(new Uri(href), Token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains(response.Content.Headers.ContentType?.MediaType, StreamTypes);
        var header = Opdsy.Server.Metadata.Pages.ImageHeader.Read(await response.Content.ReadAsByteArrayAsync(Token));
        Assert.Equal(response.Content.Headers.ContentType?.MediaType, header?.MediaType);
        Assert.Equal(expected, header?.Width);
    }

    private static async Task<XElement> FetchAtomEntryAsync(HttpClient client, string title)
    {
        var self = await FindSelfAsync(client, title);
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(self.Replace("/opds/v2/", "/opds/v1.2/", StringComparison.Ordinal)));
        request.Headers.Accept.ParseAdd("application/atom+xml");
        using var response = await client.SendAsync(request, Token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return XElement.Parse(await response.Content.ReadAsStringAsync(Token));
    }

    private static async Task<string> FindSelfAsync(HttpClient client, string title)
    {
        var publication = (await PublicationsAsync(client)).Single(p => p.GetProperty("metadata").GetProperty("title").GetString() == title);
        return publication.GetProperty("links").EnumerateArray().First(l => l.GetProperty("rel").GetString() == "self").GetProperty("href").GetString()!;
    }

    private static async Task<List<JsonElement>> PublicationsAsync(HttpClient client)
    {
        using var libraries = await client.GetAsync(new Uri("/opds/v2/libraries", UriKind.Relative), Token);
        if (libraries.StatusCode != HttpStatusCode.OK)
        {
            return [];
        }

        using var navigation = JsonDocument.Parse(await libraries.Content.ReadAsStringAsync(Token));
        var items = navigation.RootElement.GetProperty("navigation");
        if (items.GetArrayLength() == 0)
        {
            return [];
        }

        var feed = await client.GetStringAsync(new Uri(items[0].GetProperty("href").GetString()!), Token);
        using var document = JsonDocument.Parse(feed);
        return document.RootElement.TryGetProperty("publications", out var publications)
            ? [.. publications.EnumerateArray().Select(p => p.Clone())]
            : [];
    }

    private static async Task<JsonDocument> FetchManifestAsync(HttpClient client, string href)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(href));
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/divina+json"));
        using var response = await client.SendAsync(request, Token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/divina+json", response.Content.Headers.ContentType?.MediaType);
        return JsonDocument.Parse(await response.Content.ReadAsStringAsync(Token));
    }

    private static async Task<JsonElement> WaitForComicAsync(HttpClient client, int count = 1)
    {
        for (var attempt = 0; attempt < 200; attempt++)
        {
            var publications = await PublicationsAsync(client);
            if (publications.Count >= count)
            {
                return publications[0];
            }

            await Task.Delay(100, Token);
        }

        throw new TimeoutException("The library was not scanned in time.");
    }
}
