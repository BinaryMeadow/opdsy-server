using Opdsy.Server.Metadata.Online;
using Opdsy.Server.Metadata.Online.Providers;

namespace Opdsy.Server.Metadata.Tests;

public sealed class OnlineMatchingTests
{
    [Theory]
    [InlineData("978-0-261-10334-4", "9780261103344")]
    [InlineData("ISBN 978 0261103344", "9780261103344")]
    [InlineData("urn:isbn:9780261103344", "9780261103344")]
    [InlineData("0-261-10334-2", "9780261103344")]
    [InlineData("014143951X", null)]
    [InlineData("0141439513", "9780141439518")]
    [InlineData("9780261103345", null)]
    [InlineData("0261103343", null)]
    [InlineData("97802611033", null)]
    [InlineData("97802611033441", null)]
    [InlineData("abc", null)]
    [InlineData(null, null)]
    public void Isbns_are_normalised_and_checked(string? input, string? expected) => Assert.Equal(expected, Isbn.Normalise(input));

    [Fact]
    public void Isbn_10_with_x_check_digit_is_accepted()
    {
        Assert.True(Isbn.IsValid10("080442957X"));
        Assert.Equal("9780804429573", Isbn.Normalise("0-8044-2957-x"));
        Assert.Equal("080442957X", Isbn.ToIsbn10("9780804429573"));
        Assert.Null(Isbn.ToIsbn10("9791000000008"));
    }

    [Theory]
    [InlineData("B0099SNOW8", "B0099SNOW8")]
    [InlineData(" b0099snow8 ", "B0099SNOW8")]
    [InlineData("B00", null)]
    [InlineData("B0099SNOW8!", null)]
    [InlineData(null, null)]
    public void Asins_are_normalised(string? input, string? expected) => Assert.Equal(expected, Asin.Normalise(input));

    [Theory]
    [InlineData("Dog Man: Lord of the Fleas: A Graphic Novel (Dog Man #5): From the Creator of Captain Underpants", "Dog Man: Lord of the Fleas", "Dog Man", "5")]
    [InlineData("The Hunger Games (Hunger Games, Book One)", "The Hunger Games (Hunger Games, Book One)", null, null)]
    [InlineData("Mort (Discworld, Book 4)", "Mort", "Discworld", "4")]
    [InlineData("Wonder: From the #1 New York Times bestselling author of White Bird", "Wonder", null, null)]
    [InlineData("Persepolis: A Graphic Novel", "Persepolis: A Graphic Novel", null, null)]
    [InlineData("Dog Man: A Graphic Novel (Dog Man #1)", "Dog Man", "Dog Man", "1")]
    [InlineData("Catch-22", "Catch-22", null, null)]
    [InlineData("A Novel", "A Novel", null, null)]
    [InlineData("The Hobbit (Unabridged)", "The Hobbit", null, null)]
    [InlineData("Mort [Abridged Edition] (Discworld, Book 4)", "Mort", "Discworld", "4")]
    [InlineData("Unabridged Lives", "Unabridged Lives", null, null)]
    public void Retail_titles_lose_promotions_and_give_up_their_series(string input, string title, string? series, string? position)
    {
        var parts = RetailTitle.Parse(input);
        Assert.Equal(title, parts.Title);
        Assert.Equal(series, parts.Series);
        Assert.Equal(position is null ? null : decimal.Parse(position, System.Globalization.CultureInfo.InvariantCulture), parts.SeriesPosition);
    }

    [Theory]
    [InlineData("Dog Man", "A Graphic Novel (Dog Man #1): From the Creator of Captain Underpants", null, "Dog Man", "1")]
    [InlineData("Dog Man: Lord of the Fleas", "Lord of the Fleas: from the Creator of Captain Underpants", null, null, null)]
    [InlineData("The Hobbit", "Or There and Back Again", "Or There and Back Again", null, null)]
    [InlineData("The Hobbit", "A Graphic Novel", "A Graphic Novel", null, null)]
    [InlineData("Brawl of the Wild (Dog Man #6)", "Book 2 (Other #2)", "Book 2", "Dog Man", "6")]
    [InlineData("Dog Man: Lord of the Fleas: from the Creator of Captain Underpants (Dog Man #5)", null, null, "Dog Man", "5")]
    public void Retail_subtitles_lose_promotions_and_repeats_of_the_title(string title, string? subtitle, string? kept, string? series, string? position)
    {
        var parts = RetailTitle.Parse(title, subtitle);
        Assert.Equal(kept, parts.Subtitle);
        Assert.Equal(series, parts.Series);
        Assert.Equal(position is null ? null : decimal.Parse(position, System.Globalization.CultureInfo.InvariantCulture), parts.SeriesPosition);
    }

