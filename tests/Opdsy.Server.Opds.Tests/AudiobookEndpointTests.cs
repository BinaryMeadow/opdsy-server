using System.IO.Compression;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Opdsy.Server.Data;
using Opdsy.Server.Data.Entities;

namespace Opdsy.Server.Opds.Tests;

public sealed class AudiobookEndpointTests
{
    private const string Audiobook = "application/audiobook+json";
    private const string Package = "application/audiobook+zip";
    private const string SampleRel = "http://opds-spec.org/acquisition/sample";
    private const string Base = "/opds/v2/publications/";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Audiobook_publications_link_a_manifest_a_sample_and_a_package()
    {
        await using var host = await StartAsync();

        using var tracks = await GetJsonAsync(host, Base + "1");
        using var single = await GetJsonAsync(host, Base + "2");
        using var book = await GetJsonAsync(host, Base + "3");
        var links = tracks.RootElement.GetProperty("links").EnumerateArray().ToList();
        var package = links.Single(l => l.GetProperty("type").GetString() == Package);
        var acquisitions = package.GetProperty("properties").GetProperty("indirectAcquisition").EnumerateArray().Select(a => a.GetProperty("type").GetString());

        Assert.Equal("http://localhost/opds/v2/publications/1/audiobook", links.Single(l => l.GetProperty("rel").GetString() == "alternate" && l.GetProperty("type").GetString() == Audiobook).GetProperty("href").GetString());
        Assert.Equal(Audiobook, links.Single(l => l.GetProperty("rel").GetString() == SampleRel).GetProperty("type").GetString());
        Assert.Equal("http://opds-spec.org/acquisition/open-access", package.GetProperty("rel").GetString());
        Assert.Equal("http://localhost/opds/v2/publications/1/audiobook/package", package.GetProperty("href").GetString());
        Assert.Equal(["audio/mpeg"], acquisitions);
        Assert.Equal(3, links.Count(l => l.GetProperty("type").GetString() == "audio/mpeg"));
        var singleLinks = single.RootElement.GetProperty("links").EnumerateArray().ToList();
        Assert.Contains(singleLinks, l => l.GetProperty("type").GetString() == Audiobook);
        Assert.DoesNotContain(singleLinks, l => l.GetProperty("rel").GetString() == SampleRel);
        Assert.DoesNotContain(singleLinks, l => l.GetProperty("type").GetString() == Package);
        Assert.DoesNotContain(book.RootElement.GetProperty("links").EnumerateArray(), l => l.GetProperty("type").GetString() == Audiobook);
    }

