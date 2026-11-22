using System.Net;
using System.Text.Json;
using Opdsy.Server.Testing;

namespace Opdsy.Server.Host.Tests;

public sealed class FormatEndpointTests
{
    private const string Admin = "admin";
    private const string AdminPassword = "correct horse battery";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Scanned_formats_are_served_with_safe_descriptions_and_rendered_covers()
    {
        using var books = new TestDirectory("opdsy-host-formats-");
        var root = books.Combine("mixed");
        Directory.CreateDirectory(root);
        new EpubBuilder { Title = "Hostile", Description = HostileFormats.XssDescription }.WriteTo(Path.Combine(root, "hostile.epub"));
        new PdfBuilder { Title = "Paper", Subject = HostileFormats.XssDescription }.WriteTo(Path.Combine(root, "paper.pdf"));
        ComicBuilder.WithPages(ComicFormat.Zip, "01.png", "02.png").WriteTo(Path.Combine(root, "comic.cbz"));
        HostileFormats.WriteTo(Path.Combine(root, "broken.cbz"), HostileFormats.Garbage());
        await using var factory = new OpdsyServerFactory(new Dictionary<string, string?>
        {
            ["Opdsy:Setup:AdminUser"] = Admin,
            ["Opdsy:Setup:AdminPassword"] = AdminPassword,
            ["Opdsy:BooksDirectory"] = books.Path,
            ["Opdsy:Scanning:WatcherEnabled"] = "false",
            ["Opdsy:Libraries:0:Name"] = "Mixed",
            ["Opdsy:Libraries:0:Path"] = "mixed",
        });
        using var admin = factory.CreateClient(Admin, AdminPassword);

        var publications = await WaitForPublicationsAsync(admin, 4);

        var byType = publications.EnumerateArray().ToDictionary(p => p.GetProperty("metadata").GetProperty("title").GetString()!, p => p);
        var html = byType["Hostile"].GetProperty("metadata").GetProperty("description").GetString()!;
        var text = byType["Paper"].GetProperty("metadata").GetProperty("description").GetString()!;
        Assert.Equal("<p>Safe text<a>link</a></p>", html);
        Assert.StartsWith("<p>", text, StringComparison.Ordinal);
        Assert.DoesNotContain("onclick", text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("<script", text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("<img", text, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(3, byType["Paper"].GetProperty("metadata").GetProperty("numberOfPages").GetInt32());
        Assert.Equal(2, byType["comic"].GetProperty("metadata").GetProperty("numberOfPages").GetInt32());

        var self = byType["Paper"].GetProperty("links").EnumerateArray().Single(l => l.GetProperty("rel").GetString() == "self").GetProperty("href").GetString()!;
        var detail = await admin.GetStringAsync(new Uri(self), Token);
        Assert.DoesNotContain("<script", detail, StringComparison.OrdinalIgnoreCase);
        var cover = byType["Paper"].GetProperty("images")[0].GetProperty("href").GetString()!;
        using var image = await admin.GetAsync(new Uri(cover), Token);
        Assert.Equal(HttpStatusCode.OK, image.StatusCode);
        Assert.StartsWith("image/", image.Content.Headers.ContentType?.MediaType, StringComparison.Ordinal);
    }

    internal static async Task<JsonElement> WaitForPublicationsAsync(HttpClient client, int expected)
    {
        for (var attempt = 0; attempt < 200; attempt++)
        {
            using var libraries = await client.GetAsync(new Uri("/opds/v2/libraries", UriKind.Relative), Token);
            if (libraries.StatusCode == HttpStatusCode.OK)
            {
                using var navigation = JsonDocument.Parse(await libraries.Content.ReadAsStringAsync(Token));
                var items = navigation.RootElement.GetProperty("navigation");
                if (items.GetArrayLength() > 0)
                {
                    var feed = await client.GetStringAsync(new Uri(items[0].GetProperty("href").GetString()!), Token);
                    using var document = JsonDocument.Parse(feed);
                    if (document.RootElement.TryGetProperty("publications", out var publications) && publications.GetArrayLength() >= expected)
                    {
                        return publications.Clone();
                    }
                }
            }

            await Task.Delay(100, Token);
        }

        throw new TimeoutException("The library was not scanned in time.");
    }
}