    [Fact]
    public void Similarity_ignores_case_accents_punctuation_and_articles()
    {
        Assert.Equal(1, TextSimilarity.Similarity("The Hobbit!", "the  hobbit"));
        Assert.Equal(1, TextSimilarity.Similarity("Les Misérables", "les miserables"));
        Assert.True(TextSimilarity.Similarity("The Hobbit", "Hobbit") >= 0.9);
        Assert.True(TextSimilarity.Similarity("The Hobbit", "Dune") < 0.3);
        Assert.Equal(0, TextSimilarity.Similarity("", "Dune"));
    }

    [Fact]
    public void Author_overlap_matches_initials_and_name_order()
    {
        Assert.True(TextSimilarity.AuthorOverlap(["J.R.R. Tolkien"], ["J. R. R. Tolkien"]) >= 0.9);
        Assert.True(TextSimilarity.AuthorOverlap(["Tolkien, J. R. R."], ["J.R.R. Tolkien"]) >= 0.8);
        Assert.True(TextSimilarity.AuthorOverlap(["Frank Herbert"], ["J.R.R. Tolkien"]) < 0.5);
    }

    [Fact]
    public void Exact_title_and_author_scores_highly()
    {
        var query = new MetadataQuery { Title = "The Hobbit", Authors = ["J.R.R. Tolkien"], Year = 1937 };

        var good = CandidateScorer.Score(query, Candidate("a", "The Hobbit", ["J. R. R. Tolkien"], 1937));
        var poor = CandidateScorer.Score(query, Candidate("b", "The Hobbit Companion", ["Someone Else"], 2001));

        Assert.True(good.Score >= 0.95, $"score {good.Score}");
        Assert.True(poor.Score < 0.6, $"score {poor.Score}");
        Assert.InRange(good.Score, 0, 1);
        Assert.Equal(1, good.Breakdown.Title);
    }

    [Fact]
    public void Identifier_match_lifts_score()
    {
        var query = new MetadataQuery { Title = "Hobbit", Isbn = "9780261103344" };
        var plain = CandidateScorer.Score(query, Candidate("a", "The Hobbit, or There and Back Again", [], null));
        var matched = CandidateScorer.Score(query, Candidate("a", "The Hobbit, or There and Back Again", [], null) with { Isbn13 = "9780261103344" });

        Assert.True(matched.Breakdown.Identifier);
        Assert.True(matched.Score >= 0.9);
        Assert.True(matched.Score > plain.Score);
    }

    [Fact]
    public void Media_kind_and_series_mismatch_reduce_score()
    {
        var query = new MetadataQuery { Title = "Saga", Series = "Saga", SeriesPosition = 1, MediaKind = MediaKinds.Comic };
        var match = CandidateScorer.Score(query, Candidate("a", "Saga", [], null) with { Series = "Saga", SeriesPosition = 1, MediaKind = MediaKinds.Comic });
        var wrongIssue = CandidateScorer.Score(query, Candidate("a", "Saga", [], null) with { Series = "Saga", SeriesPosition = 2, MediaKind = MediaKinds.Comic });
        var wrongKind = CandidateScorer.Score(query, Candidate("a", "Saga", [], null) with { Series = "Saga", SeriesPosition = 1, MediaKind = MediaKinds.Book });

        Assert.True(match.Score > wrongIssue.Score);
        Assert.True(match.Score > wrongKind.Score);
    }

    [Fact]
    public void Editions_in_another_language_rank_below_the_wanted_language()
    {
        var query = new MetadataQuery { Title = "Jurassic Park", Authors = ["Michael Crichton"], MediaKind = MediaKinds.Audiobook, Language = "en" };
        var english = Candidate("applebooks", "Jurassic Park: A Novel (Unabridged)", ["Michael Crichton"], null) with
        {
            MediaKind = MediaKinds.Audiobook,
            Description = "<b>#1 NEW YORK TIMES BESTSELLER</b> An astonishing technique for recovering and cloning dinosaur DNA has been discovered. Now one of mankind's most thrilling fantasies has come true, and the creatures are on the loose.",
        };
        var french = Candidate("applebooks", "Jurassic Park", ["Michael Crichton"], null) with
        {
            MediaKind = MediaKinds.Audiobook,
            Description = "Le roman qui a inspiré la saga originale du même nom. Sur une île au large du Costa Rica, un parc est construit pour les dinosaures et les visiteurs sont dans le danger.",
        };

        var ranked = CandidateScorer.Rank(query, [french, english]);

        Assert.Same(english, ranked[0].Candidate);
        Assert.Equal(1, ranked[0].Breakdown.Title);
        Assert.False(ranked[1].Breakdown.Language);
    }

