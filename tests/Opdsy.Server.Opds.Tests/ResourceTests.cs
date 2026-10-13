using System.Net;
using System.Net.Http.Headers;
using Opdsy.Server.Opds.Endpoints;

namespace Opdsy.Server.Opds.Tests;

public sealed class ResourceTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static readonly Uri Download = new("/opds/v2/publications/1/files/1", UriKind.Relative);
    private static readonly Uri Cover = new("/opds/v2/publications/1/images/cover", UriKind.Relative);

    [Fact]
    public async Task Download_serves_the_file_with_validators_and_private_caching()
    {
        await using var host = await StartAsync();

        using var response = await host.Client.GetAsync(Download, Token);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/epub+zip", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal(1001, response.Content.Headers.ContentLength);
        Assert.Equal("\"hash00001\"", response.Headers.ETag?.Tag);
        Assert.Equal(Seed.Time, response.Content.Headers.LastModified);
        Assert.Equal("bytes", Assert.Single(response.Headers.AcceptRanges));
        Assert.True(response.Headers.CacheControl?.Private);
        Assert.False(response.Headers.CacheControl?.NoStore);
        Assert.Contains("Accept", response.Headers.Vary);
        Assert.Equal("book-00001.epub", response.Content.Headers.ContentDisposition?.FileNameStar);
    }

    [Fact]
    public async Task Download_honours_range_and_if_range()
    {
        await using var host = await StartAsync();

        using var ranged = new HttpRequestMessage(HttpMethod.Get, Download);
        ranged.Headers.Range = new RangeHeaderValue(10, 19);
        ranged.Headers.IfRange = new RangeConditionHeaderValue("\"hash00001\"");
        using var partial = await host.Client.SendAsync(ranged, Token);
        Assert.Equal(HttpStatusCode.PartialContent, partial.StatusCode);
        Assert.Equal(10, (await partial.Content.ReadAsByteArrayAsync(Token)).Length);
        Assert.Equal("bytes 10-19/1001", partial.Content.Headers.ContentRange?.ToString());

        using var stale = new HttpRequestMessage(HttpMethod.Get, Download);
        stale.Headers.Range = new RangeHeaderValue(10, 19);
        stale.Headers.IfRange = new RangeConditionHeaderValue("\"other\"");
        using var whole = await host.Client.SendAsync(stale, Token);
        Assert.Equal(HttpStatusCode.OK, whole.StatusCode);
        Assert.Equal(1001, whole.Content.Headers.ContentLength);

        using var unsatisfiable = new HttpRequestMessage(HttpMethod.Get, Download);
        unsatisfiable.Headers.Range = new RangeHeaderValue(5000, 6000);
        using var rejected = await host.Client.SendAsync(unsatisfiable, Token);
        Assert.Equal(HttpStatusCode.RequestedRangeNotSatisfiable, rejected.StatusCode);
    }

    [Fact]
    public async Task Download_returns_304_for_matching_validators()
    {
        await using var host = await StartAsync();

        using var byTag = new HttpRequestMessage(HttpMethod.Get, Download);
        byTag.Headers.IfNoneMatch.Add(new EntityTagHeaderValue("\"hash00001\""));
        using var tagged = await host.Client.SendAsync(byTag, Token);
        Assert.Equal(HttpStatusCode.NotModified, tagged.StatusCode);

        using var byDate = new HttpRequestMessage(HttpMethod.Get, Download);
        byDate.Headers.IfModifiedSince = Seed.Time;
        using var dated = await host.Client.SendAsync(byDate, Token);
        Assert.Equal(HttpStatusCode.NotModified, dated.StatusCode);
    }

    [Fact]
    public async Task Head_download_returns_headers_without_a_body()
    {
        await using var host = await StartAsync();

        using var request = new HttpRequestMessage(HttpMethod.Head, Download);
        using var response = await host.Client.SendAsync(request, Token);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(1001, response.Content.Headers.ContentLength);
        Assert.Empty(await response.Content.ReadAsByteArrayAsync(Token));
    }

    [Theory]
    [InlineData("/opds/v2/publications/2/files/2")]
    [InlineData("/opds/v2/publications/1/files/2")]
    [InlineData("/opds/v2/publications/99/files/1")]
    public async Task Unavailable_files_return_404_problem_details(string path)
    {
        await using var host = await StartAsync();

        using var response = await host.Client.GetAsync(new Uri(path, UriKind.Relative), Token);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task Download_returns_404_when_the_file_has_gone_from_disk()
    {
        await using var host = await StartAsync();
        File.Delete(host.Directory.Combine("books", "fiction", "book-00001.epub"));

        using var response = await host.Client.GetAsync(Download, Token);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Images_are_served_with_validators()
    {
        await using var host = await StartAsync();

        using var response = await host.Client.GetAsync(Cover, Token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("image/png", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal(TimeSpan.FromHours(1), response.Headers.CacheControl?.MaxAge);
        Assert.True(response.Headers.CacheControl?.Private);
        var tag = response.Headers.ETag!;

        using var conditional = new HttpRequestMessage(HttpMethod.Get, Cover);
        conditional.Headers.IfNoneMatch.Add(tag);
        using var notModified = await host.Client.SendAsync(conditional, Token);
        Assert.Equal(HttpStatusCode.NotModified, notModified.StatusCode);
    }

    [Theory]
    [InlineData("/opds/v2/publications/1/images/banner")]
    [InlineData("/opds/v2/publications/3/images/cover")]
    [InlineData("/opds/v2/publications/4/images/cover")]
    [InlineData("/opds/v2/publications/99/images/thumbnail-256")]
    public async Task Missing_images_return_404(string path)
    {
        await using var host = await StartAsync();

        using var response = await host.Client.GetAsync(new Uri(path, UriKind.Relative), Token);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public void Download_tags_fall_back_to_length_and_time_for_unsafe_hashes()
    {
        var time = new DateTimeOffset(2025, 1, 1, 0, 0, 0, TimeSpan.Zero);

        Assert.Equal("\"abc-123\"", ResourceHandlers.DownloadTag(new ResolvedPublicationFile(1, "x", "t", "x", 5, time, "abc-123")).Tag.ToString());
        Assert.Equal($"\"5-{time.UtcTicks}\"", ResourceHandlers.DownloadTag(new ResolvedPublicationFile(1, "x", "t", "x", 5, time, null)).Tag.ToString());
        Assert.Equal($"\"5-{time.UtcTicks}\"", ResourceHandlers.DownloadTag(new ResolvedPublicationFile(1, "x", "t", "x", 5, time, "a\"b")).Tag.ToString());
    }

    private static async Task<OpdsTestHost> StartAsync()
    {
        var host = await OpdsTestHost.StartAsync();
        await StandardCatalogue.SeedAsync(host);
        return host;
    }
}