    [Fact]
    public async Task Manifest_lists_tracks_with_durations_and_a_track_title_toc()
    {
        await using var host = await StartAsync();

        using var response = await SendAsync(host, Base + "1/audiobook", Audiobook);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Token));
        var root = document.RootElement;
        var metadata = root.GetProperty("metadata");
        var order = root.GetProperty("readingOrder").EnumerateArray().ToList();
        var toc = root.GetProperty("toc").EnumerateArray().ToList();
        var links = root.GetProperty("links").EnumerateArray().ToList();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(Audiobook, response.Content.Headers.ContentType?.MediaType);
        Assert.Equal("https://readium.org/webpub-manifest/profiles/audiobook", metadata.GetProperty("conformsTo").GetString());
        Assert.Equal("http://schema.org/Audiobook", metadata.GetProperty("@type").GetString());
        Assert.Equal(470, metadata.GetProperty("duration").GetDouble());
        Assert.Equal("Ann Author", metadata.GetProperty("author")[0].GetProperty("name").GetString());
        Assert.Equal("Ned Narrator", metadata.GetProperty("narrator")[0].GetProperty("name").GetString());
        Assert.Equal(3, order.Count);
        Assert.Equal("http://localhost/opds/v2/publications/1/files/1", order[0].GetProperty("href").GetString());
        Assert.Equal("audio/mpeg", order[0].GetProperty("type").GetString());
        Assert.Equal(120, order[0].GetProperty("duration").GetDouble());
        Assert.Equal(64, order[0].GetProperty("bitrate").GetInt32());
        Assert.Equal("Track 1", order[0].GetProperty("title").GetString());
        Assert.False(order[2].TryGetProperty("title", out _));
        Assert.Equal(["Track 1", "Track 2", "Track 3"], toc.Select(t => t.GetProperty("title").GetString()));
        Assert.Equal(["self", "alternate", "cover"], links.Select(l => l.GetProperty("rel").GetString()));

        using var conditional = new HttpRequestMessage(HttpMethod.Get, new Uri(Base + "1/audiobook", UriKind.Relative));
        conditional.Headers.IfNoneMatch.Add(response.Headers.ETag!);
        using var notModified = await host.Client.SendAsync(conditional, Token);
        Assert.Equal(HttpStatusCode.NotModified, notModified.StatusCode);
    }

    [Fact]
    public async Task Chapters_map_to_tracks_with_media_fragments()
    {
        await using var host = await StartAsync();
        var state = host.Services.GetRequiredService<AudiobookFakeState>();
        state.Chapters[1] = [new("Opening", 0), new("Second half", 130), new("Finale", 300.25), new("   ", 10)];
        state.Chapters[2] = [new("Prologue", 0), new("Part One", 125.5), new("Past the end", 700)];

        using var multi = await GetJsonAsync(host, Base + "1/audiobook", Audiobook);
        using var single = await GetJsonAsync(host, Base + "2/audiobook", Audiobook);
        var multiToc = multi.RootElement.GetProperty("toc").EnumerateArray().Select(t => (t.GetProperty("title").GetString(), t.GetProperty("href").GetString())).ToList();
        var singleToc = single.RootElement.GetProperty("toc").EnumerateArray().Select(t => (t.GetProperty("title").GetString(), t.GetProperty("href").GetString())).ToList();

        Assert.Equal(
            [
                ("Opening", "http://localhost/opds/v2/publications/1/files/1"),
                ("Second half", "http://localhost/opds/v2/publications/1/files/2#t=10"),
                ("Finale", "http://localhost/opds/v2/publications/1/files/3#t=30.25"),
            ],
            multiToc);
        Assert.Equal(
            [
                ("Prologue", "http://localhost/opds/v2/publications/2/files/4"),
                ("Part One", "http://localhost/opds/v2/publications/2/files/4#t=125.5"),
            ],
            singleToc);
    }

    [Fact]
    public async Task Manifest_requires_the_exact_type_access_and_an_audiobook()
    {
        await using var host = await StartAsync();

        using var html = await SendAsync(host, Base + "1/audiobook", "text/html");
        using var epub = await SendAsync(host, Base + "3/audiobook", Audiobook);
        using var absent = await SendAsync(host, Base + "99/audiobook", Audiobook);
        using var hidden = await SendAsync(host, Base + "4/audiobook", Audiobook);
        host.Access.LibraryIds = new HashSet<int>();
        using var denied = await SendAsync(host, Base + "4/audiobook", Audiobook);

        Assert.Equal(HttpStatusCode.NotAcceptable, html.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, epub.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, absent.StatusCode);
        Assert.Equal(HttpStatusCode.OK, hidden.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
    }

    [Fact]
    public async Task Sample_trims_the_track_crossing_five_minutes()
    {
        await using var host = await StartAsync();

        using var document = await GetJsonAsync(host, Base + "1/audiobook/sample", Audiobook);
        var order = document.RootElement.GetProperty("readingOrder").EnumerateArray().ToList();
        var bytes = await File.ReadAllBytesAsync(host.Directory.Combine("books", "audio", "book", "03.mp3"), Token);

        Assert.Equal(300, document.RootElement.GetProperty("metadata").GetProperty("duration").GetDouble());
        Assert.Equal("http://localhost/opds/v2/publications/1/audiobook/sample", document.RootElement.GetProperty("links")[0].GetProperty("href").GetString());
        Assert.Equal("http://localhost/opds/v2/publications/1/audiobook/sample/tracks/2", order[2].GetProperty("href").GetString());
        Assert.Equal(30, order[2].GetProperty("duration").GetDouble());

        using var track = await SendAsync(host, Base + "1/audiobook/sample/tracks/2", "audio/mpeg");
        var body = await track.Content.ReadAsByteArrayAsync(Token);
        Assert.Equal(HttpStatusCode.OK, track.StatusCode);
        Assert.Equal("audio/mpeg", track.Content.Headers.ContentType?.MediaType);
        Assert.Equal([.. bytes[..10], .. bytes[20..120]], body);

        using var ranged = new HttpRequestMessage(HttpMethod.Get, new Uri(Base + "1/audiobook/sample/tracks/2", UriKind.Relative));
        ranged.Headers.Range = new RangeHeaderValue(5, 14);
        using var partial = await host.Client.SendAsync(ranged, Token);
        Assert.Equal(HttpStatusCode.PartialContent, partial.StatusCode);
        Assert.Equal(body[5..15], await partial.Content.ReadAsByteArrayAsync(Token));

        using var conditional = new HttpRequestMessage(HttpMethod.Get, new Uri(Base + "1/audiobook/sample/tracks/2", UriKind.Relative));
        conditional.Headers.IfNoneMatch.Add(track.Headers.ETag!);
        using var notModified = await host.Client.SendAsync(conditional, Token);
        Assert.Equal(HttpStatusCode.NotModified, notModified.StatusCode);

        using var wrong = await SendAsync(host, Base + "1/audiobook/sample/tracks/1", "audio/mpeg");
        using var html = await SendAsync(host, Base + "1/audiobook/sample/tracks/2", "text/html");
        using var epub = await SendAsync(host, Base + "3/audiobook/sample/tracks/0", "audio/mpeg");
        Assert.Equal(HttpStatusCode.NotFound, wrong.StatusCode);
        Assert.Equal(HttpStatusCode.NotAcceptable, html.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, epub.StatusCode);
    }

    [Fact]
    public async Task Short_audiobooks_sample_everything_and_long_m4b_books_have_no_sample()
    {
        await using var host = await StartAsync();

        using var whole = await GetJsonAsync(host, Base + "5/audiobook/sample", Audiobook);
        using var m4b = await SendAsync(host, Base + "2/audiobook/sample", Audiobook);
        using var m4bTrack = await SendAsync(host, Base + "2/audiobook/sample/tracks/0", "audio/mp4");
        using var epub = await SendAsync(host, Base + "3/audiobook/sample", Audiobook);

        Assert.Equal(2, whole.RootElement.GetProperty("readingOrder").GetArrayLength());
        Assert.Equal(90, whole.RootElement.GetProperty("metadata").GetProperty("duration").GetDouble());
        Assert.Equal(HttpStatusCode.NotFound, m4b.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, m4bTrack.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, epub.StatusCode);
    }

    [Fact]
    public async Task Package_is_a_stored_zip_with_the_manifest_and_every_track()
    {
        await using var host = await StartAsync();
        host.Services.GetRequiredService<AudiobookFakeState>().Chapters[1] = [new("Opening", 0), new("Second half", 130)];

        using var response = await SendAsync(host, Base + "1/audiobook/package", Package);
        var body = await response.Content.ReadAsByteArrayAsync(Token);
        await using var zip = new ZipArchive(new MemoryStream(body), ZipArchiveMode.Read);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(Package, response.Content.Headers.ContentType?.MediaType);
        Assert.Equal("Listen Well.audiobook", response.Content.Headers.ContentDisposition?.FileNameStar ?? response.Content.Headers.ContentDisposition?.FileName?.Trim('"'));
        Assert.Equal(body.Length, response.Content.Headers.ContentLength);
        Assert.Equal(["manifest.json", "audio/001-01.mp3", "audio/002-02.mp3", "audio/003-03.mp3"], zip.Entries.Select(e => e.FullName));
        Assert.All(zip.Entries, e => Assert.Equal(e.Length, e.CompressedLength));
        for (var i = 1; i <= 3; i++)
        {
            var expected = await File.ReadAllBytesAsync(host.Directory.Combine("books", "audio", "book", $"0{i}.mp3"), Token);
            Assert.Equal(expected, await ReadEntryAsync(zip.Entries[i]));
        }

        using var manifest = JsonDocument.Parse(await ReadEntryAsync(zip.Entries[0]));
        var order = manifest.RootElement.GetProperty("readingOrder").EnumerateArray().Select(o => o.GetProperty("href").GetString());
        Assert.Equal(["audio/001-01.mp3", "audio/002-02.mp3", "audio/003-03.mp3"], order);
        Assert.Equal("audio/002-02.mp3#t=10", manifest.RootElement.GetProperty("toc")[1].GetProperty("href").GetString());
        Assert.False(manifest.RootElement.TryGetProperty("links", out _));
    }

    [Fact]
    public async Task Package_resumes_byte_for_byte_and_honours_validators()
    {
        await using var host = await StartAsync();

        using var full = await SendAsync(host, Base + "1/audiobook/package", Package);
        var body = await full.Content.ReadAsByteArrayAsync(Token);
        var middle = body.Length / 2;
        using var resume = new HttpRequestMessage(HttpMethod.Get, new Uri(Base + "1/audiobook/package", UriKind.Relative));
        resume.Headers.Range = new RangeHeaderValue(middle, null);
        resume.Headers.IfRange = new RangeConditionHeaderValue(full.Headers.ETag!);
        using var partial = await host.Client.SendAsync(resume, Token);
        using var headRequest = new HttpRequestMessage(HttpMethod.Head, new Uri(Base + "1/audiobook/package", UriKind.Relative));
        using var head = await host.Client.SendAsync(headRequest, Token);
        using var beyond = new HttpRequestMessage(HttpMethod.Get, new Uri(Base + "1/audiobook/package", UriKind.Relative));
        beyond.Headers.Range = new RangeHeaderValue(body.Length + 10, null);
        using var unsatisfiable = await host.Client.SendAsync(beyond, Token);
        using var conditional = new HttpRequestMessage(HttpMethod.Get, new Uri(Base + "1/audiobook/package", UriKind.Relative));
        conditional.Headers.IfNoneMatch.Add(full.Headers.ETag!);
        using var notModified = await host.Client.SendAsync(conditional, Token);

        Assert.Equal(HttpStatusCode.PartialContent, partial.StatusCode);
        Assert.Equal(body[middle..], await partial.Content.ReadAsByteArrayAsync(Token));
        Assert.Equal(body.Length, head.Content.Headers.ContentLength);
        Assert.Equal(full.Headers.ETag, head.Headers.ETag);
        Assert.Equal(HttpStatusCode.RequestedRangeNotSatisfiable, unsatisfiable.StatusCode);
        Assert.Equal(HttpStatusCode.NotModified, notModified.StatusCode);
    }

    [Fact]
    public async Task Package_is_unavailable_while_tracks_change()
    {
        await using var host = await StartAsync();
        host.Services.GetRequiredService<AudiobookFakeState>().Unchecked[2] = true;

        using var missing = await SendAsync(host, Base + "1/audiobook/package", Package);
        host.Services.GetRequiredService<AudiobookFakeState>().Unchecked.Clear();
        await File.AppendAllTextAsync(host.Directory.Combine("books", "audio", "book", "01.mp3"), "grown", Token);
        using var changed = await SendAsync(host, Base + "1/audiobook/package", Package);
        using var html = await SendAsync(host, Base + "1/audiobook/package", "text/html");

        Assert.Equal(HttpStatusCode.ServiceUnavailable, missing.StatusCode);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, changed.StatusCode);
        Assert.Equal(HttpStatusCode.NotAcceptable, html.StatusCode);
    }

    private static async Task<byte[]> ReadEntryAsync(ZipArchiveEntry entry)
    {
        await using var stream = await entry.OpenAsync(Token);
        using var copy = new MemoryStream();
        await stream.CopyToAsync(copy, Token);
        return copy.ToArray();
    }

    private static async Task<HttpResponseMessage> SendAsync(OpdsTestHost host, string path, string accept)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(path, UriKind.Relative));
        request.Headers.Accept.ParseAdd(accept);
        return await host.Client.SendAsync(request, Token);
    }

    private static async Task<JsonDocument> GetJsonAsync(OpdsTestHost host, string path, string accept = "application/opds-publication+json")
    {
        using var response = await SendAsync(host, path, accept);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return JsonDocument.Parse(await response.Content.ReadAsStringAsync(Token));
    }

    private static async Task<OpdsTestHost> StartAsync()
    {
        var host = await OpdsTestHost.StartAsync();
        await host.SeedAsync(db =>
        {
            var audio = Seed.Library(db, "Audio", host.Directory.Combine("books", "audio"));
            var secret = Seed.Library(db, "Secret", host.Directory.Combine("books", "secret"));
            var listen = AudioBook(db, audio, "Listen Well", 1, "book", ("01.mp3", "audio/mpeg", 120, "Track 1"), ("02.mp3", "audio/mpeg", 150, "Track 2"), ("03.mp3", "audio/mpeg", 200, null));
            listen.Contributors.Add(new PublicationContributor { Contributor = new Contributor { Name = "Ann Author" }, Role = "author" });
            listen.Contributors.Add(new PublicationContributor { Contributor = new Contributor { Name = "Ned Narrator" }, Role = "narrator" });
            listen.Images.Add(new Image { Rel = "cover", MediaType = "image/png", Width = 10, Height = 10, CachePath = "cover.png" });
            AudioBook(db, audio, "Chaptered", 2, "m4b", ("book.m4b", "audio/mp4", 600, "Chaptered"));
            Seed.Book(db, audio, "Words", 3);
            AudioBook(db, secret, "Hidden", 4, "hidden", ("h.mp3", "audio/mpeg", 50, null));
            AudioBook(db, audio, "Short", 5, "short", ("s1.m4a", "audio/mp4", 40, null), ("s2.m4a", "audio/mp4", 50, null));
            return Task.CompletedTask;
        });
        return host;
    }

    private static Publication AudioBook(OpdsyDbContext db, Library library, string title, int number, string folder, params (string Name, string Type, double Duration, string? Title)[] tracks)
    {
        var publication = new Publication
        {
            Identifier = $"urn:uuid:00000000-0000-0000-0001-{number:D12}",
            Title = title,
            SortTitle = title,
            Modified = Seed.Time.AddMinutes(number),
            Added = Seed.Time,
            Duration = tracks.Sum(t => t.Duration),
        };
        var directory = Path.Combine(library.RootPath, folder);
        Directory.CreateDirectory(directory);
        var position = 0;
        foreach (var (name, type, duration, trackTitle) in tracks)
        {
            var content = Enumerable.Range(0, 3000 + position * 100).Select(i => (byte)((i * 13) + number + position)).ToArray();
            var path = Path.Combine(directory, name);
            File.WriteAllBytes(path, content);
            publication.Files.Add(new LibraryFile
            {
                Library = library,
                RelativePath = folder + "/" + name,
                MediaType = type,
                Length = content.Length,
                LastModified = Seed.Time,
                ContentHash = $"audio{number}-{position}",
                Position = position++,
                Duration = duration,
                Bitrate = 64,
                TrackTitle = trackTitle,
            });
        }

        db.Publications.Add(publication);
        return publication;
    }
}
