using Opdsy.Server.Metadata.Comics;
using Opdsy.Server.Testing;

namespace Opdsy.Server.Metadata.Tests;

public sealed class ComicArchiveReaderTests : IDisposable
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly TestDirectory directory = new("opdsy-comic-");
    private readonly ComicArchiveReader reader = new();

    public static TheoryData<ComicFormat, string, string> Formats => new()
    {
        { ComicFormat.Zip, ".cbz", MediaTypes.ComicZip },
        { ComicFormat.Rar, ".cbr", MediaTypes.ComicRar },
        { ComicFormat.SevenZip, ".cb7", MediaTypes.Comic7z },
        { ComicFormat.Tar, ".cbt", MediaTypes.ComicTar },
    };

    [Theory]
    [MemberData(nameof(Formats))]
    public async Task Every_archive_format_yields_metadata_page_count_and_natural_sort_cover(ComicFormat format, string extension, string mediaType)
    {
        var builder = ComicBuilder.WithPages(format, "page10.png", "page2.png", "page1.png", "notes.txt", "__MACOSX/page0.png", ".hidden.png");
        builder.ComicInfo = ComicBuilder.ComicInfoXml("The Heist", "Capers", "4", "Wendy Writer", "Daring &amp; bold.");
        var path = builder.WriteTo(directory.Combine("comic" + extension));

        var result = await reader.ReadAsync(path, Ct);
        var metadata = result.Metadata;

        Assert.Equal(mediaType, reader.GetMediaType(path));
        Assert.Equal("The Heist", metadata.Title);
        Assert.Equal(3, metadata.NumberOfPages);
        Assert.Equal(new BookSeries("Capers", 4m), metadata.Series);
        Assert.Contains(new BookContributor("Wendy Writer", ContributorRoles.Author), metadata.Contributors);
        Assert.Contains(new BookContributor("Penny Pencil", ContributorRoles.Penciler), metadata.Contributors);
        Assert.Contains(new BookContributor("Ivan Ink", ContributorRoles.Inker), metadata.Contributors);
        Assert.Contains(new BookContributor("Cora Colour", ContributorRoles.Colourist), metadata.Contributors);
        Assert.Contains(new BookContributor("Liam Letter", ContributorRoles.Letterer), metadata.Contributors);
        Assert.Contains(new BookContributor("Carl Cover", ContributorRoles.Artist), metadata.Contributors);
        Assert.Equal(new DateOnly(2021, 3, 14), metadata.Published);
        Assert.Equal("<p>Daring &amp; bold.</p>", metadata.Description);
        Assert.Equal("Panel House", metadata.Publisher);
        Assert.Equal("en", metadata.Language);
        Assert.Equal(["Adventure", "Fantasy"], metadata.Subjects.Select(s => s.Name));
        Assert.Contains(new BookGroup("The Long Arc", CollectionKinds.StoryArc, 2m), metadata.Collections);
        Assert.Contains(new BookGroup("Heroes"), metadata.Collections);
        Assert.Equal(ReadingProgressions.RightToLeft, metadata.ReadingProgression);
        Assert.Equal(["visual"], metadata.Accessibility!.AccessModes);
        Assert.Equal((42, 62), TestImages.Measure(result.Cover!));
        Assert.Equal((42, 62), TestImages.Measure((await reader.ReadCoverAsync(path, Ct))!));
    }

    [Theory]
    [InlineData("2.avif", true)]
    [InlineData("2.jxl", true)]
    [InlineData("2.webp", false)]
    [InlineData("2.gif", false)]
    public async Task Pages_that_cannot_be_decoded_are_reported(string name, bool undecodable)
    {
        var path = ComicBuilder.WithPages(ComicFormat.Zip, "1.png", name).WriteTo(directory.Combine("flag.cbz"));

        var result = await reader.ReadAsync(path, Ct);

        Assert.Equal(undecodable, result.Metadata.HasUndecodablePages);
    }

    [Fact]
    public async Task Comic_without_comic_info_still_has_pages_and_visual_access_mode()
    {
        var path = ComicBuilder.WithPages(ComicFormat.Zip, "b/002.jpg", "a/001.png").WriteTo(directory.Combine("plain.cbz"));

        var result = await reader.ReadAsync(path, Ct);

        Assert.Null(result.Metadata.Title);
        Assert.Equal(2, result.Metadata.NumberOfPages);
        Assert.Equal(["visual"], result.Metadata.Accessibility!.AccessModes);
        Assert.Equal((41, 61), TestImages.Measure(result.Cover!));
    }

    [Theory]
    [InlineData("4.25", 4.25)]
    [InlineData("7", null)]
    public async Task Community_rating_is_read_from_comic_info(string content, double? expected)
    {
        var builder = ComicBuilder.WithPages(ComicFormat.Zip, "1.png");
        builder.ComicInfo = $"<ComicInfo><Title>Rated</Title><CommunityRating>{content}</CommunityRating></ComicInfo>";
        var path = builder.WriteTo(directory.Combine("rated.cbz"));

        var result = await reader.ReadAsync(path, Ct);

        Assert.Equal(expected, result.Metadata.Rating?.Value);
    }

    [Fact]
    public async Task Front_cover_page_from_comic_info_is_preferred()
    {
        var builder = ComicBuilder.WithPages(ComicFormat.Zip, "1.png", "2.png", "3.png");
        builder.ComicInfo = """
            <ComicInfo><Series>Only Series</Series><Pages><Page Image="0"/><Page Image="2" Type="FrontCover"/></Pages></ComicInfo>
            """;
        var path = builder.WriteTo(directory.Combine("cover.cbz"));

        var result = await reader.ReadAsync(path, Ct);

        Assert.Equal("Only Series", result.Metadata.Title);
        Assert.Equal((42, 62), TestImages.Measure(result.Cover!));
    }

    [Fact]
    public async Task Zip_bomb_is_rejected_by_the_default_limits()
    {
        var path = HostileFormats.WriteTo(directory.Combine("bomb.cbz"), HostileFormats.ZipBomb());

        var ex = await Assert.ThrowsAsync<InvalidBookException>(() => reader.ReadAsync(path, Ct));

        Assert.Contains("compression ratio", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Archive_limits_are_enforced()
    {
        var many = HostileFormats.WriteTo(directory.Combine("many.cbz"), HostileFormats.ManyEntries(30));
        var large = ComicBuilder.WithPages(ComicFormat.Zip, "1.png", "2.png").WriteTo(directory.Combine("large.cbz"));

        await Assert.ThrowsAsync<InvalidBookException>(() => new ComicArchiveReader(new FormatLimits { MaxArchiveEntries = 10 }).ReadAsync(many, Ct));
        await Assert.ThrowsAsync<InvalidBookException>(() => new ComicArchiveReader(new FormatLimits { MaxArchiveUncompressedBytes = 100 }).ReadAsync(large, Ct));
        await Assert.ThrowsAsync<InvalidBookException>(() => new ComicArchiveReader(new FormatLimits { MaxEntryBytes = 100 }).ReadAsync(large, Ct));
    }

    [Fact]
    public async Task Oversized_cover_is_skipped()
    {
        var path = ComicBuilder.WithPages(ComicFormat.Zip, "1.png").WriteTo(directory.Combine("big-cover.cbz"));

        var result = await new ComicArchiveReader(new FormatLimits { MaxCoverBytes = 10 }).ReadAsync(path, Ct);

        Assert.Null(result.Cover);
        Assert.Equal(1, result.Metadata.NumberOfPages);
    }

    [Fact]
    public async Task Traversal_entry_names_are_read_in_memory_and_harmless()
    {
        var path = HostileFormats.WriteTo(directory.Combine("evil", "traversal.cbz"), HostileFormats.TraversalComic());

        var result = await reader.ReadAsync(path, Ct);

        Assert.Equal("Traversal", result.Metadata.Title);
        Assert.Equal(3, result.Metadata.NumberOfPages);
        Assert.Equal(["traversal.cbz"], Directory.GetFileSystemEntries(directory.Combine("evil")).Select(Path.GetFileName));
        Assert.False(File.Exists(directory.Combine("etc", "evil.png")));
    }

    [Fact]
    public async Task External_entities_in_comic_info_are_refused()
    {
        var secret = directory.Combine("secret.txt");
        await File.WriteAllTextAsync(secret, "TOP-SECRET-VALUE", Ct);
        var path = HostileFormats.WriteTo(directory.Combine("xxe.cbz"), HostileFormats.ComicInfoWithEntity(secret));

        var ex = await Record.ExceptionAsync(() => reader.ReadAsync(path, Ct));

        Assert.IsType<InvalidBookException>(ex);
    }

    [Theory]
    [MemberData(nameof(Formats))]
    public async Task Corrupt_archives_raise_invalid_book(ComicFormat format, string extension, string mediaType)
    {
        var valid = ComicBuilder.WithPages(format, "1.png", "2.png").Build();
        var garbage = HostileFormats.WriteTo(directory.Combine("garbage" + extension), HostileFormats.Garbage());
        var truncated = HostileFormats.WriteTo(directory.Combine("truncated" + extension), HostileFormats.Truncate(valid, 0.3));

        Assert.Equal(mediaType, reader.GetMediaType(garbage));
        await Assert.ThrowsAsync<InvalidBookException>(() => reader.ReadAsync(garbage, Ct));
        await Assert.ThrowsAsync<InvalidBookException>(() => reader.ReadAsync(truncated, Ct));
    }

    [Theory]
    [InlineData("page.png", true)]
    [InlineData("dir/page.JPG", true)]
    [InlineData("dir\\page.webp", true)]
    [InlineData("__MACOSX/page.png", false)]
    [InlineData("dir/.page.png", false)]
    [InlineData("ComicInfo.xml", false)]
    public void Page_detection(string key, bool expected) => Assert.Equal(expected, ComicArchiveReader.IsPage(key));

    public void Dispose() => directory.Dispose();
}
