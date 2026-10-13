namespace Opdsy.Server.Metadata;

public sealed class NaturalSortComparer : IComparer<string?>
{
    public static NaturalSortComparer Instance { get; } = new();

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
                : CompareChars(x[i++], y[j++]);
            if (result != 0)
            {
                return result;
            }
        }

        var remaining = (x.Length - i).CompareTo(y.Length - j);
        return remaining != 0 ? remaining : string.CompareOrdinal(x, y);
    }

    private static int CompareChars(char a, char b) => char.ToUpperInvariant(a).CompareTo(char.ToUpperInvariant(b));

    private static int CompareNumbers(string x, ref int i, string y, ref int j)
    {
        var a = ReadNumber(x, ref i);
        var b = ReadNumber(y, ref j);
        var trimmedA = a.TrimStart('0');
        var trimmedB = b.TrimStart('0');
        var length = trimmedA.Length.CompareTo(trimmedB.Length);
        if (length != 0)
        {
            return length;
        }

        var digits = trimmedA.CompareTo(trimmedB, StringComparison.Ordinal);
        return digits != 0 ? digits : a.Length.CompareTo(b.Length);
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
