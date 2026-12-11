using System.Data.Common;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Opdsy.Server.Data;

public sealed partial class CatalogueVersion
{
    private const int CatalogueFlag = 1;
    private const int ProgressFlag = 2;
    private const int ScansFlag = 4;

    private static readonly HashSet<string> UnrelatedTables = new(StringComparer.OrdinalIgnoreCase)
    {
        "AuditEvents", "LibraryScans", "AppPasswords", "Settings", "Users", "PageIndexes", "PageEntries",
    };

    private readonly ConditionalWeakTable<DbTransaction, StrongBox<int>> pending = [];
    private long catalogue;
    private long progress;
    private long scans;

    public long Catalogue => Interlocked.Read(ref catalogue);

    public long Progress => Interlocked.Read(ref progress);

    public long Scans => Interlocked.Read(ref scans);

    internal void Executed(DbCommand command)
    {
        var flags = Classify(command.CommandText);
        if (flags == 0)
        {
            return;
        }

        if (command.Transaction is { } transaction)
        {
            var box = pending.GetValue(transaction, _ => new StrongBox<int>());
            lock (box)
            {
                box.Value |= flags;
            }
        }

        Bump(flags);
    }

    internal void Committed(DbTransaction transaction)
    {
        if (pending.TryGetValue(transaction, out var box))
        {
            pending.Remove(transaction);
            Bump(box.Value);
        }
    }

    internal void Ended(DbTransaction transaction) => pending.Remove(transaction);

    private static int Classify(string commandText)
    {
        var flags = 0;
        var tables = WrittenTable().Matches(SeenMarker().Replace(commandText, string.Empty)).Select(match => match.Groups["table"].Value);
        foreach (var table in tables)
        {
            if (string.Equals(table, "ReadingProgress", StringComparison.OrdinalIgnoreCase) || string.Equals(table, "Favourites", StringComparison.OrdinalIgnoreCase)
                || string.Equals(table, "FolderFavourites", StringComparison.OrdinalIgnoreCase))
            {
                flags |= ProgressFlag;
            }
            else if (string.Equals(table, "LibraryScans", StringComparison.OrdinalIgnoreCase))
            {
                flags |= ScansFlag;
            }
            else if (!UnrelatedTables.Contains(table))
            {
                flags |= CatalogueFlag;
            }
        }

        return flags;
    }

    private void Bump(int flags)
    {
        if ((flags & CatalogueFlag) != 0)
        {
            Interlocked.Increment(ref catalogue);
        }

        if ((flags & ProgressFlag) != 0)
        {
            Interlocked.Increment(ref progress);
        }

        if ((flags & ScansFlag) != 0)
        {
            Interlocked.Increment(ref scans);
        }
    }

    [GeneratedRegex(@"\b(?:INSERT\s+(?:OR\s+\w+\s+)?INTO|REPLACE\s+INTO|UPDATE(?:\s+OR\s+\w+)?|DELETE\s+FROM)\s+[""\[`]?(?<table>\w+)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, 1000)]
    private static partial Regex WrittenTable();

    [GeneratedRegex(@"\bUPDATE\s+""LibraryFiles""\s+SET\s+""LastSeenScanId""\s*=\s*@\w+\s+WHERE\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, 1000)]
    private static partial Regex SeenMarker();
}

internal sealed class CatalogueCommandInterceptor(CatalogueVersion version) : DbCommandInterceptor
{
    public override int NonQueryExecuted(DbCommand command, CommandExecutedEventData eventData, int result)
    {
        version.Executed(command);
        return result;
    }

    public override ValueTask<int> NonQueryExecutedAsync(DbCommand command, CommandExecutedEventData eventData, int result, CancellationToken cancellationToken = default)
    {
        version.Executed(command);
        return ValueTask.FromResult(result);
    }

    public override DbDataReader ReaderExecuted(DbCommand command, CommandExecutedEventData eventData, DbDataReader result)
    {
        version.Executed(command);
        return result;
    }

    public override ValueTask<DbDataReader> ReaderExecutedAsync(DbCommand command, CommandExecutedEventData eventData, DbDataReader result, CancellationToken cancellationToken = default)
    {
        version.Executed(command);
        return ValueTask.FromResult(result);
    }

    public override object? ScalarExecuted(DbCommand command, CommandExecutedEventData eventData, object? result)
    {
        version.Executed(command);
        return result;
    }

    public override ValueTask<object?> ScalarExecutedAsync(DbCommand command, CommandExecutedEventData eventData, object? result, CancellationToken cancellationToken = default)
    {
        version.Executed(command);
        return ValueTask.FromResult(result);
    }
}

internal sealed class CatalogueTransactionInterceptor(CatalogueVersion version) : DbTransactionInterceptor
{
    public override void TransactionCommitted(DbTransaction transaction, TransactionEndEventData eventData) => version.Committed(transaction);

    public override Task TransactionCommittedAsync(DbTransaction transaction, TransactionEndEventData eventData, CancellationToken cancellationToken = default)
    {
        version.Committed(transaction);
        return Task.CompletedTask;
    }

    public override void TransactionRolledBack(DbTransaction transaction, TransactionEndEventData eventData) => version.Ended(transaction);

    public override Task TransactionRolledBackAsync(DbTransaction transaction, TransactionEndEventData eventData, CancellationToken cancellationToken = default)
    {
        version.Ended(transaction);
        return Task.CompletedTask;
    }
}
