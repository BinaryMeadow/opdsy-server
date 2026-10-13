using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Opdsy.Server.Data.Entities;

namespace Opdsy.Server.Data.Search;

public static class SearchIndex
{
    public const string TableName = "PublicationSearch";
    public const string VersionSettingKey = "search-index-version";
    public const string CurrentVersion = "1";

    private const int BatchSize = 500;
    private const string DeleteSql = "DELETE FROM PublicationSearch WHERE rowid = $id";
    private const string DeleteAllSql = "DELETE FROM PublicationSearch";
    private const string InsertSql =
        "INSERT INTO PublicationSearch (rowid, title, subtitle, contributors, series, subjects, publisher, description) "
        + "VALUES ($id, $title, $subtitle, $contributors, $series, $subjects, $publisher, $description)";

    private static readonly string[] Columns = ["$title", "$subtitle", "$contributors", "$series", "$subjects", "$publisher", "$description"];

    internal static async Task RefreshAsync(OpdsyDbContext db, IReadOnlyCollection<int> ids, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(ids);
        foreach (var chunk in ids.Distinct().Chunk(BatchSize))
        {
            var documents = await LoadAsync(db, chunk, cancellationToken);
            await WriteAsync(db, chunk, documents, cancellationToken);
        }
    }

    public static async Task RebuildAsync(OpdsyDbContext db, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(db);
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await db.Database.ExecuteSqlRawAsync(DeleteAllSql, cancellationToken);
        var last = 0;
        while (true)
        {
            var ids = await db.Publications.AsNoTracking().Where(p => p.Id > last).OrderBy(p => p.Id).Take(BatchSize).Select(p => p.Id).ToListAsync(cancellationToken);
            if (ids.Count == 0)
            {
                break;
            }

            await WriteAsync(db, [], await LoadAsync(db, ids, cancellationToken), cancellationToken);
            last = ids[^1];
        }

        await StoreVersionAsync(db, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    public static async Task<bool> IsCurrentAsync(OpdsyDbContext db, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(db);
        var value = await db.Settings.AsNoTracking().Where(s => s.Key == VersionSettingKey).Select(s => s.Value).FirstOrDefaultAsync(cancellationToken);
        return value == CurrentVersion;
    }

    public static SearchDocument Describe(Publication publication)
    {
        ArgumentNullException.ThrowIfNull(publication);
        var contributors = publication.Contributors.OrderBy(c => c.Position).Select(c => c.Contributor?.Name);
        var series = publication.Groups.Select(g => g.Name).Prepend(publication.Series?.Name);
        return new SearchDocument(
            publication.Id,
            SearchText.Prepare(publication.Title),
            SearchText.Prepare(publication.Subtitle),
            SearchText.Prepare(Join(contributors)),
            SearchText.Prepare(Join(series)),
            SearchText.Prepare(Join(publication.Tags.Select(t => t.Name))),
            SearchText.Prepare(publication.Publisher),
            SearchText.Prepare(SearchText.PlainText(publication.Description)));
    }

    private static string Join(IEnumerable<string?> values) =>
        string.Join(" ; ", values.Where(v => !string.IsNullOrWhiteSpace(v)).Distinct(StringComparer.Ordinal));

    private static async Task<List<SearchDocument>> LoadAsync(OpdsyDbContext db, IReadOnlyCollection<int> ids, CancellationToken cancellationToken)
    {
        var publications = await db.Publications.AsNoTracking().AsSplitQuery()
            .Include(p => p.Series)
            .Include(p => p.Contributors).ThenInclude(c => c.Contributor)
            .Include(p => p.Tags)
            .Where(p => ids.Contains(p.Id))
            .ToListAsync(cancellationToken);
        return [.. publications.Select(Describe)];
    }

    private static async Task WriteAsync(OpdsyDbContext db, IReadOnlyCollection<int> removed, List<SearchDocument> documents, CancellationToken cancellationToken)
    {
        var connection = db.Database.GetDbConnection();
        var transaction = db.Database.CurrentTransaction?.GetDbTransaction();
        await using var delete = connection.CreateCommand();
        delete.CommandText = DeleteSql;
        Prepare(delete, transaction, "$id");
        foreach (var id in removed)
        {
            delete.Parameters[0].Value = id;
            await delete.ExecuteNonQueryAsync(cancellationToken);
        }

        await using var insert = connection.CreateCommand();
        insert.CommandText = InsertSql;
        Prepare(insert, transaction, ["$id", .. Columns]);
        foreach (var document in documents)
        {
            insert.Parameters[0].Value = document.Id;
            string[] values = [document.Title, document.Subtitle, document.Contributors, document.Series, document.Subjects, document.Publisher, document.Description];
            for (var i = 0; i < values.Length; i++)
            {
                insert.Parameters[i + 1].Value = values[i];
            }

            await insert.ExecuteNonQueryAsync(cancellationToken);
        }
    }

    private static void Prepare(DbCommand command, DbTransaction? transaction, params string[] parameters)
    {
        command.Transaction = transaction;
        foreach (var name in parameters)
        {
            var parameter = command.CreateParameter();
            parameter.ParameterName = name;
            command.Parameters.Add(parameter);
        }

    }

    private static async Task StoreVersionAsync(OpdsyDbContext db, CancellationToken cancellationToken)
    {
        var setting = await db.Settings.FirstOrDefaultAsync(s => s.Key == VersionSettingKey, cancellationToken);
        if (setting is null)
        {
            db.Settings.Add(new Setting { Key = VersionSettingKey, Value = CurrentVersion });
        }
        else
        {
            setting.Value = CurrentVersion;
        }

        await db.SaveChangesAsync(cancellationToken);
    }
}

public sealed record SearchDocument(int Id, string Title, string Subtitle, string Contributors, string Series, string Subjects, string Publisher, string Description);
