using System.Globalization;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Routing;
using Microsoft.Data.Sqlite;
using Opdsy.Server.Admin.Backups;
using Opdsy.Server.Admin.Logs;
using Opdsy.Server.Admin.Maintenance;
using Opdsy.Server.Admin.Transfer;
using Opdsy.Server.Auth;
using Opdsy.Server.Auth.Audit;
using Opdsy.Server.Auth.Http;
using Opdsy.Server.Auth.Users;

namespace Opdsy.Server.Admin;

public static class OperationsEndpoints
{
    public const string BackupMediaType = "application/vnd.sqlite3";

    public static void MapOperations(RouteGroupBuilder admin)
    {
        ArgumentNullException.ThrowIfNull(admin);
        admin.MapGet("/backups", async (BackupService backups, CancellationToken ct) => TypedResults.Ok(await backups.StatusAsync(ct)));
        admin.MapPut("/backups/retention", UpdateRetentionAsync);
        admin.MapPost("/backups", CreateBackupAsync);
        admin.MapGet("/audit/retention", async (AuditRetentionService retention, CancellationToken ct) => TypedResults.Ok(await retention.StatusAsync(ct)));
        admin.MapGet("/audit/retention/expired", ExpiredAuditEventsAsync);
        admin.MapPut("/audit/retention", UpdateAuditRetentionAsync);
        admin.MapGet("/logs/retention", async (LogRetentionService retention, CancellationToken ct) => TypedResults.Ok(await retention.StatusAsync(ct)));
        admin.MapPut("/logs/retention", UpdateLogRetentionAsync);
        admin.MapGet("/backups/{name}", (string name, BackupService backups) =>
            backups.Find(name) is { } backup
                ? Results.File(backup.FullPath, BackupMediaType, backup.Name)
                : TypedResults.Problem("Backup not found.", statusCode: StatusCodes.Status404NotFound, title: "Not found"))
            .WithMetadata(SecureTransportMetadata.Instance);
        admin.MapDelete("/backups/{name}", DeleteBackupAsync);
        admin.MapGet("/export", ExportAsync).WithMetadata(SecureTransportMetadata.Instance);
        admin.MapPost("/import", ImportAsync).WithMetadata(SecureTransportMetadata.Instance);
        admin.MapGet("/users/{id:int}/progress", UserProgressAsync).WithMetadata(SecureTransportMetadata.Instance);
    }

    private static async Task<IResult> CreateBackupAsync(HttpContext context, BackupService backups, IAuditLog audit, CancellationToken ct)
    {
        try
        {
            var backup = await backups.CreateAsync(ct);
            await audit.WriteAsync(new AuditEntry(AuditEventTypes.BackupCreated, AuditActor.From(context), $"Created database backup {backup.Name}."), ct);
            return Results.Json(new BackupSummary(backup.Name, backup.Length, backup.CreatedAt), statusCode: StatusCodes.Status201Created);
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or SqliteException)
        {
            return TypedResults.Problem("The backup could not be created. Check the server log for details.", statusCode: StatusCodes.Status500InternalServerError, title: "Backup failed");
        }
    }

    private static async Task<IResult> UpdateRetentionAsync(BackupRetentionRequest request, HttpContext context, BackupService backups, IAuditLog audit, CancellationToken ct)
    {
        if (!BackupService.IsValidMaxAge(request.MaxAgeDays))
        {
            return Invalid($"The maximum age must be between 1 and {BackupService.MaxAgeDaysLimit} days.", []);
        }

        var removed = await backups.SetMaxAgeDaysAsync(request.MaxAgeDays, ct);
        var policy = request.MaxAgeDays is { } days ? $"delete backups older than {days} days" : "keep backups regardless of age";
        await audit.WriteAsync(new AuditEntry(AuditEventTypes.BackupRetentionChanged, AuditActor.From(context), $"Set backup retention to {policy}; removed {removed.Count} backups."), ct);
        return TypedResults.Ok(await backups.StatusAsync(ct));
    }

    private static async Task<IResult> ExpiredAuditEventsAsync(int? days, AuditRetentionService retention, CancellationToken ct) =>
        days is { } value && AuditRetentionService.IsValidMaxAge(value)
            ? TypedResults.Ok(new AuditRetentionPreview(await retention.CountExpiredAsync(value, ct)))
            : InvalidAuditAge();

    private static async Task<IResult> UpdateAuditRetentionAsync(AuditRetentionRequest request, HttpContext context, AuditRetentionService retention, IAuditLog audit, CancellationToken ct)
    {
        if (!AuditRetentionService.IsValidMaxAge(request.MaxAgeDays))
        {
            return InvalidAuditAge();
        }

        var removed = await retention.SetMaxAgeDaysAsync(request.MaxAgeDays, ct);
        var status = await retention.StatusAsync(ct);
        var policy = request.MaxAgeDays is { } days ? $"{days} days" : $"the server default of {status.DefaultDays} days";
        await audit.WriteAsync(new AuditEntry(AuditEventTypes.AuditRetentionChanged, AuditActor.From(context), $"Set security event retention to {policy}; removed {removed} events."), ct);
        return TypedResults.Ok(status);
    }

