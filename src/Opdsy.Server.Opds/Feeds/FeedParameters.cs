using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Http;

namespace Opdsy.Server.Opds.Feeds;

internal enum ReadStatus
{
    Unread,
    Reading,
    Read,
}

internal enum FeedSort
{
    Title,
    Added,
    Position,
    Relevance,
    LastRead,
    Collection,
}

internal enum FacetKind
{
    Format,
    Language,
    Series,
    Status,
}

internal sealed record FeedFilters(string? Format, string? Language, int? Series, ReadStatus? Status)
{
    public static readonly FeedFilters None = new(null, null, null, null);

    public FeedFilters Without(FacetKind kind) => kind switch
    {
        FacetKind.Format => this with { Format = null },
        FacetKind.Language => this with { Language = null },
        FacetKind.Series => this with { Series = null },
        _ => this with { Status = null },
    };
}

internal sealed partial record FeedParameters(SearchCriteria? Search, FeedFilters Filters, FeedSort? Sort)
{
    private const int MaximumParameterLength = 256;

    public static string? TryParse(IQueryCollection query, bool search, out FeedParameters parameters)
    {
        parameters = new FeedParameters(null, FeedFilters.None, null);
        var reader = new QueryReader(query);
        var criteria = search ? new SearchCriteria(reader.Text("query"), reader.Text("title"), reader.Text("author")) : null;
        var filters = new FeedFilters(
            reader.Matching("format", MediaTypePattern()),
            reader.Matching("language", LanguagePattern()),
            reader.Positive("series"),
            reader.Choice<ReadStatus>("status"));
        var sort = reader.Choice<FeedSort>("sort");
        if (reader.Error is { } error)
        {
            return error;
        }

        parameters = new FeedParameters(criteria, filters, sort);
        return null;
    }

    public string QueryString() => QueryString(Filters, Sort);

    public string QueryString(FeedFilters filters, FeedSort? sort)
    {
        var builder = new StringBuilder();
        Append(builder, "query", Search?.Query);
        Append(builder, "title", Search?.Title);
        Append(builder, "author", Search?.Author);
        Append(builder, "language", filters.Language);
        Append(builder, "format", filters.Format);
        Append(builder, "series", filters.Series?.ToString(CultureInfo.InvariantCulture));
        Append(builder, "status", filters.Status is { } status ? Name(status) : null);
        Append(builder, "sort", sort is { } value ? Name(value) : null);
        return builder.ToString();
    }

    public static string Name<T>(T value)
        where T : struct, Enum => value.ToString().ToLowerInvariant();

    private static void Append(StringBuilder builder, string name, string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return;
        }

        builder.Append(builder.Length == 0 ? string.Empty : "&").Append(name).Append('=').Append(Uri.EscapeDataString(value));
    }

    [GeneratedRegex("^[A-Za-z0-9][A-Za-z0-9!#$&^_.+-]{0,62}/[A-Za-z0-9][A-Za-z0-9!#$&^_.+-]{0,62}$", RegexOptions.CultureInvariant, 1000)]
    private static partial Regex MediaTypePattern();

    [GeneratedRegex(@"^[^\p{C}]{1,64}$", RegexOptions.CultureInvariant, 1000)]
    private static partial Regex LanguagePattern();

    private sealed class QueryReader(IQueryCollection query)
    {
        public string? Error { get; private set; }

        public string? Text(string name)
        {
            var value = Single(name);
            if (value is not null && value.Length > MaximumParameterLength)
            {
                Fail($"The {name} parameter must be at most {MaximumParameterLength.ToString(CultureInfo.InvariantCulture)} characters.");
                return null;
            }

            return string.IsNullOrWhiteSpace(value) ? null : value;
        }

        public string? Matching(string name, Regex pattern)
        {
            var value = Single(name);
            if (value is null || pattern.IsMatch(value))
            {
                return value;
            }

            Fail($"The {name} parameter is not valid.");
            return null;
        }

        public int? Positive(string name)
        {
            var value = Single(name);
            if (value is null)
            {
                return null;
            }

            if (int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var parsed) && parsed > 0)
            {
                return parsed;
            }

            Fail($"The {name} parameter must be a positive integer.");
            return null;
        }

        public T? Choice<T>(string name)
            where T : struct, Enum
        {
            var value = Single(name);
            if (value is null)
            {
                return null;
            }

            foreach (var candidate in Enum.GetValues<T>())
            {
                if (string.Equals(Name(candidate), value, StringComparison.Ordinal))
                {
                    return candidate;
                }
            }

            Fail($"The {name} parameter is not valid.");
            return null;
        }

        private string? Single(string name)
        {
            if (!query.TryGetValue(name, out var raw))
            {
                return null;
            }

            if (raw.Count != 1 || raw[0] is null)
            {
                Fail($"The {name} parameter must be given once.");
                return null;
            }

            return raw[0];
        }

        private void Fail(string message) => Error ??= message;
    }
}
