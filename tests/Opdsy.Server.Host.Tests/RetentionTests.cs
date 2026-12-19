using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Opdsy.Server.Admin.Logs;
using Opdsy.Server.Admin.Maintenance;
using Opdsy.Server.Admin.Settings;
using Opdsy.Server.Data;
using Opdsy.Server.Data.Entities;
using Opdsy.Server.Testing;
using static Opdsy.Server.Host.Tests.OperationsTests;

namespace Opdsy.Server.Host.Tests;

public sealed class RetentionTests
{
    private const string Admin = "admin";
    private const string AdminPassword = "correct horse battery";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Administrators_can_set_how_long_security_events_are_kept()
    {
        using var books = new TestDirectory("opdsy-ops-");
        await using var factory = CreateServer(books, new Dictionary<string, string?> { ["Opdsy:Backup:Enabled"] = "false" });
        using var admin = factory.CreateClient(Admin, AdminPassword);
        await WaitForLibraryAsync(admin);
        using var reader = await CreateReaderAsync(factory, admin, "reader", "reader password one");
        var now = DateTimeOffset.UtcNow;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<OpdsyDbContext>();
            db.AuditEvents.AddRange(
                new AuditEvent { Type = "old.one", OccurredAt = now.AddDays(-40) },
                new AuditEvent { Type = "old.two", OccurredAt = now.AddDays(-31) },
                new AuditEvent { Type = "recent", OccurredAt = now.AddDays(-29) });
            await db.SaveChangesAsync(Token);
        }

        var retention = new Uri("/api/admin/audit/retention", UriKind.Relative);
        using var initial = await admin.GetAsync(retention, Token);
        using var initialBody = JsonDocument.Parse(await initial.Content.ReadAsStringAsync(Token));
        Assert.Equal(JsonValueKind.Null, initialBody.RootElement.GetProperty("maxAgeDays").ValueKind);
        Assert.Equal(365, initialBody.RootElement.GetProperty("defaultDays").GetInt32());
        Assert.Equal(365, initialBody.RootElement.GetProperty("effectiveDays").GetInt32());