    [Theory]
    [InlineData("The creatures are on the loose and they were made in a lab for the park.", "en")]
    [InlineData("Einem Team von Wissenschaftlern ist es gelungen, die Dinosaurier mit der DNA aus dem Bernstein zu klonen, und das ist nicht ungefährlich.", "de")]
    [InlineData("Short", null)]
    public void Language_is_guessed_from_description_text(string text, string? expected) => Assert.Equal(expected, LanguageMatch.Guess(text));

    [Fact]
    public void Preferred_language_is_chosen_from_a_work_with_many()
    {
        Assert.Equal("en", LanguageMatch.Prefer(["fre", "spa", "eng"], "en"));
        Assert.Equal("fr", LanguageMatch.Prefer(["fre", "spa", "eng"], null));
    }

    [Fact]
    public void Agreement_across_providers_boosts_score()
    {
        var query = new MetadataQuery { Title = "The Hobbit", Authors = ["Tolkien"], Year = 1990 };
        var ranked = CandidateScorer.Rank(query,
        [
            Candidate("openlibrary", "The Hobbit", ["J.R.R. Tolkien"], 1995),
            Candidate("googlebooks", "The Hobbit", ["J. R. R. Tolkien"], 2012),
            Candidate("hardcover", "Dune", ["Frank Herbert"], 1965),
        ]);
        var alone = CandidateScorer.Score(query, Candidate("openlibrary", "The Hobbit", ["J.R.R. Tolkien"], 1995));

        var boosted = ranked.Single(r => r.Candidate.Provider == "openlibrary");
        Assert.Equal(1, boosted.Breakdown.Agreement);
        Assert.Equal(Math.Round(alone.Score + CandidateScorer.AgreementStep, 3), boosted.Score);
        Assert.Equal(0, ranked.Single(r => r.Candidate.Provider == "hardcover").Breakdown.Agreement);
        Assert.Equal("hardcover", ranked[^1].Candidate.Provider);
    }

    [Fact]
    public void Equal_scores_are_ordered_by_provider_priority()
    {
        var query = new MetadataQuery { Title = "Dune", Authors = ["Frank Herbert"] };
        var priority = new[] { "openlibrary", "googlebooks" };

        var ranked = CandidateScorer.Rank(query,
        [
            Candidate("googlebooks", "Dune", ["Frank Herbert"], null),
            Candidate("openlibrary", "Dune", ["Frank Herbert"], null),
        ], p => Array.IndexOf(priority, p));

        Assert.Equal("openlibrary", ranked[0].Candidate.Provider);
    }

    [Fact]
    public void Candidates_sharing_an_isbn_agree_even_with_different_titles()
    {
        var left = Candidate("a", "The Hobbit", [], null) with { Isbn13 = "9780261103344" };
        var right = Candidate("b", "Der kleine Hobbit", [], null) with { Isbn13 = "9780261103344" };

        Assert.True(CandidateScorer.Agree(left, right));
        Assert.False(CandidateScorer.Agree(left with { Isbn13 = null }, right));
    }

    [Theory]
    [InlineData("Discworld #3", "Discworld", "3")]
    [InlineData("Discworld, no. 12", "Discworld", "12")]
    [InlineData("Middle-earth (1)", "Middle-earth", "1")]
    [InlineData("Shadows of the Apt book four", "Shadows of the Apt", "4")]
    [InlineData("Shadows of the Apt - Book Two", "Shadows of the Apt", "2")]
    [InlineData("The Book Thief", "The Book Thief", null)]
    [InlineData("Standalone", "Standalone", null)]
    public void Series_text_is_split(string input, string name, string? position)
    {
        var (series, number) = OpenLibraryProvider.SplitSeries(input);

        Assert.Equal(name, series);
        Assert.Equal(position is null ? null : decimal.Parse(position, System.Globalization.CultureInfo.InvariantCulture), number);
    }

    private static MetadataCandidate Candidate(string provider, string title, IReadOnlyList<string> authors, int? year) => new()
    {
        Provider = provider,
        CandidateId = provider + title,
        Title = title,
        Authors = authors,
        Published = year is { } y ? new DateOnly(y, 1, 1) : null,
    };
}
