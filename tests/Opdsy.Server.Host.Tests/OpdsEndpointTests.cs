using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Opdsy.Server.Data;
using Opdsy.Server.Testing;

namespace Opdsy.Server.Host.Tests;

public sealed class OpdsEndpointTests
{
    private const string Admin = "admin";
    private const string AdminPassword = "correct horse battery";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Catalogue_challenges_anonymous_requests_with_the_authentication_document()
    {
        await using var factory = new OpdsyServerFactory(Bootstrap());
        using var client = factory.CreateClient();

        using var response = await client.GetAsync(new Uri("/opds/v2", UriKind.Relative), Token);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("application/opds-authentication+json", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal("Basic", response.Headers.WwwAuthenticate.Single().Scheme);
        Assert.Contains("rel=\"http://opds-spec.org/auth/document\"", string.Join(',', response.Headers.GetValues("Link")), StringComparison.Ordinal);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Token));
        Assert.Equal("https://localhost/opds/auth", document.RootElement.GetProperty("id").GetString());
    }

    [Fact]
    public async Task Development_environment_gets_no_anonymous_access()
    {
        await using var factory = new OpdsyServerFactory(Bootstrap(), "Development");
        using var client = factory.CreateClient();

        using var response = await client.GetAsync(new Uri("/opds/v2", UriKind.Relative), Token);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Root_links_to_the_authentication_document_advertised_in_the_link_header()
    {
        await using var factory = new OpdsyServerFactory(Bootstrap());
        using var anonymous = factory.CreateClient();
        using var admin = factory.CreateClient(Admin, AdminPassword);

        using var challenge = await anonymous.GetAsync(new Uri("/opds/v2", UriKind.Relative), Token);
        using var root = await admin.GetAsync(new Uri("/opds/v2", UriKind.Relative), Token);
        using var feed = JsonDocument.Parse(await root.Content.ReadAsStringAsync(Token));
        var href = feed.RootElement.GetProperty("links").EnumerateArray()
            .Single(l => l.GetProperty("rel").GetString() == "http://opds-spec.org/auth/document")
            .GetProperty("href").GetString();

        Assert.Equal(HttpStatusCode.OK, root.StatusCode);
        Assert.Contains("<" + href + ">", string.Join(',', challenge.Headers.GetValues("Link")), StringComparison.Ordinal);
        using var document = await anonymous.GetAsync(new Uri(href!), Token);
        Assert.Equal(HttpStatusCode.OK, document.StatusCode);
    }

    [Fact]
    public async Task Administrator_can_be_bootstrapped_from_secret_files()
    {
        await using var factory = new OpdsyServerFactory(new Dictionary<string, string?> { ["Opdsy:Setup:AdminUser"] = "secret-admin" });
        Directory.CreateDirectory(factory.SecretsDirectory);
        await File.WriteAllTextAsync(Path.Join(factory.SecretsDirectory, "Opdsy__Setup__AdminPassword"), "from a secret file", Token);
        using var client = factory.CreateClient("secret-admin", "from a secret file");

        using var response = await client.GetAsync(new Uri("/opds/v2", UriKind.Relative), Token);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Credentials_in_the_query_string_or_path_do_not_authenticate()
    {
        await using var factory = new OpdsyServerFactory(Bootstrap());
        using var client = factory.CreateClient();

        using var query = await client.GetAsync(new Uri("/opds/v2?username=admin&password=correct%20horse%20battery&auth=YWRtaW46Y29ycmVjdCBob3JzZSBiYXR0ZXJ5", UriKind.Relative), Token);
        using var path = await client.GetAsync(new Uri("/opds/v2/admin:correct%20horse%20battery", UriKind.Relative), Token);

        Assert.Equal(HttpStatusCode.Unauthorized, query.StatusCode);
        Assert.NotEqual(HttpStatusCode.OK, path.StatusCode);
    }

    [Fact]
    public async Task Basic_over_plain_http_is_refused_from_public_addresses()
    {
        await using var factory = new OpdsyServerFactory(Bootstrap(("Opdsy:Security:AllowInsecureLocalHttp", "true")));
        using var client = HttpClient(factory);

        using var response = await SendAsync(client, "203.0.113.7");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task Basic_over_plain_http_is_refused_from_local_addresses_by_default()
    {
        await using var factory = new OpdsyServerFactory(Bootstrap());
        using var client = HttpClient(factory);

        using var response = await SendAsync(client, "192.168.1.20");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Theory]
    [InlineData("127.0.0.1")]
    [InlineData("192.168.1.20")]
    [InlineData("10.1.2.3")]
    [InlineData("::1")]
    [InlineData("fd00::5")]
    public async Task Basic_over_plain_http_is_allowed_from_local_addresses_when_enabled(string address)
    {
        await using var factory = new OpdsyServerFactory(Bootstrap(("Opdsy:Security:AllowInsecureLocalHttp", "true")));
        using var client = HttpClient(factory);

        using var response = await SendAsync(client, address);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Forged_forwarded_proto_from_an_untrusted_address_is_ignored()
    {
        await using var factory = new OpdsyServerFactory(Bootstrap(("Opdsy:Security:TrustedProxies:0", "10.0.0.1")));
        using var client = HttpClient(factory);

        using var response = await SendAsync(client, "203.0.113.7", forwardedProto: "https");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Forwarded_proto_from_a_trusted_proxy_is_honoured()
    {
        await using var factory = new OpdsyServerFactory(Bootstrap(("Opdsy:Security:TrustedProxies:0", "10.0.0.0/8")));
        using var client = HttpClient(factory);

        using var response = await SendAsync(client, "10.0.0.1", forwardedProto: "https");
        using var feed = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Token));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.StartsWith("https://", feed.RootElement.GetProperty("links")[0].GetProperty("href").GetString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Forwarded_for_from_a_trusted_proxy_cannot_launder_a_public_client_into_the_local_allowance()
    {
        await using var factory = new OpdsyServerFactory(Bootstrap(
            ("Opdsy:Security:TrustedProxies:0", "10.0.0.1"),
            ("Opdsy:Security:AllowInsecureLocalHttp", "true")));
        using var client = HttpClient(factory);

        using var response = await SendAsync(client, "10.0.0.1", forwardedProto: "http", forwardedFor: "203.0.113.7");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Readers_only_see_libraries_they_may_access()
    {
        using var books = new TestDirectory("opdsy-host-books-");
        await using var factory = await CreateLibraryServerAsync(books);
        using var admin = factory.CreateClient(Admin, AdminPassword);
        var libraries = await WaitForLibrariesAsync(admin);
        var open = libraries["Open"];
        var closed = libraries["Closed"];
        var granted = await CreateReaderAsync(admin, "granted");
        var other = await CreateReaderAsync(admin, "other");
        await SetAccessAsync(admin, closed.Id, restricted: true, allowAnonymous: false, granted);
        using var grantedClient = factory.CreateClient("granted", "reader password 1");
        using var otherClient = factory.CreateClient("other", "reader password 1");
        using var anonymous = factory.CreateClient();

        foreach (var client in new[] { admin, grantedClient })
        {
            Assert.Equal(HttpStatusCode.OK, await StatusAsync(client, closed.Feed));
            Assert.Equal(HttpStatusCode.OK, await StatusAsync(client, closed.Publication));
            Assert.Equal(HttpStatusCode.OK, await StatusAsync(client, closed.Download));
            Assert.Equal(HttpStatusCode.OK, await StatusAsync(client, closed.Image));
            Assert.Equal(2, await CountLibrariesAsync(client));
        }

        Assert.Equal(HttpStatusCode.OK, await StatusAsync(otherClient, open.Feed));
        Assert.Equal(HttpStatusCode.OK, await StatusAsync(otherClient, open.Download));
        Assert.Equal(HttpStatusCode.Forbidden, await StatusAsync(otherClient, closed.Feed));
        Assert.Equal(HttpStatusCode.Forbidden, await StatusAsync(otherClient, closed.Publication));
        Assert.Equal(HttpStatusCode.Forbidden, await StatusAsync(otherClient, closed.Download));
        Assert.Equal(HttpStatusCode.Forbidden, await StatusAsync(otherClient, closed.Image));
        Assert.Equal(1, await CountLibrariesAsync(otherClient));
        Assert.DoesNotContain("Closed Book", await BodyAsync(otherClient, "/opds/v2/authors"), StringComparison.Ordinal);

        foreach (var url in new[] { open.Feed, closed.Feed, closed.Publication, closed.Download, open.Download })
        {
            Assert.Equal(HttpStatusCode.Unauthorized, await StatusAsync(anonymous, url));
        }

        Assert.True(other > 0);
    }

    [Fact]
    public async Task Libraries_can_be_left_out_of_the_authors_list()
    {
        using var books = new TestDirectory("opdsy-host-books-");
        Directory.CreateDirectory(books.Combine("open"));
        Directory.CreateDirectory(books.Combine("closed"));
        new EpubBuilder { Title = "Open Book" }.WithCover(300, 450).WriteTo(books.Combine("open", "open-book.epub"));
        var comic = new EpubBuilder { Title = "Closed Book" }.WithCover(300, 450);
        comic.Authors.Add(new EpubAuthor("Comic Artist"));
        comic.WriteTo(books.Combine("closed", "closed-book.epub"));
        await using var factory = new OpdsyServerFactory(Bootstrap(
            ("Opdsy:BooksDirectory", books.Path),
            ("Opdsy:Scanning:WatcherEnabled", "false"),
            ("Opdsy:Libraries:0:Name", "Open"),
            ("Opdsy:Libraries:0:Path", "open"),
            ("Opdsy:Libraries:1:Name", "Closed"),
            ("Opdsy:Libraries:1:Path", "closed"),
            ("Opdsy:Libraries:1:ExcludeFromAuthors", "true")));
        using var admin = factory.CreateClient(Admin, AdminPassword);
        await WaitForLibrariesAsync(admin);

        using var authors = JsonDocument.Parse(await BodyAsync(admin, "/opds/v2/authors"));
        var listed = authors.RootElement.GetProperty("navigation").EnumerateArray()
            .ToDictionary(a => a.GetProperty("title").GetString()!, a => a.GetProperty("href").GetString()!, StringComparer.Ordinal);
        Assert.Contains("Jane Writer", listed.Keys);
        Assert.DoesNotContain("Comic Artist", listed.Keys);
        Assert.DoesNotContain("Comic Artist", await BodyAsync(admin, "/opds/v1.2/authors"), StringComparison.Ordinal);

        var jane = await BodyAsync(admin, listed["Jane Writer"]);
        Assert.Contains("Open Book", jane, StringComparison.Ordinal);
        Assert.DoesNotContain("Closed Book", jane, StringComparison.Ordinal);

        var artist = listed["Jane Writer"][..(listed["Jane Writer"].LastIndexOf('/') + 1)];
        using var contributors = JsonDocument.Parse(await BodyAsync(admin, "/api/admin/contributors?q=comic"));
        var artistId = contributors.RootElement.EnumerateArray().Single().GetProperty("id").GetInt32();
        Assert.Contains("Closed Book", await BodyAsync(admin, artist + artistId.ToString(System.Globalization.CultureInfo.InvariantCulture)), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Anonymous_access_is_limited_to_libraries_that_allow_it()
    {
        using var books = new TestDirectory("opdsy-host-books-");
        await using var factory = await CreateLibraryServerAsync(books);
        using var admin = factory.CreateClient(Admin, AdminPassword);
        var libraries = await WaitForLibrariesAsync(admin);
        var open = libraries["Open"];
        var closed = libraries["Closed"];
        await SetAccessAsync(admin, open.Id, restricted: false, allowAnonymous: true);
        using var anonymous = factory.CreateClient();

        Assert.Equal(HttpStatusCode.OK, await StatusAsync(anonymous, "/opds/v2"));
        Assert.Equal(1, await CountLibrariesAsync(anonymous));
        Assert.Equal(HttpStatusCode.OK, await StatusAsync(anonymous, open.Download));
        Assert.Equal(HttpStatusCode.OK, await StatusAsync(anonymous, open.Image));
        Assert.Equal(HttpStatusCode.Unauthorized, await StatusAsync(anonymous, closed.Feed));
        Assert.Equal(HttpStatusCode.Unauthorized, await StatusAsync(anonymous, closed.Publication));
        Assert.Equal(HttpStatusCode.Unauthorized, await StatusAsync(anonymous, closed.Download));

        using var wrong = factory.CreateClient(Admin, "not the password");
        Assert.Equal(HttpStatusCode.Unauthorized, await StatusAsync(wrong, open.Feed));
    }

    [Fact]
    public async Task Downloads_and_covers_are_served_to_authenticated_users()
    {
        using var books = new TestDirectory("opdsy-host-books-");
        await using var factory = await CreateLibraryServerAsync(books);
        using var admin = factory.CreateClient(Admin, AdminPassword);
        var open = (await WaitForLibrariesAsync(admin))["Open"];

        using var download = new HttpRequestMessage(HttpMethod.Get, new Uri(open.Download));
        download.Headers.Range = new RangeHeaderValue(0, 3);
        using var partial = await admin.SendAsync(download, Token);
        Assert.Equal(HttpStatusCode.PartialContent, partial.StatusCode);
        Assert.Equal("PK\u0003\u0004"u8.ToArray(), await partial.Content.ReadAsByteArrayAsync(Token));
        Assert.True(partial.Headers.CacheControl?.Private);

        using var image = await admin.GetAsync(new Uri(open.Image), Token);
        Assert.Equal(HttpStatusCode.OK, image.StatusCode);
        Assert.StartsWith("image/", image.Content.Headers.ContentType?.MediaType, StringComparison.Ordinal);

        Assert.Equal(HttpStatusCode.NotFound, await StatusAsync(admin, open.Publication + "/files/999"));
    }

    [Fact]
    public async Task Search_is_rate_limited_per_user()
    {
        await using var factory = new OpdsyServerFactory(Bootstrap(("Opdsy:Security:SearchPermitsPerMinute", "3")));
        using var admin = factory.CreateClient(Admin, AdminPassword);

        var statuses = new List<HttpStatusCode>();
        for (var i = 0; i < 4; i++)
        {
            statuses.Add(await StatusAsync(admin, "/opds/v2/search?query=lantern"));
        }

        using var feed = await admin.GetAsync(new Uri("/opds/v2/libraries", UriKind.Relative), Token);

        Assert.Equal([HttpStatusCode.OK, HttpStatusCode.OK, HttpStatusCode.OK, HttpStatusCode.TooManyRequests], statuses);
        Assert.Equal(HttpStatusCode.OK, feed.StatusCode);
    }

    private static Dictionary<string, string?> Bootstrap(params (string Key, string Value)[] extra)
    {
        var settings = new Dictionary<string, string?>
        {
            ["Opdsy:Setup:AdminUser"] = Admin,
            ["Opdsy:Setup:AdminPassword"] = AdminPassword,
        };
        foreach (var (key, value) in extra)
        {
            settings[key] = value;
        }

        return settings;
    }

    private static HttpClient HttpClient(OpdsyServerFactory factory)
    {
        var client = factory.CreateClient();
        client.BaseAddress = new Uri("http://localhost");
        client.DefaultRequestHeaders.Authorization = OpdsyServerFactory.Basic(Admin, AdminPassword);
        return client;
    }

    [Fact]
    public async Task Download_link_for_a_replaced_file_redirects_to_the_current_file()
    {
        using var books = new TestDirectory("opdsy-host-books-");
        await using var factory = await CreateLibraryServerAsync(books);
        using var admin = factory.CreateClient(Admin, AdminPassword);
        var open = (await WaitForLibrariesAsync(admin))["Open"];
        var staleId = int.Parse(open.Download[(open.Download.LastIndexOf('/') + 1)..], System.Globalization.CultureInfo.InvariantCulture);
        var currentId = staleId + 1000;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<OpdsyDbContext>();
            await db.LibraryFiles.Where(f => f.Id == staleId).ExecuteUpdateAsync(s => s.SetProperty(f => f.Id, currentId), Token);
        }

        using var raw = factory.CreateDefaultClient();
        raw.DefaultRequestHeaders.Authorization = admin.DefaultRequestHeaders.Authorization;
        using var response = await raw.GetAsync(new Uri(open.Download), Token);
        var current = open.Publication + "/files/" + currentId.ToString(System.Globalization.CultureInfo.InvariantCulture);

        Assert.Equal(HttpStatusCode.PermanentRedirect, response.StatusCode);
        Assert.Equal(new Uri(current).PathAndQuery, response.Headers.Location!.OriginalString);
        Assert.Equal(HttpStatusCode.OK, await StatusAsync(admin, current));
        Assert.Equal(HttpStatusCode.NotFound, await StatusAsync(admin, open.Publication + "/files/" + (currentId + 1).ToString(System.Globalization.CultureInfo.InvariantCulture)));
    }

    private static Task<HttpResponseMessage> SendAsync(HttpClient client, string remoteAddress, string? forwardedProto = null, string? forwardedFor = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri("/opds/v2", UriKind.Relative));
        request.Headers.Add(OpdsyServerFactory.RemoteAddressHeader, remoteAddress);
        if (forwardedProto is not null)
        {
            request.Headers.Add("X-Forwarded-Proto", forwardedProto);
            request.Headers.Add("X-Forwarded-For", forwardedFor ?? "198.51.100.4");
        }

        return client.SendAsync(request, Token);
    }

    private static async Task<OpdsyServerFactory> CreateLibraryServerAsync(TestDirectory books)
    {
        Directory.CreateDirectory(books.Combine("open"));
        Directory.CreateDirectory(books.Combine("closed"));
        new EpubBuilder { Title = "Open Book" }.WithCover(300, 450).WriteTo(books.Combine("open", "open-book.epub"));
        new EpubBuilder { Title = "Closed Book" }.WithCover(300, 450).WriteTo(books.Combine("closed", "closed-book.epub"));
        var factory = new OpdsyServerFactory(Bootstrap(
            ("Opdsy:BooksDirectory", books.Path),
            ("Opdsy:Scanning:WatcherEnabled", "false"),
            ("Opdsy:Libraries:0:Name", "Open"),
            ("Opdsy:Libraries:0:Path", "open"),
            ("Opdsy:Libraries:1:Name", "Closed"),
            ("Opdsy:Libraries:1:Path", "closed")));
        await Task.CompletedTask;
        return factory;
    }

    private static async Task<int> CreateReaderAsync(HttpClient admin, string userName)
    {
        using var response = await admin.PostAsJsonAsync(new Uri("/api/admin/users", UriKind.Relative), new { userName, password = "reader password 1", role = "reader" }, Token);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Token));
        return body.RootElement.GetProperty("id").GetInt32();
    }

    private static async Task SetAccessAsync(HttpClient admin, int libraryId, bool restricted, bool allowAnonymous, params int[] userIds)
    {
        using var response = await admin.PutAsJsonAsync(
            new Uri("/api/admin/libraries/" + libraryId.ToString(System.Globalization.CultureInfo.InvariantCulture) + "/access", UriKind.Relative),
            new { restricted, allowAnonymous, userIds },
            Token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    private static async Task<HttpStatusCode> StatusAsync(HttpClient client, string url)
    {
        using var response = await client.GetAsync(new Uri(url, UriKind.RelativeOrAbsolute), Token);
        return response.StatusCode;
    }

    private static async Task<string> BodyAsync(HttpClient client, string url)
    {
        using var response = await client.GetAsync(new Uri(url, UriKind.RelativeOrAbsolute), Token);
        return await response.Content.ReadAsStringAsync(Token);
    }

    private static async Task<int> CountLibrariesAsync(HttpClient client)
    {
        using var feed = JsonDocument.Parse(await BodyAsync(client, "/opds/v2/libraries"));
        return feed.RootElement.GetProperty("navigation").GetArrayLength();
    }

    private static async Task<Dictionary<string, LibraryUrls>> WaitForLibrariesAsync(HttpClient client)
    {
        for (var attempt = 0; attempt < 150; attempt++)
        {
            var found = new Dictionary<string, LibraryUrls>(StringComparer.Ordinal);
            using var libraries = await client.GetAsync(new Uri("/opds/v2/libraries", UriKind.Relative), Token);
            if (libraries.StatusCode == HttpStatusCode.OK)
            {
                using var navigation = JsonDocument.Parse(await libraries.Content.ReadAsStringAsync(Token));
                foreach (var item in navigation.RootElement.GetProperty("navigation").EnumerateArray())
                {
                    var feedUrl = item.GetProperty("href").GetString()!;
                    using var feed = JsonDocument.Parse(await BodyAsync(client, feedUrl));
                    if (feed.RootElement.TryGetProperty("publications", out var publications) && publications.GetArrayLength() > 0)
                    {
                        var publication = publications[0];
                        var self = publication.GetProperty("links").EnumerateArray().Single(l => l.GetProperty("rel").GetString() == "self").GetProperty("href").GetString()!;
                        var download = publication.GetProperty("links").EnumerateArray()
                            .Single(l => l.GetProperty("rel").GetString()!.StartsWith("http://opds-spec.org/acquisition", StringComparison.Ordinal))
                            .GetProperty("href").GetString()!;
                        var image = publication.GetProperty("images")[0].GetProperty("href").GetString()!;
                        var id = int.Parse(feedUrl[(feedUrl.LastIndexOf('/') + 1)..], System.Globalization.CultureInfo.InvariantCulture);
                        found[item.GetProperty("title").GetString()!] = new LibraryUrls(id, feedUrl, self, download, image);
                    }
                }

                if (found.Count == 2)
                {
                    return found;
                }
            }

            await Task.Delay(100, Token);
        }

        throw new TimeoutException("The libraries were not scanned in time.");
    }

    private sealed record LibraryUrls(int Id, string Feed, string Publication, string Download, string Image);
}