        using var forbidden = await reader.PutAsJsonAsync(retention, new { maxAgeDays = 30 }, Token);
        using var forbiddenRead = await reader.GetAsync(retention, Token);
        using var tooShort = await admin.PutAsJsonAsync(retention, new { maxAgeDays = 6 }, Token);
        using var tooLong = await admin.PutAsJsonAsync(retention, new { maxAgeDays = 3651 }, Token);
        using var badPreview = await admin.GetAsync(new Uri("/api/admin/audit/retention/expired?days=1", UriKind.Relative), Token);
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, forbiddenRead.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, tooShort.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, tooLong.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, badPreview.StatusCode);

        using var preview = await admin.GetAsync(new Uri("/api/admin/audit/retention/expired?days=30", UriKind.Relative), Token);
        using var previewBody = JsonDocument.Parse(await preview.Content.ReadAsStringAsync(Token));
        Assert.Equal(2, previewBody.RootElement.GetProperty("count").GetInt32());

        using var set = await admin.PutAsJsonAsync(retention, new { maxAgeDays = 30 }, Token);
        using var setBody = JsonDocument.Parse(await set.Content.ReadAsStringAsync(Token));
        Assert.Equal(HttpStatusCode.OK, set.StatusCode);
        Assert.Equal(30, setBody.RootElement.GetProperty("maxAgeDays").GetInt32());
        Assert.Equal(30, setBody.RootElement.GetProperty("effectiveDays").GetInt32());
        using (var scope = factory.Services.CreateScope())
        {
            var types = await scope.ServiceProvider.GetRequiredService<OpdsyDbContext>().AuditEvents.Select(e => e.Type).ToListAsync(Token);
            Assert.Contains("recent", types);
            Assert.DoesNotContain("old.one", types);
            Assert.DoesNotContain("old.two", types);
        }

        using var cleared = await admin.PutAsJsonAsync(retention, new { maxAgeDays = (int?)null }, Token);
        using var clearedBody = JsonDocument.Parse(await cleared.Content.ReadAsStringAsync(Token));
        using var audit = await admin.GetAsync(new Uri("/api/admin/audit?limit=5", UriKind.Relative), Token);
        var auditText = await audit.Content.ReadAsStringAsync(Token);
        Assert.Equal(JsonValueKind.Null, clearedBody.RootElement.GetProperty("maxAgeDays").ValueKind);
        Assert.Equal(365, clearedBody.RootElement.GetProperty("effectiveDays").GetInt32());
        Assert.Contains("audit.retention-changed", auditText, StringComparison.Ordinal);
        Assert.Contains("removed 2 events", auditText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Administrators_can_set_the_server_log_size()
    {
        using var books = new TestDirectory("opdsy-ops-");
        await using var factory = CreateServer(books, new Dictionary<string, string?> { ["Opdsy:Backup:Enabled"] = "false" });
        using var admin = factory.CreateClient(Admin, AdminPassword);
        await WaitForLibraryAsync(admin);
        using var reader = await CreateReaderAsync(factory, admin, "reader", "reader password one");
        var buffer = factory.Services.GetRequiredService<LogBuffer>();
        var retention = new Uri("/api/admin/logs/retention", UriKind.Relative);

        using var initial = await admin.GetAsync(retention, Token);
        using var initialBody = JsonDocument.Parse(await initial.Content.ReadAsStringAsync(Token));
        Assert.Equal(JsonValueKind.Null, initialBody.RootElement.GetProperty("capacity").ValueKind);
        Assert.Equal(1000, initialBody.RootElement.GetProperty("effectiveCapacity").GetInt32());
        Assert.Equal(1000, buffer.Capacity);

        using var forbidden = await reader.PutAsJsonAsync(retention, new { capacity = 500 }, Token);
        using var tooSmall = await admin.PutAsJsonAsync(retention, new { capacity = 99 }, Token);
        using var tooLarge = await admin.PutAsJsonAsync(retention, new { capacity = 10001 }, Token);
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, tooSmall.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, tooLarge.StatusCode);

        for (var i = 0; i < 150; i++)
        {
            buffer.Add(DateTimeOffset.UtcNow, "Information", "Test", $"filler {i}", null);
        }

        using var set = await admin.PutAsJsonAsync(retention, new { capacity = 100 }, Token);
        using var setBody = JsonDocument.Parse(await set.Content.ReadAsStringAsync(Token));
        Assert.Equal(HttpStatusCode.OK, set.StatusCode);
        Assert.Equal(100, setBody.RootElement.GetProperty("capacity").GetInt32());
        Assert.Equal(100, buffer.Capacity);
        Assert.True(buffer.Read(null, int.MaxValue).Count <= 100);
        Assert.Equal("100", await factory.Services.GetRequiredService<AdminSettingsStore>().GetStringAsync(LogRetentionService.CapacityKey, Token));

        using var cleared = await admin.PutAsJsonAsync(retention, new { capacity = (int?)null }, Token);
        using var clearedBody = JsonDocument.Parse(await cleared.Content.ReadAsStringAsync(Token));
        using var audit = await admin.GetAsync(new Uri("/api/admin/audit?limit=5", UriKind.Relative), Token);
        Assert.Equal(1000, clearedBody.RootElement.GetProperty("effectiveCapacity").GetInt32());
        Assert.Equal(1000, buffer.Capacity);
        Assert.Contains("logs.retention-changed", await audit.Content.ReadAsStringAsync(Token), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Housekeeping_keeps_security_events_for_a_year_when_nothing_is_set()
    {
        using var books = new TestDirectory("opdsy-admin-");
        await using var factory = CreateServer(books, new Dictionary<string, string?> { ["Opdsy:Backup:Enabled"] = "false" });
        using var admin = factory.CreateClient(Admin, AdminPassword);
        var now = DateTimeOffset.UtcNow;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<OpdsyDbContext>();
            db.AuditEvents.AddRange(
                new AuditEvent { Type = "too.old", OccurredAt = now.AddDays(-366) },
                new AuditEvent { Type = "within.a.year", OccurredAt = now.AddDays(-300) });
            await db.SaveChangesAsync(Token);
        }

        await factory.Services.GetRequiredService<AdminSettingsStore>().SetStringAsync(AuditRetentionService.MaxAgeKey, "not a number", Token);
        var result = await factory.Services.GetRequiredService<HousekeepingService>().RunOnceAsync(Token);

        using var check = factory.Services.CreateScope();
        var types = await check.ServiceProvider.GetRequiredService<OpdsyDbContext>().AuditEvents.Select(e => e.Type).ToListAsync(Token);
        Assert.Equal(1, result.AuditEvents);
        Assert.Contains("within.a.year", types);
        Assert.DoesNotContain("too.old", types);
    }

    [Fact]
    public async Task Housekeeping_uses_the_stored_security_event_retention()
    {
        using var books = new TestDirectory("opdsy-admin-");
        await using var factory = CreateServer(books, new Dictionary<string, string?> { ["Opdsy:Backup:Enabled"] = "false" });
        using var admin = factory.CreateClient(Admin, AdminPassword);
        var now = DateTimeOffset.UtcNow;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<OpdsyDbContext>();
            db.AuditEvents.AddRange(
                new AuditEvent { Type = "two.weeks", OccurredAt = now.AddDays(-15) },
                new AuditEvent { Type = "this.week", OccurredAt = now.AddDays(-6) });
            await db.SaveChangesAsync(Token);
        }

        await factory.Services.GetRequiredService<AdminSettingsStore>().SetStringAsync(AuditRetentionService.MaxAgeKey, "14", Token);
        var result = await factory.Services.GetRequiredService<HousekeepingService>().RunOnceAsync(Token);

        using var check = factory.Services.CreateScope();
        var types = await check.ServiceProvider.GetRequiredService<OpdsyDbContext>().AuditEvents.Select(e => e.Type).ToListAsync(Token);
        Assert.Equal(1, result.AuditEvents);
        Assert.Contains("this.week", types);
        Assert.DoesNotContain("two.weeks", types);
    }
}
