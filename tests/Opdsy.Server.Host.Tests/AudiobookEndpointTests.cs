using System.IO.Compression;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Opdsy.Server.Testing;

namespace Opdsy.Server.Host.Tests;

public sealed class AudiobookEndpointTests
{
    private const string Admin = "admin";
    private const string AdminPassword = "correct horse battery";
    private const string Audiobook = "application/audiobook+json";
    private const string Package = "application/audiobook+zip";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Scanned_audiobooks_serve_manifests_samples_tracks_and_packages()
    {
        using var books = new TestDirectory("opdsy-host-audio-");
        var root = books.Combine("audio");
        new AudioBuilder { Title = "Opening", Album = "Long Listen", Artist = "Lou Author", TrackNumber = 1, LowBitrate = true, Frames = 5_000 }.WriteTo(Path.Combine(root, "Long Listen", "01.mp3"));
        new AudioBuilder { Title = "Closing", Album = "Long Listen", Artist = "Lou Author", TrackNumber = 2, LowBitrate = true, Frames = 5_000 }.WriteTo(Path.Combine(root, "Long Listen", "02.mp3"));
        var m4b = new M4bBuilder { Title = "Chaptered", Album = "Chaptered", Artist = "Mo Author", DurationSeconds = 900 };
        m4b.Chapters.Add(("Prologue", 0));
        m4b.Chapters.Add(("Middle", 450.5));
        m4b.WriteTo(Path.Combine(root, "chaptered.m4b"));
        await using var factory = new OpdsyServerFactory(new Dictionary<string, string?>
        {
            ["Opdsy:Setup:AdminUser"] = Admin,
            ["Opdsy:Setup:AdminPassword"] = AdminPassword,
            ["Opdsy:BooksDirectory"] = books.Path,
            ["Opdsy:Scanning:WatcherEnabled"] = "false",
            ["Opdsy:Libraries:0:Name"] = "Audio",
            ["Opdsy:Libraries:0:Path"] = "audio",
        });
        using var admin = factory.CreateClient(Admin, AdminPassword);

        var publications = await FormatEndpointTests.WaitForPublicationsAsync(admin, 2);
        var byTitle = publications.EnumerateArray().ToDictionary(p => p.GetProperty("metadata").GetProperty("title").GetString()!, p => p);
        var listen = Links(byTitle["Long Listen"]);
        var chaptered = Links(byTitle["Chaptered"]);

        using var manifest = await GetJsonAsync(admin, listen[Audiobook], Audiobook);
        var order = manifest.RootElement.GetProperty("readingOrder").EnumerateArray().ToList();
        Assert.Equal(2, order.Count);
        Assert.InRange(manifest.RootElement.GetProperty("metadata").GetProperty("duration").GetDouble(), 359, 361);
        Assert.Equal(["Opening", "Closing"], manifest.RootElement.GetProperty("toc").EnumerateArray().Select(t => t.GetProperty("title").GetString()));

        using var trackRequest = new HttpRequestMessage(HttpMethod.Get, new Uri(order[1].GetProperty("href").GetString()!));
        trackRequest.Headers.Range = new RangeHeaderValue(100, 199);
        using var track = await admin.SendAsync(trackRequest, Token);
        Assert.Equal(HttpStatusCode.PartialContent, track.StatusCode);
        Assert.Equal("audio/mpeg", track.Content.Headers.ContentType?.MediaType);
        Assert.Equal(100, (await track.Content.ReadAsByteArrayAsync(Token)).Length);

        using var sample = await GetJsonAsync(admin, listen["sample"], Audiobook);
        var sampleOrder = sample.RootElement.GetProperty("readingOrder").EnumerateArray().ToList();
        var trimmed = sampleOrder[1];
        Assert.InRange(sample.RootElement.GetProperty("metadata").GetProperty("duration").GetDouble(), 300, 300.1);
        using var excerpt = await admin.GetAsync(new Uri(trimmed.GetProperty("href").GetString()!), Token);
        var excerptBytes = await excerpt.Content.ReadAsByteArrayAsync(Token);
        Assert.Equal(HttpStatusCode.OK, excerpt.StatusCode);
        Assert.InRange(excerptBytes.Length, 1, new FileInfo(Path.Combine(root, "Long Listen", "02.mp3")).Length - 1);

        await AssertPackageAsync(admin, listen[Package]);

        using var chapters = await GetJsonAsync(admin, chaptered[Audiobook], Audiobook);
        Assert.EndsWith("#t=450.5", chapters.RootElement.GetProperty("toc")[1].GetProperty("href").GetString(), StringComparison.Ordinal);
        Assert.False(chaptered.ContainsKey("sample"));
        Assert.False(chaptered.ContainsKey(Package));
    }

    private static async Task AssertPackageAsync(HttpClient admin, string url)
    {
        using var package = await admin.GetAsync(new Uri(url), Token);
        var packageBytes = await package.Content.ReadAsByteArrayAsync(Token);
        await using (var zip = new ZipArchive(new MemoryStream(packageBytes), ZipArchiveMode.Read))
        {
            Assert.Equal(3, zip.Entries.Count);
            foreach (var entry in zip.Entries)
            {
                await using var content = await entry.OpenAsync(Token);
                await content.CopyToAsync(Stream.Null, Token);
            }
        }

        using var resume = new HttpRequestMessage(HttpMethod.Get, new Uri(url));
        resume.Headers.Range = new RangeHeaderValue(packageBytes.Length / 3, null);
        using var resumed = await admin.SendAsync(resume, Token);
        Assert.Equal(HttpStatusCode.PartialContent, resumed.StatusCode);
        Assert.Equal(packageBytes[(packageBytes.Length / 3)..], await resumed.Content.ReadAsByteArrayAsync(Token));
    }

    private static Dictionary<string, string> Links(JsonElement publication) =>
        publication.GetProperty("links").EnumerateArray()
            .Where(l => l.GetProperty("type").GetString() is Audiobook or Package)
            .ToDictionary(
                l => l.GetProperty("rel").GetString() == "http://opds-spec.org/acquisition/sample" ? "sample" : l.GetProperty("type").GetString()!,
                l => l.GetProperty("href").GetString()!);

    private static async Task<JsonDocument> GetJsonAsync(HttpClient client, string url, string accept)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(url));
        request.Headers.Accept.ParseAdd(accept);
        using var response = await client.SendAsync(request, Token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return JsonDocument.Parse(await response.Content.ReadAsStringAsync(Token));
    }
}
