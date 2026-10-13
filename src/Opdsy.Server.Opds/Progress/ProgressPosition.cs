using System.Globalization;
using System.Text.RegularExpressions;

namespace Opdsy.Server.Opds.Progress;

internal static partial class ProgressPosition
{
    public static int? Page(int publicationId, double progression, int? pageCount, IReadOnlyList<string> references)
    {
        ArgumentNullException.ThrowIfNull(references);
        var referenced = references.Select(r => ReferencedPage(publicationId, r)).FirstOrDefault(p => p is not null);
        if (pageCount is not > 0)
        {
            return referenced;
        }

        return referenced is { } page ? Math.Min(page, pageCount.Value) : FromProgression(progression, pageCount.Value);
    }

    public static int FromProgression(double progression, int pageCount)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(pageCount, 1);
        if (!double.IsFinite(progression) || progression <= 0)
        {
            return 1;
        }

        return progression >= 1 ? pageCount : Math.Clamp((int)Math.Floor(progression * pageCount) + 1, 1, pageCount);
    }

    public static bool IsFinished(double progression) => progression >= 1;

    internal static int? ReferencedPage(int publicationId, string reference)
    {
        if (string.IsNullOrEmpty(reference))
        {
            return null;
        }

        var hash = reference.IndexOf('#', StringComparison.Ordinal);
        if (hash >= 0 && FragmentPage(reference[(hash + 1)..]) is { } fragment)
        {
            return fragment;
        }

        var path = PathOf(hash >= 0 ? reference[..hash] : reference);
        var match = PagePath().Match(path);
        if (!match.Success
            || !int.TryParse(match.Groups["publication"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var id) || id != publicationId
            || !int.TryParse(match.Groups["index"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var index) || index == int.MaxValue)
        {
            return null;
        }

        return index + 1;
    }

    private static int? FragmentPage(string fragment)
    {
        foreach (var part in fragment.Split('&'))
        {
            if (part.StartsWith("page=", StringComparison.OrdinalIgnoreCase)
                && int.TryParse(part.AsSpan(5), NumberStyles.None, CultureInfo.InvariantCulture, out var page) && page > 0)
            {
                return page;
            }
        }

        return null;
    }

    private static string PathOf(string reference)
    {
        if (Uri.TryCreate(reference, UriKind.Absolute, out var absolute) && absolute.Scheme is "http" or "https")
        {
            return absolute.AbsolutePath;
        }

        var query = reference.IndexOf('?', StringComparison.Ordinal);
        return query >= 0 ? reference[..query] : reference;
    }

    [GeneratedRegex("/publications/(?<publication>[0-9]{1,9})/pages/(?<index>[0-9]{1,9})/?$", RegexOptions.CultureInvariant, 1000)]
    private static partial Regex PagePath();
}
