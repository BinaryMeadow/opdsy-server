using Opdsy.Server.Metadata.Epub;
using Opdsy.Server.Testing;

namespace Opdsy.Server.Metadata.Tests;

public sealed class EpubMetadataWriterTests : IDisposable
{
    private static readonly string[] NewAuthors = ["Mary Shelley", "Percy Shelley"];
    private static readonly string[] NewTags = ["Gothic", "Horror"];

    private readonly TestDirectory directory = new("opdsy-epub-write-");
    private readonly EpubBookReader reader = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    public async Task Written_metadata_is_read_back_and_other_contributors_are_kept(int version)
    {
        var builder = new EpubBuilder { Version = version, Title = "Frankenstien", Publisher = "Old Press" };
        builder.Contributors.Add(new EpubAuthor("Ivy Illustrator", null, "ill"));
        builder.Collection = ("Old Saga", "1");
        builder.Subjects.Add("Old tag");
        var path = builder.WriteTo(directory.Combine("book.epub"));

        var written = await EpubMetadataWriter.WriteAsync(path, new BookMetadataUpdate
        {
            Title = "Frankenstein",
            Subtitle = "The Modern Prometheus",
            Authors = NewAuthors,
            Description = "A scientist creates life.",
            Publisher = "Lackington",
            Published = new DateOnly(1818, 1, 1),
            Language = "en-GB",
            Series = "Classics",
            SeriesPosition = 3,
            Tags = NewTags,
        }, Ct);

        var metadata = (await reader.ReadAsync(path, Ct)).Metadata;
        Assert.Equal("Frankenstein", metadata.Title);
        Assert.Equal(NewAuthors, metadata.GetAuthors().Select(a => a.Name));
        Assert.Contains(metadata.Contributors, c => c.Name == "Ivy Illustrator");
        Assert.Equal("A scientist creates life.", metadata.Description);
        Assert.Equal("Lackington", metadata.Publisher);
        Assert.Equal(new DateOnly(1818, 1, 1), metadata.Published);
        Assert.Equal("en-GB", metadata.Language);
        Assert.Equal("Classics", metadata.Series?.Name);
        Assert.Equal(3m, metadata.Series?.Position);
        Assert.Equal(NewTags, metadata.Subjects.Select(s => s.Name));
        Assert.Equal(version == 3, written.Contains("subtitle"));
        Assert.Equal(version == 3 ? "The Modern Prometheus" : null, metadata.Subtitle);
        Assert.Empty(Directory.GetFiles(directory.Path, "*.tmp", SearchOption.AllDirectories));
    }

    [Fact]
    public async Task Fields_that_are_not_given_are_left_alone()
    {
        var builder = new EpubBuilder { Title = "Emma", Publisher = "John Murray", Description = "Matchmaking." };
        var path = builder.WriteTo(directory.Combine("emma.epub"));

        var written = await EpubMetadataWriter.WriteAsync(path, new BookMetadataUpdate { Publisher = "Penguin" }, Ct);

        var metadata = (await reader.ReadAsync(path, Ct)).Metadata;
        Assert.Equal(["publisher"], written);
        Assert.Equal("Emma", metadata.Title);
        Assert.Equal("Jane Writer", Assert.Single(metadata.GetAuthors()).Name);
        Assert.Equal("Matchmaking.", metadata.Description);
        Assert.Equal("Penguin", metadata.Publisher);
    }

    [Fact]
    public async Task An_author_with_several_roles_is_replaced()
    {
        var builder = new EpubBuilder();
        builder.Authors[0] = new EpubAuthor("H. G. Wells", null, "ann");
        builder.ExtraMetadata.Add("""<meta refines="#creator0" property="role" scheme="marc:relators">aut</meta>""");
        var path = builder.WriteTo(directory.Combine("wells.epub"));

        Assert.Equal("H. G. Wells", Assert.Single((await reader.ReadAsync(path, Ct)).Metadata.GetAuthors()).Name);

        await EpubMetadataWriter.WriteAsync(path, new BookMetadataUpdate { Authors = ["H.G. Wells"] }, Ct);

        var metadata = (await reader.ReadAsync(path, Ct)).Metadata;
        Assert.Equal("H.G. Wells", Assert.Single(metadata.GetAuthors()).Name);
        Assert.DoesNotContain(metadata.Contributors, c => c.Name == "H. G. Wells");
    }

    [Fact]
    public async Task A_broken_epub_is_rejected_and_left_untouched()
    {
        var path = directory.Combine("broken.epub");
        await File.WriteAllBytesAsync(path, [1, 2, 3, 4], Ct);

        await Assert.ThrowsAsync<InvalidBookException>(() => EpubMetadataWriter.WriteAsync(path, new BookMetadataUpdate { Title = "X" }, Ct));

        Assert.Equal([1, 2, 3, 4], await File.ReadAllBytesAsync(path, Ct));
        Assert.Single(Directory.GetFiles(directory.Path));
    }

    public void Dispose() => directory.Dispose();
}
