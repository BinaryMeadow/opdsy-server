using System.Net;
using System.Net.Http.Headers;
using Microsoft.Extensions.Primitives;
using Opdsy.Server.Opds.Http;

namespace Opdsy.Server.Opds.Tests;

public sealed class ContentNegotiationTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(null, true)]
    [InlineData("", true)]
    [InlineData("application/opds+json", true)]
    [InlineData("APPLICATION/OPDS+JSON", true)]
    [InlineData("application/opds+json; charset=utf-8", true)]
    [InlineData("application/json", true)]
    [InlineData("application/*", true)]
    [InlineData("*/*", true)]
    [InlineData("text/html", false)]
    [InlineData("text/html, */*;q=0.1", true)]
    [InlineData("application/opds+json;q=0", false)]
    [InlineData("application/opds+json;q=0, */*", false)]
    [InlineData("*/*;q=0", false)]
    [InlineData("application/*;q=0, application/opds+json", true)]
    [InlineData("application/json;q=0, */*", false)]
    [InlineData("application/opds+json;q=0, application/opds+json;q=0.5", true)]
    [InlineData("application/xml", false)]
    [InlineData("not a media type at all ;;;", true)]
    public void Feed_acceptance_follows_the_most_specific_range(string? accept, bool expected) =>
        Assert.Equal(expected, ContentNegotiation.Accepts(new StringValues(accept), OpdsMediaTypes.Feed));

    [Theory]
    [InlineData("application/json", false)]
    [InlineData("application/epub+zip", true)]
    [InlineData("application/*", true)]
    public void Non_json_types_only_match_their_own_ranges(string accept, bool expected) =>
        Assert.Equal(expected, ContentNegotiation.Accepts(new StringValues(accept), "application/epub+zip"));

    [Theory]
    [InlineData("/opds/v2", "text/html")]
    [InlineData("/opds/v2/publications/1", "application/opds+json")]
    [InlineData("/opds/v2/publications/1/files/1", "text/html")]
    [InlineData("/opds/v2/publications/1/images/cover", "application/json")]
    public async Task Unacceptable_requests_get_406_problem_details_with_vary(string path, string accept)
    {
        await using var host = await OpdsTestHost.StartAsync();
        await StandardCatalogue.SeedAsync(host);
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(path, UriKind.Relative));
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue(accept));

        using var response = await host.Client.SendAsync(request, Token);

        Assert.Equal(HttpStatusCode.NotAcceptable, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        Assert.Contains("Accept", response.Headers.Vary);
    }

    [Theory]
    [InlineData("/opds/v2", "application/opds+json")]
    [InlineData("/opds/v2/publications/1", "application/opds-publication+json")]
    public async Task Acceptable_requests_get_the_resource_media_type(string path, string mediaType)
    {
        await using var host = await OpdsTestHost.StartAsync();
        await StandardCatalogue.SeedAsync(host);
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(path, UriKind.Relative));
        request.Headers.TryAddWithoutValidation("Accept", "text/html;q=0.9, application/json;q=0.5");

        using var response = await host.Client.SendAsync(request, Token);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(mediaType, response.Content.Headers.ContentType?.MediaType);
        Assert.Contains("Accept", response.Headers.Vary);
    }
}
