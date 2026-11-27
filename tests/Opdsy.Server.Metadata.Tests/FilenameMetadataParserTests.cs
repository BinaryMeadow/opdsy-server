namespace Opdsy.Server.Metadata.Tests;

public sealed class FilenameMetadataParserTests
{
    [Theory]
    [InlineData("Fiction/Ursula K. Le Guin - A Wizard of Earthsea.epub", "A Wizard of Earthsea", "Ursula K. Le Guin")]
    [InlineData("Terry Pratchett/Mort.epub", "Mort", "")]
    [InlineData("Kids Comics/Amulet/02.pdf", "02", "")]
    [InlineData("Neil_Gaiman & Terry_Pratchett - Good_Omens.epub", "Good Omens", "Neil Gaiman|Terry Pratchett")]
    [InlineData("Loose.epub", "Loose", "")]
    [InlineData("01 - Dog Man.cbz", "Dog Man", "")]
    [InlineData("Dog Man/#3 - A Tale of Two Kitties.cbz", "A Tale of Two Kitties", "")]
    [InlineData("Vol 2 - Unleashed.cbz", "Unleashed", "")]
    [InlineData("Book 4.5 - Extra.epub", "Extra", "")]
    [InlineData("50 Cent - From Pieces to Weight.epub", "From Pieces to Weight", "50 Cent")]
    [InlineData("Christopher Hinz/Paratwa 2 - Ash Ock.epub", "Ash Ock", "")]
    [InlineData("Retrieval Artist 15.1 - Sole Survivor.epub", "Sole Survivor", "")]
    [InlineData("Cornwell, Bernard - Warlord 01 - The Winter King.mobi", "Warlord 01 - The Winter King", "Bernard Cornwell")]
    public void Filename_fills_missing_metadata_but_folders_are_not_authors(string path, string title, string authors)
    {
        var metadata = FilenameMetadataParser.Parse(path);

        Assert.Equal(title, metadata.Title);
        Assert.Equal(authors, string.Join('|', metadata.GetAuthors().Select(a => a.Name)));
    }

    [Fact]
    public void Fallback_only_fills_gaps()
    {
        var extracted = new BookMetadata { Title = "Real Title", Contributors = [new BookContributor("Ed", ContributorRoles.Editor)] };
        var fallback = FilenameMetadataParser.Parse("Someone - Other.epub");

        var merged = extracted.WithFallback(fallback);

        Assert.Equal("Real Title", merged.Title);
        Assert.Equal(["Someone"], merged.GetAuthors().Select(a => a.Name));
        Assert.Contains(merged.Contributors, c => c.Role == ContributorRoles.Editor);
    }

    [Theory]
    [InlineData("Untitled")]
    [InlineData("untitled-1")]
    [InlineData("Untitled document")]
    [InlineData("Unknown")]
    public void Placeholder_titles_give_way_to_the_filename(string placeholder)
    {
        var merged = new BookMetadata { Title = placeholder }.WithFallback(FilenameMetadataParser.Parse("DK Publishing/A-Z Family Medical Encyclopedia.pdf"));

        Assert.Equal("A-Z Family Medical Encyclopedia", merged.Title);
    }

    [Fact]
    public void Titles_that_only_start_with_a_placeholder_word_are_kept()
    {
        var merged = new BookMetadata { Title = "Unknown Pleasures" }.WithFallback(FilenameMetadataParser.Parse("Other.pdf"));

        Assert.Equal("Unknown Pleasures", merged.Title);
    }
}
