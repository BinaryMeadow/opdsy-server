using System.Data.Common;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Opdsy.Server.Data;

public sealed class NaturalCollation : IComparer<string?>
{
    public const string Name = "NATURALSORT";

    public static NaturalCollation Comparer { get; } = new();

    public int Compare(string? x, string? y)
    {
        if (ReferenceEquals(x, y))
        {
            return 0;
        }

        if (x is null || y is null)
        {
            return x is null ? -1 : 1;
        }

        var i = 0;
        var j = 0;
        while (i < x.Length && j < y.Length)
        {
            var result = char.IsAsciiDigit(x[i]) && char.IsAsciiDigit(y[j])
                ? CompareNumbers(x, ref i, y, ref j)
                : char.ToUpperInvariant(x[i++]).CompareTo(char.ToUpperInvariant(y[j++]));
            if (result != 0)
            {
                return result;
            }
        }

        var remaining = (x.Length - i).CompareTo(y.Length - j);
        return remaining != 0 ? remaining : string.CompareOrdinal(x, y);
    }

    internal static void Register(DbConnection connection)
    {
        if (connection is SqliteConnection sqlite)
        {
            sqlite.CreateCollation(Name, (x, y) => Comparer.Compare(x, y));
        }
    }

    private static int CompareNumbers(string x, ref int i, string y, ref int j)
    {
        var a = ReadNumber(x, ref i).TrimStart('0');
        var b = ReadNumber(y, ref j).TrimStart('0');
        var length = a.Length.CompareTo(b.Length);
        return length != 0 ? length : a.CompareTo(b, StringComparison.Ordinal);
    }

    private static ReadOnlySpan<char> ReadNumber(string value, ref int index)
    {
        var start = index;
        while (index < value.Length && char.IsAsciiDigit(value[index]))
        {
            index++;
        }

        return value.AsSpan(start, index - start);
    }
}

public sealed class NaturalCollationInterceptor : DbConnectionInterceptor
{
    public override void ConnectionOpened(DbConnection connection, ConnectionEndEventData eventData) =>
        NaturalCollation.Register(connection);

    public override Task ConnectionOpenedAsync(DbConnection connection, ConnectionEndEventData eventData, CancellationToken cancellationToken = default)
    {
        NaturalCollation.Register(connection);
        return Task.CompletedTask;
    }
}
