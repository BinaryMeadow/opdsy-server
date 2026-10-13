using System.Globalization;
using System.Text;
using Opdsy.Server.Data.Search;

namespace Opdsy.Server.Opds.Feeds;

internal sealed record SearchCriteria(string? Query, string? Title, string? Author)
{
    public bool HasText => !string.IsNullOrWhiteSpace(Query) || !string.IsNullOrWhiteSpace(Title) || !string.IsNullOrWhiteSpace(Author);
}

internal sealed record SearchPlan(string? Match, bool MatchesNothing)
{
    public static readonly SearchPlan Everything = new(null, false);
}

internal static class SearchExpression
{
    public const int MaximumLength = 256;
    public const int MaximumTerms = 32;

    public static string? TryBuild(SearchCriteria criteria, out SearchPlan plan)
    {
        plan = SearchPlan.Everything;
        if (!criteria.HasText)
        {
            return null;
        }

        var query = Terms(criteria.Query);
        var title = Terms(criteria.Title);
        var author = Terms(criteria.Author);
        if (query.Count + title.Count + author.Count > MaximumTerms)
        {
            return $"A search can contain at most {MaximumTerms.ToString(CultureInfo.InvariantCulture)} terms.";
        }

        var clauses = new List<string>(3);
        AddClause(clauses, null, query);
        AddClause(clauses, "{title subtitle}", title);
        AddClause(clauses, "{contributors}", author);
        plan = clauses.Count == 0 ? new SearchPlan(null, true) : new SearchPlan(string.Join(" AND ", clauses), false);
        return null;
    }

    public static IReadOnlyList<string> Terms(string? input)
    {
        var terms = new List<string>();
        if (string.IsNullOrWhiteSpace(input))
        {
            return terms;
        }

        var word = new StringBuilder();
        var ideographs = new StringBuilder();
        foreach (var rune in SearchText.Normalise(input).EnumerateRunes())
        {
            if (SearchText.IsUnsegmented(rune))
            {
                Flush(word, terms);
                ideographs.Append(ideographs.Length > 0 ? " " : string.Empty).Append(rune.ToString());
            }
            else if (IsTokenRune(rune))
            {
                Flush(ideographs, terms);
                word.Append(rune.ToString());
            }
            else
            {
                Flush(word, terms);
                Flush(ideographs, terms);
            }
        }

        Flush(word, terms);
        Flush(ideographs, terms);
        return terms;
    }

    public static string Phrase(string term) => "\"" + term.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"*";

    private static void AddClause(List<string> clauses, string? columns, IReadOnlyList<string> terms)
    {
        if (terms.Count == 0)
        {
            return;
        }

        var body = "(" + string.Join(" AND ", terms.Select(Phrase)) + ")";
        clauses.Add(columns is null ? body : columns + " : " + body);
    }

    private static void Flush(StringBuilder builder, List<string> terms)
    {
        if (builder.Length > 0)
        {
            terms.Add(builder.ToString());
            builder.Clear();
        }
    }

    private static bool IsTokenRune(Rune rune) => Rune.GetUnicodeCategory(rune) switch
    {
        UnicodeCategory.UppercaseLetter or UnicodeCategory.LowercaseLetter or UnicodeCategory.TitlecaseLetter
            or UnicodeCategory.ModifierLetter or UnicodeCategory.OtherLetter
            or UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark or UnicodeCategory.EnclosingMark
            or UnicodeCategory.DecimalDigitNumber or UnicodeCategory.LetterNumber or UnicodeCategory.OtherNumber => true,
        _ => false,
    };
}
