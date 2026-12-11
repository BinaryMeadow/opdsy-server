using System.IO.Compression;
using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Opdsy.Server.Admin.Voices;
using Opdsy.Server.Testing;

namespace Opdsy.Server.Host.Tests;

public sealed class VoiceEndpointTests
{
    private const string Admin = "admin";
    private const string AdminPassword = "correct horse battery";
    private const string PackFile = "PocketTTS-test-FP32.zip";
    private const string AssetHost = "https://release-assets.githubusercontent.com/";
    private static readonly byte[] Wave = [.. "RIFF"u8, 1, 2, 3, 4, 5, 6, 7, 8];

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Administrators_install_voices_and_choose_the_default()
    {
        var archive = Pack(withTokenizer: true);
        using var fake = new FakeHttpHandler();
        Redirect(fake, VoiceCatalogue.PackOrigin + PackFile, AssetHost + "pack");
        fake.OnBytes(AssetHost + "pack", archive, "application/zip");
        fake.OnBytes(VoiceCatalogue.VoiceOrigin + "vctk-p228.wav", Wave, "audio/wav");
        await using var factory = CreateServer(fake, archive, Wave);
        using var admin = factory.CreateClient(Admin, AdminPassword);
        using var reader = await SignInAsync(factory);

        using var early = await admin.PostAsync(Path("/api/admin/voices/en/vctk-p228"), null, Token);
        using var silent = await reader.PostAsJsonAsync(Path("/api/library/speech"), new { text = "Hello there." }, Token);
        using var start = await admin.PostAsync(Path("/api/admin/voices/en"), null, Token);
        using var installed = await WaitAsync(admin, pack => pack.GetProperty("installed").GetBoolean());
        using var voice = await admin.PostAsync(Path("/api/admin/voices/en/vctk-p228"), null, Token);
        using var unknown = await admin.PostAsync(Path("/api/admin/voices/en/vctk-p999"), null, Token);
        using var readerVoices = await JsonAsync(await reader.GetAsync(Path("/api/library/speech"), Token));
        using var blank = await reader.PostAsJsonAsync(Path("/api/library/speech"), new { text = " " }, Token);
        using var broken = await reader.PostAsJsonAsync(Path("/api/library/speech"), new { text = "Hello there.", voice = "en/vctk-p228" }, Token);
        using var automatic = await JsonAsync(await admin.GetAsync(Path("/api/admin/voices"), Token));
        using var chosen = await admin.PutAsJsonAsync(Path("/api/admin/voices/default"), new { voice = "en/vctk-p228" }, Token);
        using var invalid = await admin.PutAsJsonAsync(Path("/api/admin/voices/default"), new { voice = "en/vctk-p999" }, Token);
        using var removeVoice = await admin.DeleteAsync(Path("/api/admin/voices/en/vctk-p228"), Token);
        using var afterRemoval = await JsonAsync(await admin.GetAsync(Path("/api/admin/voices"), Token));
        using var removePack = await admin.DeleteAsync(Path("/api/admin/voices/en"), Token);
        var audit = await admin.GetStringAsync(Path("/api/admin/audit"), Token);

        Assert.Equal(HttpStatusCode.Conflict, early.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, silent.StatusCode);
        Assert.Equal("en/vctk-p228", readerVoices.RootElement.GetProperty("voices")[0].GetProperty("key").GetString());
        Assert.Equal("Anna", readerVoices.RootElement.GetProperty("voices")[0].GetProperty("name").GetString());
        Assert.Equal(HttpStatusCode.BadRequest, blank.StatusCode);
        Assert.Equal(HttpStatusCode.InternalServerError, broken.StatusCode);
        Assert.Equal(HttpStatusCode.Accepted, start.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, voice.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);
        Assert.Equal("en/vctk-p228", automatic.RootElement.GetProperty("defaultVoice").GetString());
        var anna = automatic.RootElement.GetProperty("packs")[0].GetProperty("voices")[0];
        Assert.Equal("Anna", anna.GetProperty("name").GetString());
        Assert.True(anna.GetProperty("installed").GetBoolean());
        Assert.Equal(HttpStatusCode.NoContent, chosen.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, removeVoice.StatusCode);
        Assert.Equal(JsonValueKind.Null, afterRemoval.RootElement.GetProperty("defaultVoice").ValueKind);
        Assert.Equal(HttpStatusCode.NoContent, removePack.StatusCode);
        Assert.False(Directory.Exists(System.IO.Path.Join(factory.ConfigDirectory, "voices", "en")));
        Assert.Contains("voice.pack-installed", audit, StringComparison.Ordinal);
        Assert.Contains("voice.default-changed", audit, StringComparison.Ordinal);
        Assert.Contains("voice.pack-removed", audit, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Untrusted_redirects_and_incomplete_packs_are_rejected()
    {
        var archive = Pack(withTokenizer: false);
        using var fake = new FakeHttpHandler();
        Redirect(fake, VoiceCatalogue.PackOrigin + PackFile, AssetHost + "pack");
        fake.OnBytes(AssetHost + "pack", archive, "application/zip");
        await using var factory = CreateServer(fake, archive, Wave);
        using var admin = factory.CreateClient(Admin, AdminPassword);

        using var start = await admin.PostAsync(Path("/api/admin/voices/en"), null, Token);
        using var failed = await WaitAsync(admin, _ => false);

        Assert.Equal(HttpStatusCode.Accepted, start.StatusCode);
        Assert.Equal("The voice pack archive is not valid.", failed.RootElement.GetProperty("progress").GetProperty("error").GetString());
        Assert.False(Directory.Exists(System.IO.Path.Join(factory.ConfigDirectory, "voices", "en")));

        using var evil = new FakeHttpHandler();
        Redirect(evil, VoiceCatalogue.PackOrigin + PackFile, "https://example.com/pack");
        evil.OnBytes("https://example.com/pack", archive, "application/zip");
        await using var other = CreateServer(evil, archive, Wave);
        using var otherAdmin = other.CreateClient(Admin, AdminPassword);
        using var redirected = await otherAdmin.PostAsync(Path("/api/admin/voices/en"), null, Token);
        using var refused = await WaitAsync(otherAdmin, _ => false);

        Assert.Equal("failed", refused.RootElement.GetProperty("progress").GetProperty("state").GetString());
        Assert.DoesNotContain(evil.Requests, uri => uri.Host == "example.com");
    }

    [Fact]
    public async Task Readers_cannot_manage_voices()
    {
        using var fake = new FakeHttpHandler();
        await using var factory = CreateServer(fake, Pack(withTokenizer: true), Wave);
        using var anonymous = factory.CreateClient();

        using var list = await anonymous.GetAsync(Path("/api/admin/voices"), Token);
        using var install = await anonymous.PostAsync(Path("/api/admin/voices/en"), null, Token);

        Assert.Equal(HttpStatusCode.Unauthorized, list.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, install.StatusCode);
        Assert.Empty(fake.Requests);
    }

    [Theory]
    [InlineData("../escape.txt")]
    [InlineData("models/../../escape.onnx")]
    [InlineData("models/../../staging-sibling/escape.onnx")]
    public void Entry_targets_outside_the_staging_directory_are_rejected(string name)
    {
        using var directory = new TestDirectory();
        var staging = directory.CreateDirectory("voices", "staging");

        Assert.Null(VoicePackArchive.EntryTarget(staging, name));
    }

    [Fact]
    public void Entry_targets_inside_the_staging_directory_are_resolved()
    {
        using var directory = new TestDirectory();
        var staging = directory.CreateDirectory("voices", "staging");

        var target = VoicePackArchive.EntryTarget(staging, "models/../tokenizer.model");

        Assert.Equal(System.IO.Path.Join(System.IO.Path.GetFullPath(staging), "tokenizer.model"), target);
    }

    [Fact]
    public async Task Pack_entries_outside_the_allow_list_are_not_extracted()
    {
        using var directory = new TestDirectory();
        var staging = directory.CreateDirectory("voices", "staging");
        var archive = directory.Combine("pack.zip");
        await File.WriteAllBytesAsync(archive, Pack(withTokenizer: true, "../escape.txt", "models/../../escape.onnx", "/escape-absolute.txt", "..\\escape-backslash.txt"), Token);

        var extracted = await VoicePackArchive.ExtractAsync(archive, staging, Token);

        Assert.True(extracted);
        Assert.True(VoicePackArchive.IsInstalled(staging));
        Assert.Empty(Directory.EnumerateFiles(directory.Path, "escape*", SearchOption.AllDirectories));
        Assert.False(File.Exists(System.IO.Path.Join(System.IO.Path.GetPathRoot(directory.Path), "escape-absolute.txt")));
    }

    private static void Redirect(FakeHttpHandler fake, string from, string to) =>
        fake.On(r => r.RequestUri!.AbsoluteUri == from, _ =>
        {
            var response = new HttpResponseMessage(HttpStatusCode.Found);
            response.Headers.Location = new Uri(to);
            return response;
        });

    private static async Task<JsonDocument> WaitAsync(HttpClient admin, Func<JsonElement, bool> done)
    {
        for (var attempt = 0; attempt < 100; attempt++)
        {
            var status = await JsonAsync(await admin.GetAsync(Path("/api/admin/voices"), Token));
            var progress = status.RootElement.GetProperty("progress");
            var pack = status.RootElement.GetProperty("packs")[0];
            if (done(pack) || (progress.ValueKind == JsonValueKind.Object && progress.GetProperty("state").GetString() == "failed"))
            {
                return status;
            }

            status.Dispose();
            await Task.Delay(50, Token);
        }

        throw new TimeoutException("The voice pack install did not finish.");
    }

    private static byte[] Pack(bool withTokenizer, params string[] hostile)
    {
        using var buffer = new MemoryStream();
        using (var zip = new ZipArchive(buffer, ZipArchiveMode.Create, leaveOpen: true))
        {
            Write(zip, "manifest.json", JsonSerializer.SerializeToUtf8Bytes(new { format = 1, precision = "fp32", temperature = 0.3, lsdSteps = 1, threads = 2 }));
            Write(zip, "MODEL_LICENSE.txt", "CC BY 4.0"u8.ToArray());
            foreach (var name in hostile.Length == 0 ? ["../escape.txt"] : hostile)
            {
                Write(zip, name, "nope"u8.ToArray());
            }

            foreach (var model in new[] { "flow_lm_main", "flow_lm_flow", "mimi_encoder", "mimi_decoder", "text_conditioner" })
            {
                Write(zip, $"models/{model}.onnx", [1, 2, 3]);
            }

            if (withTokenizer)
            {
                Write(zip, "models/tokenizer.model", [4, 5, 6]);
            }
        }

        return buffer.ToArray();
    }

    private static void Write(ZipArchive zip, string name, byte[] data)
    {
        using var stream = zip.CreateEntry(name).Open();
        stream.Write(data);
    }

    private static OpdsyServerFactory CreateServer(FakeHttpHandler fake, byte[] archive, byte[] wave)
    {
        var catalogue = new VoiceCatalogue([
            new CatalogueVoicePack("en", PackFile, Hash(archive), archive.Length, [
                new CatalogueVoice("vctk-p228", "Anna", "female", "English, Southern England", Hash(wave), wave.Length),
            ]),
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
            services.AddHttpClient(VoiceService.HttpClientName).ConfigurePrimaryHttpMessageHandler(() => fake);
        });
    }

    private static string Hash(byte[] data) => Convert.ToHexStringLower(SHA256.HashData(data));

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
