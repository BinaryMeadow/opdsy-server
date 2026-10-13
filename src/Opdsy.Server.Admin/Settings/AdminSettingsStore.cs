using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Opdsy.Server.Data;
using Opdsy.Server.Data.Entities;

namespace Opdsy.Server.Admin.Settings;

public sealed class AdminSettingsStore(IServiceScopeFactory scopes)
{
    public const string UpdateChecksKey = "admin.update-checks";

    public async Task<bool?> GetBooleanAsync(string key, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<OpdsyDbContext>();
        var value = await db.Settings.AsNoTracking().Where(s => s.Key == key).Select(s => s.Value).FirstOrDefaultAsync(cancellationToken);
        return bool.TryParse(value, out var parsed) ? parsed : null;
    }

    public async Task SetBooleanAsync(string key, bool value, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<OpdsyDbContext>();
        var row = await db.Settings.FirstOrDefaultAsync(s => s.Key == key, cancellationToken);
        var text = value ? bool.TrueString.ToLowerInvariant() : bool.FalseString.ToLowerInvariant();
        if (row is null)
        {
            db.Settings.Add(new Setting { Key = key, Value = text });
        }
        else
        {
            row.Value = text;
        }

        await db.SaveChangesAsync(cancellationToken);
    }
}
