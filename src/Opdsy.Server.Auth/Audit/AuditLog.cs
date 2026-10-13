using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Opdsy.Server.Auth.Users;
using Opdsy.Server.Data;
using Opdsy.Server.Data.Entities;

namespace Opdsy.Server.Auth.Audit;

public sealed record AuditEntry(string Type, AuditActor Actor, string? Detail = null);

public interface IAuditLog
{
    Task WriteAsync(AuditEntry entry, CancellationToken cancellationToken);
}

internal sealed partial class AuditLog(IServiceScopeFactory scopeFactory, TimeProvider time, ILogger<AuditLog> logger) : IAuditLog
{
    public async Task WriteAsync(AuditEntry entry, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(entry);
        var record = new AuditEvent
        {
            OccurredAt = time.GetUtcNow(),
            Type = Truncate(entry.Type, 64)!,
            UserId = entry.Actor.UserId,
            UserName = Truncate(entry.Actor.UserName, 64),
            RemoteAddress = Truncate(entry.Actor.RemoteAddress, 64),
            Detail = Truncate(entry.Detail, 500),
        };

        Recorded(logger, record.Type, record.UserId, record.UserName, record.RemoteAddress, record.Detail);
        await using var scope = scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<OpdsyDbContext>();
        db.AuditEvents.Add(record);
        await db.SaveChangesAsync(CancellationToken.None);
    }

    private static string? Truncate(string? value, int length) =>
        value is null || value.Length <= length ? value : value[..length];

    [LoggerMessage(EventId = 3100, Level = LogLevel.Information, Message = "Audit {AuditType} user {AuditUserId} {AuditUserName} from {RemoteAddress}: {AuditDetail}")]
    private static partial void Recorded(ILogger logger, string auditType, int? auditUserId, string? auditUserName, string? remoteAddress, string? auditDetail);
}
