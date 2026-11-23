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
}