    private static async Task<IResult> UpdateLogRetentionAsync(LogRetentionRequest request, HttpContext context, LogRetentionService retention, IAuditLog audit, CancellationToken ct)
    {
        if (!LogRetentionService.IsValidCapacity(request.Capacity))
        {
            return Invalid($"The server log size must be between {LogBuffer.MinCapacity} and {LogBuffer.MaxCapacity} messages.", []);
        }

        await retention.SetCapacityAsync(request.Capacity, ct);
        var status = await retention.StatusAsync(ct);
        var policy = request.Capacity is null ? $"the default of {status.EffectiveCapacity}" : status.EffectiveCapacity.ToString(CultureInfo.InvariantCulture);
        await audit.WriteAsync(new AuditEntry(AuditEventTypes.LogRetentionChanged, AuditActor.From(context), $"Set the server log size to {policy} messages."), ct);
        return TypedResults.Ok(status);
    }

    private static Microsoft.AspNetCore.Http.HttpResults.ProblemHttpResult InvalidAuditAge() =>
        Invalid($"The maximum age must be between {AuditRetentionService.MinDays} and {AuditRetentionService.MaxDays} days.", []);

    private static async Task<IResult> DeleteBackupAsync(string name, HttpContext context, BackupService backups, IAuditLog audit, CancellationToken ct)
    {
        if (!await backups.DeleteAsync(name, ct))
        {
            return TypedResults.Problem("Backup not found.", statusCode: StatusCodes.Status404NotFound, title: "Not found");
        }

        await audit.WriteAsync(new AuditEntry(AuditEventTypes.BackupDeleted, AuditActor.From(context), $"Deleted database backup {name}."), ct);
        return Results.NoContent();
    }

    private static async Task<IResult> ExportAsync(HttpContext context, TransferExporter exporter, IAuditLog audit, TimeProvider time, CancellationToken ct)
    {
        var contents = await exporter.ExportAsync(ct);
        var buffer = new MemoryStream();
        TransferArchive.Write(buffer, contents);
        buffer.Position = 0;
        await audit.WriteAsync(new AuditEntry(AuditEventTypes.DataExported, AuditActor.From(context), $"Exported {contents.Users.Count} users, {contents.Metadata.Count} metadata edits, {contents.Progress.Count} reading positions and {contents.Favourites.Count} favourites."), ct);
        var stamp = time.GetUtcNow().UtcDateTime.ToString("yyyyMMdd'T'HHmmss'Z'", CultureInfo.InvariantCulture);
        return Results.File(buffer, TransferArchive.MediaType, $"opdsy-export-{stamp}.zip");
    }

    private static async Task<IResult> ImportAsync(HttpContext context, TransferImporter importer, IAuditLog audit, CancellationToken ct)
    {
        if (context.Request.ContentLength is > TransferArchive.MaxArchiveBytes)
        {
            return TooLarge();
        }

        if (context.Features.Get<IHttpMaxRequestBodySizeFeature>() is { IsReadOnly: false } limit)
        {
            limit.MaxRequestBodySize = TransferArchive.MaxArchiveBytes;
        }

        using var buffer = new MemoryStream();
        if (!await CopyBoundedAsync(context.Request.Body, buffer, ct))
        {
            return TooLarge();
        }

        buffer.Position = 0;
        try
        {
            var summary = await importer.ImportAsync(TransferArchive.Read(buffer), ct);
            await audit.WriteAsync(new AuditEntry(AuditEventTypes.DataImported, AuditActor.From(context), $"Imported {summary.UsersImported} users, {summary.MetadataImported} metadata edits, {summary.ProgressImported} reading positions, {summary.FavouritesImported} favourites and {summary.AnnotationsImported} annotations; {summary.Pending} pending."), ct);
            return TypedResults.Ok(summary);
        }
        catch (TransferException ex)
        {
            return Invalid(ex.Message, []);
        }
        catch (TransferValidationException ex)
        {
            return Invalid(ex.Message, ex.Errors);
        }
    }

    private static async Task<IResult> UserProgressAsync(int id, TransferExporter exporter, CancellationToken ct)
    {
        if (await exporter.UserProgressAsync(id, ct) is not { } export)
        {
            return TypedResults.Problem("User not found.", statusCode: StatusCodes.Status404NotFound, title: "Not found");
        }

        var bytes = JsonSerializer.SerializeToUtf8Bytes(export, TransferJsonContext.Default.UserProgressExport);
        return Results.File(bytes, "application/json", $"opdsy-progress-{SafeFileName(export.UserName)}.json");
    }

    private static async Task<bool> CopyBoundedAsync(Stream source, MemoryStream destination, CancellationToken ct)
    {
        var chunk = new byte[81920];
        int read;
        while ((read = await source.ReadAsync(chunk, ct)) > 0)
        {
            if (destination.Length + read > TransferArchive.MaxArchiveBytes)
            {
                return false;
            }

            await destination.WriteAsync(chunk.AsMemory(0, read), ct);
        }

        return destination.Length > 0;
    }

    private static string SafeFileName(string value) =>
        new([.. value.Select(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' ? c : '_')]);

    private static Microsoft.AspNetCore.Http.HttpResults.ProblemHttpResult TooLarge() =>
        TypedResults.Problem("The archive must be a non-empty file of up to 256 MB.", statusCode: StatusCodes.Status413PayloadTooLarge, title: "Payload too large");

    private static Microsoft.AspNetCore.Http.HttpResults.ProblemHttpResult Invalid(string detail, IReadOnlyList<string> errors) =>
        TypedResults.Problem(detail, statusCode: StatusCodes.Status400BadRequest, title: "Bad request", extensions: new Dictionary<string, object?> { ["errors"] = errors });
}
