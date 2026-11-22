using System.IO.Compression;
using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Opdsy.Server.Admin.Dictionaries;
using Opdsy.Server.Testing;

namespace Opdsy.Server.Host.Tests;

public sealed class DictionaryEndpointTests
{
    private const string Admin = "admin";
    private const string AdminPassword = "correct horse battery";
    private const string PackUrl = DictionaryCatalogue.PackOrigin + "opdsy-dict-test-1.zip";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Administrators_install_look_up_and_remove_a_verified_pack()
    {
        var archive = Pack(tamperShard: false);
        using var fake = new FakeHttpHandler();
        fake.OnBytes(PackUrl, archive, "application/zip");
        await using var factory = CreateServer(fake, archive);
        using var admin = factory.CreateClient(Admin, AdminPassword);
        using var reader = await SignInAsync(factory);

        using var before = await JsonAsync(await reader.GetAsync(Path("/api/library/dictionary"), Token));
        using var missing = await reader.GetAsync(Path("/api/library/dictionary/define?word=running"), Token);
        using var install = await admin.PostAsync(Path("/api/admin/dictionaries/test"), null, Token);
        using var status = await JsonAsync(await admin.GetAsync(Path("/api/admin/dictionaries"), Token));
        using var after = await JsonAsync(await reader.GetAsync(Path("/api/library/dictionary"), Token));
        using var running = await JsonAsync(await reader.GetAsync(Path("/api/library/dictionary/define?word=Running%2C"), Token));
        using var redirected = await JsonAsync(await reader.GetAsync(Path("/api/library/dictionary/define?word=ran"), Token));
        using var phrase = await JsonAsync(await reader.GetAsync(Path("/api/library/dictionary/define?word=ice&phrase=ice%20cream"), Token));
        using var unknown = await reader.GetAsync(Path("/api/library/dictionary/define?word=zzzz"), Token);
        using var invalid = await reader.GetAsync(Path("/api/library/dictionary/define?word=12345"), Token);
        using var remove = await admin.DeleteAsync(Path("/api/admin/dictionaries/test"), Token);
        using var removedAgain = await admin.DeleteAsync(Path("/api/admin/dictionaries/test"), Token);
        var audit = await admin.GetStringAsync(Path("/api/admin/audit"), Token);

        Assert.Equal(JsonValueKind.Null, before.RootElement.GetProperty("installed").ValueKind);
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        Assert.True(install.StatusCode == HttpStatusCode.OK, await install.Content.ReadAsStringAsync(Token));
        var pack = status.RootElement.EnumerateArray().Single();
        Assert.True(pack.GetProperty("installed").GetBoolean());
        Assert.Equal("Test attribution", pack.GetProperty("attribution").GetString());
        Assert.Equal("CC BY 4.0", after.RootElement.GetProperty("installed").GetProperty("licence").GetString());
        Assert.Equal("run", running.RootElement.GetProperty("word").GetString());
        Assert.Equal("Running", running.RootElement.GetProperty("queried").GetString());
        Assert.Equal("move fast on foot", running.RootElement.GetProperty("senses")[0].GetProperty("gloss").GetString());
        Assert.Equal("run", redirected.RootElement.GetProperty("word").GetString());
        Assert.Equal("ice cream", phrase.RootElement.GetProperty("word").GetString());
        Assert.Equal(JsonValueKind.Null, phrase.RootElement.GetProperty("queried").ValueKind);
        Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, invalid.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, remove.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, removedAgain.StatusCode);
        Assert.False(Directory.Exists(System.IO.Path.Combine(factory.ConfigDirectory, "dictionaries", "test")));
        Assert.Contains("dictionary.installed", audit, StringComparison.Ordinal);
        Assert.Contains("dictionary.removed", audit, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Tampered_packs_are_rejected_and_nothing_is_written()
    {
        var archive = Pack(tamperShard: true);
        using var fake = new FakeHttpHandler();
        fake.OnBytes(PackUrl, archive, "application/zip");
        await using var factory = CreateServer(fake, archive);
        using var admin = factory.CreateClient(Admin, AdminPassword);

        using var install = await admin.PostAsync(Path("/api/admin/dictionaries/test"), null, Token);
        using var unknown = await admin.PostAsync(Path("/api/admin/dictionaries/fr"), null, Token);

        Assert.Equal(HttpStatusCode.BadGateway, install.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);
        Assert.False(Directory.Exists(System.IO.Path.Combine(factory.ConfigDirectory, "dictionaries", "test")));
    }

    [Fact]
    public async Task Readers_cannot_manage_dictionaries()
    {
        var archive = Pack(tamperShard: false);
        using var fake = new FakeHttpHandler();
        await using var factory = CreateServer(fake, archive);
        using var anonymous = factory.CreateClient();

        using var list = await anonymous.GetAsync(Path("/api/admin/dictionaries"), Token);
        using var define = await anonymous.GetAsync(Path("/api/library/dictionary/define?word=run"), Token);

        Assert.Equal(HttpStatusCode.Unauthorized, list.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, define.StatusCode);
        Assert.Empty(fake.Requests);
    }

    [Theory]
    [InlineData("running", "run")]
    [InlineData("stopped", "stop")]
    [InlineData("churches", "church")]
    [InlineData("wolves", "wolf")]
    [InlineData("happiest", "happy")]
    [InlineData("fox's", "fox")]
    [InlineData("well-known", "wellknown")]
    public void Lemma_candidates_include_the_base_form(string word, string expected) =>
        Assert.Contains(expected, DictionaryMorphology.LemmaCandidates(word));

    [Theory]
    [InlineData("  “Hello,” ", "Hello")]
    [InlineData("don’t", "don’t")]
    [InlineData("42", null)]
    [InlineData("two words", null)]
    public void Selections_are_cleaned_to_a_single_word(string selection, string? expected) =>
        Assert.Equal(expected, DictionaryMorphology.CleanWord(selection));

    private static byte[] Pack(bool tamperShard)
    {
        var records = new Dictionary<string, object>
        {
            ["ice cream"] = new { w = "ice cream", s = new[] { new { p = "noun", g = "frozen dessert" } } },
            ["ran"] = new { r = "run" },
            ["run"] = new { w = "run", i = "/rʌn/", s = new[] { new { p = "verb", g = "move fast on foot", x = "he ran home" } } },
        };
        var shard = Gzip(JsonSerializer.SerializeToUtf8Bytes(records));
        var manifest = new
        {
            formatVersion = 1,
            id = "test",
            language = "en",
            name = "Test",
            version = "1",
            source = "Test source",
            licence = "CC BY 4.0",
            attribution = "Test attribution",
            entryCount = 3,
            shards = new[] { new { file = "shard-000.json.gz", firstKey = "a", lastKey = "z", bytes = shard.Length, sha256 = Convert.ToHexStringLower(SHA256.HashData(shard)) } },
        };
        if (tamperShard)
        {
            shard[^1] ^= 0xFF;
        }

        using var buffer = new MemoryStream();
        using (var zip = new ZipArchive(buffer, ZipArchiveMode.Create, leaveOpen: true))
        {
            Write(zip, "manifest.json", JsonSerializer.SerializeToUtf8Bytes(manifest));
            Write(zip, "shard-000.json.gz", shard);
        }

        return buffer.ToArray();
    }

    private static void Write(ZipArchive zip, string name, byte[] data)
    {
        using var stream = zip.CreateEntry(name).Open();
        stream.Write(data);
    }

    private static byte[] Gzip(byte[] data)
    {
        using var buffer = new MemoryStream();
        using (var gzip = new GZipStream(buffer, CompressionLevel.Optimal, leaveOpen: true))
        {
            gzip.Write(data);
        }

        return buffer.ToArray();
    }

    private static OpdsyServerFactory CreateServer(FakeHttpHandler fake, byte[] archive)
    {
        var catalogue = new DictionaryCatalogue([
            new CataloguePack("test", "en", "Test", "1", "Test source", "CC BY 4.0", new Uri(PackUrl), Convert.ToHexStringLower(SHA256.HashData(archive)), archive.Length),
        ]);
        var settings = new Dictionary<string, string?>
        {
            ["Opdsy:Setup:AdminUser"] = Admin,
            ["Opdsy:Setup:AdminPassword"] = AdminPassword,
            ["Opdsy:Scanning:WatcherEnabled"] = "false",
        };
        return new OpdsyServerFactory(settings, configureServices: services =>
        {
            services.AddSingleton(catalogue);
            services.AddHttpClient(DictionaryService.HttpClientName).ConfigurePrimaryHttpMessageHandler(() => fake);
        });
    }

    private static async Task<HttpClient> SignInAsync(OpdsyServerFactory factory)
    {
        var client = factory.CreateClient();
        using var response = await client.PostAsJsonAsync(Path("/api/session"), new { userName = Admin, password = AdminPassword }, Token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return client;
    }

    private static Uri Path(string path) => new(path, UriKind.Relative);

    private static async Task<JsonDocument> JsonAsync(HttpResponseMessage response)
    {
        using (response)
        {
            Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync(Token));
            return JsonDocument.Parse(await response.Content.ReadAsStringAsync(Token));
        }
    }
}
