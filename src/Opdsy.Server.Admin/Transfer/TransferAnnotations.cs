using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using Opdsy.Server.Data;
using Opdsy.Server.Data.Entities;

namespace Opdsy.Server.Admin.Transfer;

internal static class TransferAnnotations
{
    private const int MaxDocument = 32 * 1024;
    private static readonly string[] Motivations = ["highlighting", "commenting", "bookmarking"];

    public static bool IsValid(TransferAnnotation item) =>
        item.Id is { Length: > 9 and <= 45 } id
        && id.StartsWith("urn:uuid:", StringComparison.Ordinal)
        && Guid.TryParse(id.AsSpan(9), out _)
        && item.Document is { Length: > 0 and <= MaxDocument }
        && Parse(item.Document) is not null;

    public static async Task<IReadOnlyList<TransferAnnotation>> ExportAsync(OpdsyDbContext db, PublicationLocator locator, CancellationToken cancellationToken)
    {
        var rows = await db.Annotations.AsNoTracking().OrderBy(a => a.UserId).ThenBy(a => a.Created)
            .Select(a => new { a.PublicationId, a.User!.UserName, a.Id, a.Modified, a.Document })
            .ToListAsync(cancellationToken);
        return [.. rows
            .Select(a => (Row: a, Key: locator.KeyOf(a.PublicationId)))
            .Where(a => a.Key is not null)
            .Select(a => new TransferAnnotation(a.Row.UserName, a.Key!.Library, a.Key.Path, a.Row.Id, a.Row.Modified, a.Row.Document))];
    }

    public static async Task<(int, List<TransferAnnotation>)> ApplyAsync(
        OpdsyDbContext db,
        IReadOnlyList<TransferAnnotation> items,
        PublicationLocator locator,
        CancellationToken cancellationToken)
    {
        var remaining = new List<TransferAnnotation>();
        if (items.Count == 0)
        {
            return (0, remaining);
        }

        var users = (await db.Users.AsNoTracking().Select(u => new { u.Id, u.UserName }).ToListAsync(cancellationToken))
            .ToDictionary(u => u.UserName, u => u.Id, StringComparer.OrdinalIgnoreCase);
        var identifiers = await db.Publications.AsNoTracking().ToDictionaryAsync(p => p.Id, p => p.Identifier, cancellationToken);
        var existing = await db.Annotations.ToDictionaryAsync(a => (a.UserId, a.Id), cancellationToken);
        var applied = 0;
        foreach (var item in items)
        {
            if (!users.TryGetValue(item.UserName, out var userId))
            {
                continue;
            }

            if (locator.Find(item.Library, item.Path) is not { } publicationId)
            {
                remaining.Add(item);
                continue;
            }

            if (Upsert(db, existing, item, userId, publicationId, identifiers[publicationId]))
            {
                applied++;
            }
        }

        await db.SaveChangesAsync(cancellationToken);
        return (applied, remaining);
    }

    private static bool Upsert(OpdsyDbContext db, Dictionary<(int, string), Annotation> existing, TransferAnnotation item, int userId, int publicationId, string identifier)
    {
        if (Parse(item.Document) is not { } document)
        {
            return false;
        }

        var current = existing.GetValueOrDefault((userId, item.Id));
        if (current is not null && current.Modified >= item.Modified)
        {
            return false;
        }

        document.Target["scope"] = identifier;
        var json = document.Root.ToJsonString();
        if (current is null)
        {
            current = new Annotation { UserId = userId, Id = item.Id, Motivation = document.Motivation, Document = json };
            db.Annotations.Add(current);
            existing[(userId, item.Id)] = current;
        }

        current.PublicationId = publicationId;
        current.Motivation = document.Motivation;
        current.Created = document.Created;
        current.Modified = item.Modified;
        current.Document = json;
        return true;
    }

    private static ParsedAnnotation? Parse(string text)
    {
        try
        {
            if (JsonNode.Parse(text) is not JsonObject root || root["target"] is not JsonObject target)
            {
                return null;
            }

            var motivation = root["motivation"]?.GetValue<string>();
            var created = root["created"]?.GetValue<DateTimeOffset>();
            return motivation is not null && Motivations.Contains(motivation) && created is { } value
                ? new ParsedAnnotation(root, target, motivation, value)
                : null;
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException or FormatException)
        {
            return null;
        }
    }

    private sealed record ParsedAnnotation(JsonObject Root, JsonObject Target, string Motivation, DateTimeOffset Created);
}
