using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Opdsy.Server.Data;
using Opdsy.Server.Data.Entities;

namespace Opdsy.Server.Auth.WebLibrary;

public sealed class WebLibraryOptions
{
    public const string SectionName = "Opdsy:WebLibrary";

    public bool Enabled { get; set; } = true;
}

public sealed record WebLibraryStatus(bool Enabled, bool Configured, bool Setting);

public sealed class WebLibraryState(IServiceScopeFactory scopes, IOptions<WebLibraryOptions> options, TimeProvider clock)
{
    public const string SettingKey = "web-library.enabled";
    private static readonly TimeSpan CacheLifetime = TimeSpan.FromMinutes(1);
    private readonly Lock gate = new();
    private bool? cached;
    private DateTimeOffset expires;

    public bool Configured => options.Value.Enabled;

    public async ValueTask<bool> IsEnabledAsync(CancellationToken cancellationToken)
    {
        if (!Configured)
        {
            return false;
        }

        return await SettingAsync(cancellationToken);
    }

    public async Task<WebLibraryStatus> StatusAsync(CancellationToken cancellationToken)
    {
        var setting = await SettingAsync(cancellationToken);
        return new WebLibraryStatus(Configured && setting, Configured, setting);
    }

    public async Task SetAsync(bool enabled, CancellationToken cancellationToken)
    {
        await using (var scope = scopes.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<OpdsyDbContext>();
            var row = await db.Settings.FirstOrDefaultAsync(s => s.Key == SettingKey, cancellationToken);
            var text = enabled ? "true" : "false";
            if (row is null)
            {
                db.Settings.Add(new Setting { Key = SettingKey, Value = text });
            }
            else
            {
                row.Value = text;
            }

            await db.SaveChangesAsync(cancellationToken);
        }

        lock (gate)
        {
            cached = enabled;
            expires = clock.GetUtcNow() + CacheLifetime;
        }
    }

    private async ValueTask<bool> SettingAsync(CancellationToken cancellationToken)
    {
        lock (gate)
        {
            if (cached is { } value && clock.GetUtcNow() < expires)
            {
                return value;
            }
        }

        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<OpdsyDbContext>();
        var text = await db.Settings.AsNoTracking().Where(s => s.Key == SettingKey).Select(s => s.Value).FirstOrDefaultAsync(cancellationToken);
        var enabled = !bool.TryParse(text, out var parsed) || parsed;
        lock (gate)
        {
            cached = enabled;
            expires = clock.GetUtcNow() + CacheLifetime;
        }

        return enabled;
    }
}
