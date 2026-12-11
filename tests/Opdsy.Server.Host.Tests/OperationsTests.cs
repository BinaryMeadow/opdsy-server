using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Opdsy.Server.Host.Operations;
using Opdsy.Server.Testing;
using Serilog.Events;
using Serilog.Parsing;

namespace Opdsy.Server.Host.Tests;

public sealed class OperationsTests
{
    private const string Admin = "admin";
    private const string AdminPassword = "correct horse battery";
    private const string MetricsToken = "a-long-metrics-token-for-tests";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Administrators_can_list_create_and_download_backups()
    {
        using var books = new TestDirectory("opdsy-ops-");
        await using var factory = CreateServer(books, new Dictionary<string, string?> { ["Opdsy:Backup:Retention"] = "2" });
        using var admin = factory.CreateClient(Admin, AdminPassword);
        await WaitForLibraryAsync(admin);
        using var reader = await CreateReaderAsync(factory, admin, "reader", "reader password one");

        using var initial = await admin.GetAsync(new Uri("/api/admin/backups", UriKind.Relative), Token);
        using var initialBody = JsonDocument.Parse(await initial.Content.ReadAsStringAsync(Token));
        Assert.Equal(HttpStatusCode.OK, initial.StatusCode);
        Assert.True(initialBody.RootElement.GetProperty("enabled").GetBoolean());
        Assert.Equal(2, initialBody.RootElement.GetProperty("retention").GetInt32());
        Assert.Equal(JsonValueKind.String, initialBody.RootElement.GetProperty("nextBackupAt").ValueKind);

        var names = new List<string>();
        for (var i = 0; i < 3; i++)
        {
            using var created = await admin.PostAsync(new Uri("/api/admin/backups", UriKind.Relative), null, Token);
            Assert.Equal(HttpStatusCode.Created, created.StatusCode);
            using var createdBody = JsonDocument.Parse(await created.Content.ReadAsStringAsync(Token));
            names.Add(createdBody.RootElement.GetProperty("name").GetString()!);
        }

        using var listed = await admin.GetAsync(new Uri("/api/admin/backups", UriKind.Relative), Token);
        using var listedBody = JsonDocument.Parse(await listed.Content.ReadAsStringAsync(Token));
        var remaining = listedBody.RootElement.GetProperty("backups").EnumerateArray().Select(b => b.GetProperty("name").GetString()).ToList();
        Assert.Equal(2, remaining.Count);
        Assert.DoesNotContain(names[0], remaining);
        Assert.True(File.Exists(Path.Join(factory.ConfigDirectory, "backups", names[2])));

        using var download = await admin.GetAsync(new Uri($"/api/admin/backups/{names[2]}", UriKind.Relative), Token);
        var bytes = await download.Content.ReadAsByteArrayAsync(Token);
        Assert.Equal(HttpStatusCode.OK, download.StatusCode);
        Assert.Equal("application/vnd.sqlite3", download.Content.Headers.ContentType?.MediaType);
        Assert.Equal("SQLite format 3\0", System.Text.Encoding.ASCII.GetString(bytes, 0, 16));

        using var missing = await admin.GetAsync(new Uri("/api/admin/backups/opdsy-20000101T000000Z.db", UriKind.Relative), Token);
        using var traversal = await admin.GetAsync(new Uri("/api/admin/backups/..%2Fopdsy.db", UriKind.Relative), Token);
        using var forbidden = await reader.GetAsync(new Uri("/api/admin/backups", UriKind.Relative), Token);
        using var forbiddenCreate = await reader.PostAsync(new Uri("/api/admin/backups", UriKind.Relative), null, Token);
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, traversal.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, forbiddenCreate.StatusCode);
    }

    [Fact]
    public async Task Administrators_can_delete_a_backup()
    {
        using var books = new TestDirectory("opdsy-ops-");
        await using var factory = CreateServer(books);
        using var admin = factory.CreateClient(Admin, AdminPassword);
        await WaitForLibraryAsync(admin);
        using var reader = await CreateReaderAsync(factory, admin, "reader", "reader password one");
        using var created = await admin.PostAsync(new Uri("/api/admin/backups", UriKind.Relative), null, Token);
        using var createdBody = JsonDocument.Parse(await created.Content.ReadAsStringAsync(Token));
        var name = createdBody.RootElement.GetProperty("name").GetString()!;
        var path = Path.Join(factory.ConfigDirectory, "backups", name);

        using var forbidden = await reader.DeleteAsync(new Uri($"/api/admin/backups/{name}", UriKind.Relative), Token);
        using var traversal = await admin.DeleteAsync(new Uri("/api/admin/backups/..%2Fopdsy.db", UriKind.Relative), Token);
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, traversal.StatusCode);
        Assert.True(File.Exists(path));
        Assert.True(File.Exists(Path.Join(factory.ConfigDirectory, "opdsy.db")));

        using var deleted = await admin.DeleteAsync(new Uri($"/api/admin/backups/{name}", UriKind.Relative), Token);
        using var again = await admin.DeleteAsync(new Uri($"/api/admin/backups/{name}", UriKind.Relative), Token);
        using var audit = await admin.GetAsync(new Uri("/api/admin/audit?limit=5", UriKind.Relative), Token);
        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, again.StatusCode);
        Assert.False(File.Exists(path));
        var entries = await audit.Content.ReadAsStringAsync(Token);
        Assert.Contains("backup.deleted", entries, StringComparison.Ordinal);
        Assert.Contains("backup.created", entries, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_scheduler_takes_a_backup_each_interval()
    {
        using var books = new TestDirectory("opdsy-ops-");
        await using var factory = CreateServer(books, new Dictionary<string, string?> { ["Opdsy:Backup:Enabled"] = "false" });
        using var admin = factory.CreateClient(Admin, AdminPassword);
        await WaitForLibraryAsync(admin);
        var service = factory.Services.GetRequiredService<Admin.Backups.BackupService>();
        var time = new ManualTimeProvider(new DateTimeOffset(2026, 3, 4, 2, 0, 0, TimeSpan.Zero));
        using var scheduler = new Admin.Backups.BackupScheduler(service, Options.Create(new Admin.Backups.BackupOptions { Interval = TimeSpan.FromHours(1) }), time, Microsoft.Extensions.Logging.Abstractions.NullLogger<Admin.Backups.BackupScheduler>.Instance);

        await scheduler.StartAsync(Token);
        await WaitUntilAsync(() => service.NextBackupAt == time.GetUtcNow().AddHours(1) && time.PendingTimers > 0);
        Assert.Empty(service.List());
        time.Advance(TimeSpan.FromHours(1));
        await WaitUntilAsync(() => service.List().Count == 1);
        await WaitUntilAsync(() => service.NextBackupAt > time.GetUtcNow() && time.PendingTimers > 0);
        time.Advance(TimeSpan.FromHours(1));
        await WaitUntilAsync(() => service.List().Count == 2);
        await scheduler.StopAsync(Token);

        Assert.Null(service.NextBackupAt);
    }

    [Fact]
    public async Task Administrators_can_set_a_maximum_backup_age()
    {
        using var books = new TestDirectory("opdsy-ops-");
        await using var factory = CreateServer(books, new Dictionary<string, string?> { ["Opdsy:Backup:Enabled"] = "false" });
        using var admin = factory.CreateClient(Admin, AdminPassword);
        await WaitForLibraryAsync(admin);
        using var reader = await CreateReaderAsync(factory, admin, "reader", "reader password one");
        using var created = await admin.PostAsync(new Uri("/api/admin/backups", UriKind.Relative), null, Token);
        using var createdBody = JsonDocument.Parse(await created.Content.ReadAsStringAsync(Token));
        var newest = createdBody.RootElement.GetProperty("name").GetString()!;
        var directory = Path.Join(factory.ConfigDirectory, "backups");
        var recent = BackupName(DateTimeOffset.UtcNow.AddDays(-2));
        File.Copy(Path.Join(directory, newest), Path.Join(directory, "opdsy-20200101T000000Z.db"));
        File.Copy(Path.Join(directory, newest), Path.Join(directory, recent));
        var retention = new Uri("/api/admin/backups/retention", UriKind.Relative);

        using var forbidden = await reader.PutAsJsonAsync(retention, new { maxAgeDays = 30 }, Token);
        using var tooShort = await admin.PutAsJsonAsync(retention, new { maxAgeDays = 0 }, Token);
        using var tooLong = await admin.PutAsJsonAsync(retention, new { maxAgeDays = 3651 }, Token);
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, tooShort.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, tooLong.StatusCode);
        Assert.Equal(3, Directory.GetFiles(directory, "*.db").Length);

        using var set = await admin.PutAsJsonAsync(retention, new { maxAgeDays = 30 }, Token);
        using var setBody = JsonDocument.Parse(await set.Content.ReadAsStringAsync(Token));
        Assert.Equal(HttpStatusCode.OK, set.StatusCode);
        Assert.Equal(30, setBody.RootElement.GetProperty("maxAgeDays").GetInt32());
        Assert.Equal([newest, recent], setBody.RootElement.GetProperty("backups").EnumerateArray().Select(b => b.GetProperty("name").GetString()));

        using var cleared = await admin.PutAsJsonAsync(retention, new { maxAgeDays = (int?)null }, Token);
        using var clearedBody = JsonDocument.Parse(await cleared.Content.ReadAsStringAsync(Token));
        using var audit = await admin.GetAsync(new Uri("/api/admin/audit?limit=5", UriKind.Relative), Token);
        Assert.Equal(JsonValueKind.Null, clearedBody.RootElement.GetProperty("maxAgeDays").ValueKind);
        Assert.Contains("backup.retention-changed", await audit.Content.ReadAsStringAsync(Token), StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_scheduler_removes_old_backups_even_when_scheduled_backups_are_off()
    {
        using var books = new TestDirectory("opdsy-ops-");
        await using var factory = CreateServer(books, new Dictionary<string, string?> { ["Opdsy:Backup:Enabled"] = "false" });
        using var admin = factory.CreateClient(Admin, AdminPassword);
        await WaitForLibraryAsync(admin);
        var service = factory.Services.GetRequiredService<Admin.Backups.BackupService>();
        var newest = await service.CreateAsync(Token);
        var old = Path.Join(service.Directory, "opdsy-20200101T000000Z.db");
        File.Copy(newest.FullPath, old);
        await factory.Services.GetRequiredService<Opdsy.Server.Admin.Settings.AdminSettingsStore>().SetStringAsync(Opdsy.Server.Admin.Backups.BackupService.MaxAgeKey, "30", Token);
        using var scheduler = new Admin.Backups.BackupScheduler(service, Options.Create(new Admin.Backups.BackupOptions { Enabled = false }), TimeProvider.System, Microsoft.Extensions.Logging.Abstractions.NullLogger<Admin.Backups.BackupScheduler>.Instance);

        await scheduler.StartAsync(Token);
        await WaitUntilAsync(() => !File.Exists(old));
        await scheduler.StopAsync(Token);

        Assert.Equal([newest.Name], service.List().Select(b => b.Name));
        Assert.Null(service.NextBackupAt);
    }

    private static string BackupName(DateTimeOffset at) =>
        "opdsy-" + at.UtcDateTime.ToString("yyyyMMdd'T'HHmmss'Z'", CultureInfo.InvariantCulture) + ".db";

    [Fact]
    public async Task Disabled_backups_are_reported_and_never_scheduled()
    {
        using var books = new TestDirectory("opdsy-ops-");
        await using var factory = CreateServer(books, new Dictionary<string, string?> { ["Opdsy:Backup:Enabled"] = "false" });
        using var admin = factory.CreateClient(Admin, AdminPassword);
        await WaitForLibraryAsync(admin);

        using var status = await admin.GetAsync(new Uri("/api/admin/backups", UriKind.Relative), Token);
        using var body = JsonDocument.Parse(await status.Content.ReadAsStringAsync(Token));
        Assert.False(body.RootElement.GetProperty("enabled").GetBoolean());
        Assert.False(body.RootElement.TryGetProperty("nextBackupAt", out var next) && next.ValueKind != JsonValueKind.Null);
    }

    [Fact]
    public async Task A_restored_backup_boots_a_fresh_instance_with_the_same_users_and_books()
    {
        using var books = new TestDirectory("opdsy-ops-");
        using var saved = new TestDirectory("opdsy-ops-saved-");
        string backupPath;
        await using (var original = CreateServer(books))
        {
            using var admin = original.CreateClient(Admin, AdminPassword);
            await WaitForLibraryAsync(admin);
            using var reader = await CreateReaderAsync(original, admin, "reader", "reader password one");
            using var created = await admin.PostAsync(new Uri("/api/admin/backups", UriKind.Relative), null, Token);
            using var createdBody = JsonDocument.Parse(await created.Content.ReadAsStringAsync(Token));
            var name = createdBody.RootElement.GetProperty("name").GetString()!;
            backupPath = saved.Combine(name);
            File.Copy(Path.Join(original.ConfigDirectory, "backups", name), backupPath);
        }

        await using var restored = CreateServer(books, new Dictionary<string, string?> { ["Opdsy:Setup:AdminUser"] = null, ["Opdsy:Setup:AdminPassword"] = null });
        using var output = new StringWriter(CultureInfo.InvariantCulture);
        using var error = new StringWriter(CultureInfo.InvariantCulture);
        var environment = new Dictionary<string, string?> { [RestoreCommand.ConfigDirectoryVariable] = restored.ConfigDirectory, [RestoreCommand.BackupDirectoryVariable] = saved.Path };

        var exit = await RestoreCommand.RunAsync(["restore", Path.GetFileName(backupPath)], output, error, k => environment.GetValueOrDefault(k), TimeProvider.System, Token);

        Assert.Equal(0, exit);
        Assert.Contains("Restored", output.ToString(), StringComparison.Ordinal);
        Assert.Empty(error.ToString());
        using var restoredAdmin = restored.CreateClient(Admin, AdminPassword);
        using var restoredReader = restored.CreateClient("reader", "reader password one");
        var libraryId = await WaitForLibraryAsync(restoredAdmin);
        using var feed = await restoredReader.GetAsync(new Uri("/opds/v2/libraries/" + libraryId.ToString(CultureInfo.InvariantCulture), UriKind.Relative), Token);
        using var feedBody = JsonDocument.Parse(await feed.Content.ReadAsStringAsync(Token));
        using var users = await restoredAdmin.GetAsync(new Uri("/api/admin/users", UriKind.Relative), Token);
        using var usersBody = JsonDocument.Parse(await users.Content.ReadAsStringAsync(Token));
        Assert.Equal(HttpStatusCode.OK, feed.StatusCode);
        Assert.Equal("Existing", feedBody.RootElement.GetProperty("publications")[0].GetProperty("metadata").GetProperty("title").GetString());
        Assert.Equal(["admin", "reader"], usersBody.RootElement.EnumerateArray().Select(u => u.GetProperty("userName").GetString()).Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task The_restore_command_rejects_bad_usage_and_files()
    {
        using var directory = new TestDirectory("opdsy-ops-restore-");
        var junk = directory.Combine("junk.db");
        await File.WriteAllTextAsync(junk, "not a database", Token);
        var environment = new Dictionary<string, string?> { [RestoreCommand.ConfigDirectoryVariable] = directory.Combine("config") };

        Assert.Equal(2, await RunRestoreAsync(["restore"], environment));
        Assert.Equal(2, await RunRestoreAsync(["restore", "a", "b"], environment));
        Assert.Equal(1, await RunRestoreAsync(["restore", "opdsy-20260101T000000Z.db"], environment));
        Assert.Equal(1, await RunRestoreAsync(["restore", "../../etc/passwd"], environment));
        Assert.Equal(1, await RunRestoreAsync(["restore", junk], environment));
        Assert.False(File.Exists(directory.Combine("config", "opdsy.db")));
    }

    [Fact]
    public async Task Readiness_reports_an_unavailable_root_while_feeds_keep_serving()
    {
        using var books = new TestDirectory("opdsy-ops-");
        await using var factory = CreateServer(books);
        using var admin = factory.CreateClient(Admin, AdminPassword);
        using var anonymous = factory.CreateClient();
        var libraryId = await WaitForLibraryAsync(admin);

        using var ready = await anonymous.GetAsync(new Uri("/health/ready", UriKind.Relative), Token);
        using var readyBody = JsonDocument.Parse(await ready.Content.ReadAsStringAsync(Token));
        Assert.Equal(HttpStatusCode.OK, ready.StatusCode);
        Assert.Equal("healthy", readyBody.RootElement.GetProperty("status").GetString());
        Assert.Equal("healthy", readyBody.RootElement.GetProperty("checks").GetProperty("database").GetProperty("status").GetString());

        Directory.Delete(books.Combine("library"), recursive: true);

        using var notReady = await anonymous.GetAsync(new Uri("/health/ready", UriKind.Relative), Token);
        var notReadyText = await notReady.Content.ReadAsStringAsync(Token);
        using var notReadyBody = JsonDocument.Parse(notReadyText);
        using var live = await anonymous.GetAsync(new Uri("/health/live", UriKind.Relative), Token);
        using var feed = await admin.GetAsync(new Uri("/opds/v2/libraries/" + libraryId.ToString(CultureInfo.InvariantCulture), UriKind.Relative), Token);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, notReady.StatusCode);
        Assert.Equal("unhealthy", notReadyBody.RootElement.GetProperty("checks").GetProperty("libraries").GetProperty("status").GetString());
        Assert.DoesNotContain(books.Path, notReadyText, StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.OK, live.StatusCode);
        Assert.Equal(HttpStatusCode.OK, feed.StatusCode);
    }

    [Fact]
    public async Task Metrics_are_off_by_default()
    {
        using var books = new TestDirectory("opdsy-ops-");
        await using var factory = CreateServer(books);
        using var client = factory.CreateClient();

        using var response = await client.GetAsync(new Uri("/metrics", UriKind.Relative), Token);

        Assert.NotEqual(HttpStatusCode.OK, response.StatusCode);
        Assert.DoesNotContain("# TYPE", await response.Content.ReadAsStringAsync(Token), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Enabled_metrics_require_the_token_and_expose_request_scan_library_and_cache_metrics()
    {
        using var books = new TestDirectory("opdsy-ops-");
        await using var factory = CreateServer(books, new Dictionary<string, string?>
        {
            ["Opdsy:Metrics:Enabled"] = "true",
            ["Opdsy:Metrics:Token"] = MetricsToken,
        });
        using var admin = factory.CreateClient(Admin, AdminPassword);
        using var client = factory.CreateClient();
        await WaitForLibraryAsync(admin);
        using (await admin.GetAsync(new Uri("/opds/v2/", UriKind.Relative), Token))
        {
        }

        using var anonymous = await client.GetAsync(new Uri("/metrics", UriKind.Relative), Token);
        using var wrong = new HttpRequestMessage(HttpMethod.Get, new Uri("/metrics", UriKind.Relative));
        wrong.Headers.Authorization = new AuthenticationHeaderValue("Bearer", "a-long-metrics-token-for-tesTS");
        using var wrongResponse = await client.SendAsync(wrong, Token);
        Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, wrongResponse.StatusCode);

        var text = await WaitForMetricsAsync(client, "opdsy_library_publications");
        Assert.Contains("opdsy_scans", text, StringComparison.Ordinal);
        Assert.Contains("opdsy_scan_duration", text, StringComparison.Ordinal);
        Assert.Contains("opdsy_cache_size", text, StringComparison.Ordinal);
        Assert.Contains("http_server_request_duration", text, StringComparison.Ordinal);
        Assert.Contains("library=\"Books\"", text, StringComparison.Ordinal);
        Assert.DoesNotContain(books.Path, text, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(null, "/metrics")]
    [InlineData("short", "/metrics")]
    [InlineData(MetricsToken, "/opds/metrics")]
    [InlineData(MetricsToken, "metrics")]
    public void Enabled_metrics_need_a_strong_token_and_a_free_path(string? token, string path)
    {
        var result = new MetricsOptionsValidator().Validate(null, new MetricsOptions { Enabled = true, Token = token, Path = path });

        Assert.True(result.Failed);
        Assert.True(new MetricsOptionsValidator().Validate(null, new MetricsOptions { Enabled = false, Token = token, Path = path }).Succeeded);
        Assert.True(new MetricsOptionsValidator().Validate(null, new MetricsOptions { Enabled = true, Token = MetricsToken, Path = "/internal/metrics" }).Succeeded);
    }

    [Fact]
    public async Task A_server_with_metrics_enabled_and_no_token_refuses_to_start()
    {
        using var books = new TestDirectory("opdsy-ops-");
        await using var factory = CreateServer(books, new Dictionary<string, string?> { ["Opdsy:Metrics:Enabled"] = "true" });

        var error = Assert.ThrowsAny<Exception>(() => factory.CreateClient());

        Assert.Contains("Opdsy:Metrics:Token", Flatten(error), StringComparison.Ordinal);
    }

    [Fact]
    public void Log_timestamps_use_the_configured_time_zone()
    {
        var zone = TimeZoneInfo.CreateCustomTimeZone("Test/Plus2", TimeSpan.FromHours(2), "Plus two", "Plus two");
        var formatter = new LocalTimestampFormatter(new ZoneTimeProvider(zone));
        var utcFormatter = new LocalTimestampFormatter(new ZoneTimeProvider(TimeZoneInfo.Utc));
        var logEvent = new LogEvent(new DateTimeOffset(2026, 3, 4, 5, 6, 7, TimeSpan.Zero), LogEventLevel.Information, null, new MessageTemplateParser().Parse("Hello {Name}"), [new LogEventProperty("Name", new ScalarValue("reader"))]);

        using var local = new StringWriter(CultureInfo.InvariantCulture);
        using var utc = new StringWriter(CultureInfo.InvariantCulture);
        formatter.Format(logEvent, local);
        utcFormatter.Format(logEvent, utc);
        using var localBody = JsonDocument.Parse(local.ToString());
        using var utcBody = JsonDocument.Parse(utc.ToString());

        Assert.Equal("2026-03-04T07:06:07.0000000+02:00", localBody.RootElement.GetProperty("@t").GetString());
        Assert.Equal("2026-03-04T05:06:07.0000000+00:00", utcBody.RootElement.GetProperty("@t").GetString());
        Assert.Equal("Hello \"reader\"", localBody.RootElement.GetProperty("@m").GetString());
        Assert.Equal(DateTimeOffset.Parse(localBody.RootElement.GetProperty("@t").GetString()!, CultureInfo.InvariantCulture), logEvent.Timestamp);
    }

    internal static OpdsyServerFactory CreateServer(TestDirectory books, IDictionary<string, string?>? extra = null, Action<IServiceCollection>? services = null)
    {
        Directory.CreateDirectory(books.Combine("library"));
        if (!File.Exists(books.Combine("library", "existing.epub")))
        {
            new EpubBuilder { Title = "Existing" }.WriteTo(books.Combine("library", "existing.epub"));
        }

        var settings = new Dictionary<string, string?>
        {
            ["Opdsy:Setup:AdminUser"] = Admin,
            ["Opdsy:Setup:AdminPassword"] = AdminPassword,
            ["Opdsy:BooksDirectory"] = books.Path,
            ["Opdsy:Scanning:WatcherEnabled"] = "false",
            ["Opdsy:Libraries:0:Name"] = "Books",
            ["Opdsy:Libraries:0:Path"] = "library",
        };
        foreach (var (key, value) in extra ?? new Dictionary<string, string?>())
        {
            settings[key] = value;
        }

        return new OpdsyServerFactory(settings, configureServices: services);
    }

    internal static async Task<HttpClient> CreateReaderAsync(OpdsyServerFactory factory, HttpClient admin, string userName, string password)
    {
        using var created = await admin.PostAsJsonAsync(new Uri("/api/admin/users", UriKind.Relative), new { userName, password, role = "reader" }, Token);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        return factory.CreateClient(userName, password);
    }

    internal static async Task<int> WaitForLibraryAsync(HttpClient client, int publications = 1)
    {
        var id = 0;
        await WaitUntilAsync(async () =>
        {
            using var response = await client.GetAsync(new Uri("/api/admin/libraries", UriKind.Relative), Token);
            if (response.StatusCode != HttpStatusCode.OK)
            {
                return false;
            }

            using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Token));
            var library = body.RootElement[0];
            id = library.GetProperty("id").GetInt32();
            return library.GetProperty("counts").GetProperty("publications").GetInt32() == publications && !library.GetProperty("scanning").GetBoolean();
        });
        return id;
    }

    internal static Task WaitUntilAsync(Func<bool> condition) => WaitUntilAsync(() => Task.FromResult(condition()));

    internal static async Task WaitUntilAsync(Func<Task<bool>> condition)
    {
        for (var attempt = 0; attempt < 200; attempt++)
        {
            if (await condition())
            {
                return;
            }

            await Task.Delay(50, Token);
        }

        throw new TimeoutException("The condition was not met in time.");
    }

    private static async Task<string> WaitForMetricsAsync(HttpClient client, string expected)
    {
        var text = string.Empty;
        await WaitUntilAsync(async () =>
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, new Uri("/metrics", UriKind.Relative));
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", MetricsToken);
            using var response = await client.SendAsync(request, Token);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            text = await response.Content.ReadAsStringAsync(Token);
            return text.Contains(expected, StringComparison.Ordinal);
        });
        return text;
    }

    private static async Task<int> RunRestoreAsync(string[] args, Dictionary<string, string?> environment)
    {
        using var output = new StringWriter(CultureInfo.InvariantCulture);
        using var error = new StringWriter(CultureInfo.InvariantCulture);
        var exit = await RestoreCommand.RunAsync(args, output, error, k => environment.GetValueOrDefault(k), TimeProvider.System, Token);
        Assert.NotEqual(exit == 0, error.ToString().Length > 0);
        return exit;
    }

    private static string Flatten(Exception exception) => exception switch
    {
        AggregateException aggregate => string.Join(" ", aggregate.InnerExceptions.Select(Flatten)),
        OptionsValidationException options => string.Join(" ", options.Failures),
        { InnerException: { } inner } => exception.Message + " " + Flatten(inner),
        _ => exception.Message,
    };

    private sealed class ZoneTimeProvider(TimeZoneInfo zone) : TimeProvider
    {
        public override TimeZoneInfo LocalTimeZone => zone;
    }
}
