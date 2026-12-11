namespace Opdsy.Server.Metadata.Online;

public static class Isbn
{
    private static readonly string[] Prefixes = ["urn:isbn:", "isbn:", "isbn-13:", "isbn-10:", "isbn13:", "isbn10:", "isbn "];

    public static string? Normalise(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var text = StripPrefix(value.Trim());
        Span<char> buffer = stackalloc char[13];
        var length = 0;
        foreach (var c in text)
        {
            if (c is '-' or ' ' or '\u2010' or '\u2011')
            {
                continue;
            }

            var isCheckX = c is 'X' or 'x' && length == 9;
            if ((!char.IsAsciiDigit(c) && !isCheckX) || length == 13)
            {
                return null;
            }

            buffer[length++] = char.ToUpperInvariant(c);
        }

        var candidate = new string(buffer[..length]);
        return length switch
        {
            10 when IsValid10(candidate) => ToIsbn13(candidate),
            13 when IsValid13(candidate) => candidate,
            _ => null,
        };
    }

    public static bool IsValid10(string? value)
    {
        if (value is null || value.Length != 10)
        {
            return false;
        }

        var sum = 0;
        for (var i = 0; i < 10; i++)
        {
            var c = value[i];
            int digit;
            if (char.IsAsciiDigit(c))
            {
                digit = c - '0';
            }
            else if (i == 9 && c is 'X' or 'x')
            {
                digit = 10;
            }
            else
            {
                return false;
            }

            sum += digit * (10 - i);
        }

        return sum % 11 == 0;
    }

    public static bool IsValid13(string? value)
    {
        if (value is null || value.Length != 13 || !value.All(char.IsAsciiDigit) || !(value.StartsWith("978", StringComparison.Ordinal) || value.StartsWith("979", StringComparison.Ordinal)))
        {
            return false;
        }

        return CheckDigit13(value) == value[12] - '0';
    }

    public static string? ToIsbn13(string? isbn10)
    {
        if (!IsValid10(isbn10))
        {
            return null;
        }

        var stem = "978" + isbn10![..9];
        return stem + CheckDigit13(stem).ToString(System.Globalization.CultureInfo.InvariantCulture);
    }

    public static string? ToIsbn10(string? isbn13)
    {
        if (isbn13 is null || !IsValid13(isbn13) || !isbn13.StartsWith("978", StringComparison.Ordinal))
        {
            return null;
        }

        var stem = isbn13[3..12];
        var sum = 0;
        for (var i = 0; i < 9; i++)
        {
            sum += (stem[i] - '0') * (10 - i);
        }

        var check = (11 - (sum % 11)) % 11;
        return stem + (check == 10 ? "X" : check.ToString(System.Globalization.CultureInfo.InvariantCulture));
    }

    public static string? FromIdentifiers(IEnumerable<BookIdentifier> identifiers)
    {
        ArgumentNullException.ThrowIfNull(identifiers);
        return identifiers
            .Where(i => i.Scheme is null || i.Scheme.Contains("isbn", StringComparison.OrdinalIgnoreCase) || i.Value.Contains("isbn", StringComparison.OrdinalIgnoreCase))
            .Select(i => Normalise(i.Value))
            .FirstOrDefault(i => i is not null);
    }

    private static int CheckDigit13(string digits)
    {
        var sum = 0;
        for (var i = 0; i < 12; i++)
        {
            sum += (digits[i] - '0') * (i % 2 == 0 ? 1 : 3);
        }

        return (10 - (sum % 10)) % 10;
    }

    private static string StripPrefix(string value)
    {
        foreach (var prefix in Prefixes)
        {
            if (value.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                return value[prefix.Length..].Trim();
            }
        }

        return value;
    }
}

public static class Asin
{
    private static readonly string[] Prefixes = ["urn:asin:", "asin:", "amazon:", "urn:amazon:"];

    public static string? Normalise(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var text = value.Trim();
        foreach (var prefix in Prefixes)
        {
            if (text.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                text = text[prefix.Length..].Trim();
            }
        }

        text = text.ToUpperInvariant();
        return text.Length == 10 && text.All(char.IsAsciiLetterOrDigit) && (text.StartsWith("B0", StringComparison.Ordinal) || Isbn.IsValid10(text)) ? text : null;
    }

    public static string? FromIdentifiers(IEnumerable<BookIdentifier> identifiers)
    {
        ArgumentNullException.ThrowIfNull(identifiers);
        return identifiers
            .Where(i => (i.Scheme?.Contains("asin", StringComparison.OrdinalIgnoreCase) ?? false)
                || (i.Scheme?.Contains("amazon", StringComparison.OrdinalIgnoreCase) ?? false)
                || i.Value.StartsWith("B0", StringComparison.OrdinalIgnoreCase)
                || i.Value.Contains("asin", StringComparison.OrdinalIgnoreCase))
            .Select(i => Normalise(i.Value))
            .FirstOrDefault(i => i is not null);
    }
}
