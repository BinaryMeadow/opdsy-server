namespace Opdsy.Server.Metadata.Tests;

public sealed class ContributorNamesTests
{
    [Theory]
    [InlineData("J.K. Rowling, Mary GrandPré", "J.K. Rowling|Mary GrandPré")]
    [InlineData("Mary Pope Osborne & Sal Murdocca", "Mary Pope Osborne|Sal Murdocca")]
    [InlineData("Neil Gaiman and Terry Pratchett", "Neil Gaiman|Terry Pratchett")]
    [InlineData("Rowling; GrandPré", "Rowling|GrandPré")]
    [InlineData("Rowling, J. K.", "Rowling, J. K.")]
    [InlineData("Martin Luther King, Jr.", "Martin Luther King, Jr.")]
    [InlineData("Simon and Garfunkel", "Simon and Garfunkel")]
    public void Split_separates_only_full_names(string value, string expected)
    {
        ArgumentNullException.ThrowIfNull(expected);
        Assert.Equal(expected.Split('|'), ContributorNames.Split(value));
    }

    [Fact]
    public void Key_ignores_spacing_punctuation_case_and_accents()
    {
        Assert.Equal(ContributorNames.Key("J.K. Rowling"), ContributorNames.Key("j. k. rowling"));
        Assert.Equal(ContributorNames.Key("Mary GrandPré"), ContributorNames.Key("Mary Grandpre"));
        Assert.NotEqual(ContributorNames.Key("J.K. Rowling"), ContributorNames.Key("Rowling, J.K."));
    }

    [Theory]
    [InlineData("Lackey, Mercedes", "Mercedes Lackey")]
    [InlineData("Rowling, J. K.", "J. K. Rowling")]
    [InlineData("Le Guin, Ursula K.", "Ursula K. Le Guin")]
    [InlineData("King, Martin Luther, Jr.", "King, Martin Luther, Jr.")]
    [InlineData("Martin Luther King, Jr.", "Martin Luther King, Jr.")]
    [InlineData("J.K. Rowling, Mary GrandPré", "J.K. Rowling, Mary GrandPré")]
    [InlineData("Seven Kennings, 3", "Seven Kennings, 3")]
    [InlineData("Acme Media, Inc.", "Acme Media, Inc.")]
    [InlineData("Pueblo, Colorado Has the Answers", "Pueblo, Colorado Has the Answers")]
    [InlineData("de la Cruz, Melissa", "Melissa de la Cruz")]
    public void Clean_puts_inverted_names_in_reading_order(string value, string expected)
    {
        var cleaned = ContributorNames.Clean([new BookContributor(value, ContributorRoles.Author)]).Single();

        Assert.Equal(expected, cleaned.Name);
        Assert.Equal(expected == value ? null : value, cleaned.SortAs);
    }

    [Fact]
    public void Clean_drops_software_credits_and_placeholder_names()
    {
        var cleaned = ContributorNames.Clean([
            new BookContributor("calibre (7.4.0) [http://calibre-ebook.com]", ContributorRoles.Contributor),
            new BookContributor("https://example.com/converter", ContributorRoles.Contributor),
            new BookContributor("epubmerge", ContributorRoles.Contributor),
            new BookContributor("ScribdMpubToEpubConverter", ContributorRoles.Contributor),
            new BookContributor("Smashwords, Inc.", ContributorRoles.Contributor),
            new BookContributor("eBook Architects, LLC", ContributorRoles.Contributor),
            new BookContributor("toepub.com", ContributorRoles.Contributor),
            new BookContributor("Library - zens/shutterstock.com", ContributorRoles.Contributor),
            new BookContributor("kindle@abovethetreeline.com", ContributorRoles.Author),
            new BookContributor("HASH(0x291da48);", ContributorRoles.Author),
            new BookContributor("UNKNOWN", ContributorRoles.Author),
            new BookContributor("Unknown author", ContributorRoles.Author),
            new BookContributor("epubsplit", ContributorRoles.Contributor),
            new BookContributor("Pages v4.3", ContributorRoles.Contributor),
            new BookContributor("producer", ContributorRoles.Contributor),
            new BookContributor("authors_sort", ContributorRoles.Author),
            new BookContributor("[UL]", ContributorRoles.Author),
            new BookContributor("Ivy Illustrator", "illustrator"),
            new BookContributor("Calibri Jones", ContributorRoles.Author),
        ]);

        Assert.Equal(["Ivy Illustrator", "Calibri Jones"], cleaned.Select(c => c.Name));
    }

    [Fact]
    public void Clean_separates_semicolon_lists_before_reordering()
    {
        var cleaned = ContributorNames.Clean([new BookContributor("Rusch, Kristine Kathryn; Smith, Dean Wesley", ContributorRoles.Author)]);

        Assert.Equal(["Kristine Kathryn Rusch", "Dean Wesley Smith"], cleaned.Select(c => c.Name));
    }

    [Fact]
    public void Clean_keeps_an_existing_sort_name()
    {
        var cleaned = ContributorNames.Clean([new BookContributor("Lackey, Mercedes", ContributorRoles.Author, "LACKEY, M.")]).Single();

        Assert.Equal("LACKEY, M.", cleaned.SortAs);
    }

    [Fact]
    public void Clean_takes_roles_from_calibre_style_suffixes()
    {
        var cleaned = ContributorNames.Clean([
            new BookContributor("Charles C. Mann", ContributorRoles.Author),
            new BookContributor("Johnson, Peter (nrt)", ContributorRoles.Author),
            new BookContributor("Olexa, Keith J. (ed)", ContributorRoles.Author),
            new BookContributor("Weber (David)", ContributorRoles.Author),
        ]);

        Assert.Equal(
            [("Charles C. Mann", ContributorRoles.Author), ("Peter Johnson", ContributorRoles.Narrator), ("Keith J. Olexa", ContributorRoles.Editor), ("Weber (David)", ContributorRoles.Author)],
            cleaned.Select(c => (c.Name, c.Role)));
    }

    [Fact]
    public void Clean_removes_the_book_title_from_contributor_names()
    {
        var cleaned = ContributorNames.Clean([
            new BookContributor("Robert Adams", ContributorRoles.Author),
            new BookContributor("Adams, Robert - Horseclans 04 - A Cat of Silvery Hue", ContributorRoles.Contributor),
            new BookContributor("Adams, Robert - Horseclans 04 - A Cat of Silvery Hue", ContributorRoles.Author),
        ], "Adams, Robert - Horseclans 04 - A Cat of Silvery Hue");
        var edghill = ContributorNames.Clean([new BookContributor("Edghill, Rosemary - Carolus Rex 1 - The Shadow of Albion", ContributorRoles.Author)], "The Shadow of Albion").Single();
        var titled = ContributorNames.Clean([new BookContributor("Kerry Wilkinson - DS Jessica Daniel 06 - Thicker Than Water", ContributorRoles.Author, "Wilkinson, Kerry")], "Thicker Than Water").Single();
        var same = ContributorNames.Clean([new BookContributor("Kurt Vonnegut", ContributorRoles.Author)], "Kurt Vonnegut").Single();

        Assert.Equal(["Robert Adams"], cleaned.Select(c => c.Name));
        Assert.Equal("Rosemary Edghill", edghill.Name);
        Assert.Equal(("Kerry Wilkinson", "Wilkinson, Kerry"), (titled.Name, titled.SortAs));
        Assert.Equal("Kurt Vonnegut", same.Name);
    }
}
