using Microsoft.Extensions.DependencyInjection;
using Opdsy.Server.Library.Publications;
using Opdsy.Server.Metadata;
using Opdsy.Server.Testing;

namespace Opdsy.Server.Library.Tests;

public sealed class MetadataOverrideTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Override_survives_rescan_while_extracted_metadata_updates()
    {
        await using var harness = await LibraryHarness.CreateAsync();
        var builder = new EpubBuilder { Title = "Original", Publisher = "First Press" };
        builder.Subjects.Add("Old Subject");
        harness.AddBook("a.epub", builder);
        await harness.ScanAsync();
        var id = (await harness.PublicationsAsync()).Single().Id;

        var view = await WithServiceAsync(harness, s => s.SetAsync(id, new MetadataOverride
        {
            Title = "Corrected Title",
            Authors = ["Real Author"],
            Tags = ["Curated"],
            Series = "My Series",
            SeriesPosition = 4,
        }, Ct));
        Assert.Equal("Corrected Title", view!.Effective.Title);

        var updated = new EpubBuilder { Title = "Changed Upstream", Publisher = "Second Press", Body = "new" };
        harness.AddBook("a.epub", updated);
        File.SetLastWriteTimeUtc(harness.Book("a.epub"), DateTime.UtcNow.AddMinutes(1));
        await harness.ScanAsync();

        var publication = (await harness.PublicationsAsync()).Single();
        var after = await WithServiceAsync(harness, s => s.GetAsync(id, Ct));
        Assert.Equal("Corrected Title", publication.Title);
        Assert.Equal("Second Press", publication.Publisher);
        Assert.Equal("Real Author", publication.Contributors.Single().Contributor!.Name);
        Assert.Equal("Curated", publication.Tags.Single().Name);
        Assert.Equal("My Series", publication.Series!.Name);
        Assert.Equal(4m, publication.SeriesPosition);
        Assert.Equal("Changed Upstream", after!.Extracted.Title);
        Assert.Equal("Corrected Title", after.Override!.Title);
    }

    [Fact]
    public async Task Rating_override_is_normalised_written_to_columns_and_cleared()
    {
        await using var harness = await LibraryHarness.CreateAsync();
        var builder = EpubBuilder.Epub2();
        builder.ExtraMetadata.Add("<meta name=\"calibre:rating\" content=\"6\"/>");
        harness.AddBook("a.epub", builder);
        await harness.ScanAsync();
        var id = (await harness.PublicationsAsync()).Single().Id;
        Assert.Equal(3, (await harness.PublicationsAsync()).Single().Rating);

        var view = await WithServiceAsync(harness, s => s.SetAsync(id, new MetadataOverride { Rating = new BookRating(4.666, 120, "  Goodreads  ") }, Ct));
        var publication = (await harness.PublicationsAsync()).Single();

        Assert.Equal(new BookRating(4.67, 120, "Goodreads"), view!.Effective.Rating);
        Assert.Equal((4.67, 120, "Goodreads"), (publication.Rating, publication.RatingCount, publication.RatingSource));

        await WithServiceAsync(harness, s => s.ClearAsync(id, Ct));
        publication = (await harness.PublicationsAsync()).Single();
        Assert.Equal((3d, default(int?), "Calibre"), (publication.Rating!.Value, publication.RatingCount, publication.RatingSource));
    }

    [Fact]
    public async Task Clearing_override_restores_extracted_metadata()
    {
        await using var harness = await LibraryHarness.CreateAsync();
        harness.AddBook("a.epub", new EpubBuilder { Title = "Original" });
        await harness.ScanAsync();
        var id = (await harness.PublicationsAsync()).Single().Id;
        await WithServiceAsync(harness, s => s.SetAsync(id, new MetadataOverride { Title = "Other", Language = "fr" }, Ct));

        var view = await WithServiceAsync(harness, s => s.ClearAsync(id, Ct));
        var publication = (await harness.PublicationsAsync()).Single();

        Assert.Null(view!.Override);
        Assert.Equal("Original", publication.Title);
        Assert.Equal("en", publication.Language);
    }

    [Fact]
    public async Task Unknown_publication_returns_null()
    {
        await using var harness = await LibraryHarness.CreateAsync();

        Assert.Null(await WithServiceAsync(harness, s => s.GetAsync(42, Ct)));
        Assert.Null(await WithServiceAsync(harness, s => s.SetAsync(42, new MetadataOverride(), Ct)));
        Assert.Null(await WithServiceAsync(harness, s => s.ClearAsync(42, Ct)));
    }

    [Fact]
    public void Merge_prefers_override_fields_and_keeps_other_roles()
    {
        var extracted = new BookMetadata
        {
            Title = "T",
            SortTitle = "T sort",
            Contributors = [new BookContributor("A", ContributorRoles.Author), new BookContributor("E", ContributorRoles.Editor)],
            Series = new BookSeries("S", 2m),
        };

        var merged = EffectiveMetadata.Merge(extracted, new MetadataOverride { Title = "New", Authors = ["B", " "], SeriesPosition = 5m });
        var sameSeries = EffectiveMetadata.Merge(extracted, new MetadataOverride { Series = "S" });
        var newSeries = EffectiveMetadata.Merge(extracted, new MetadataOverride { Series = "Other" });

        Assert.Equal("New", merged.Title);
        Assert.Null(merged.SortTitle);
        Assert.Equal(["B"], merged.GetAuthors().Select(a => a.Name));
        Assert.Contains(merged.Contributors, c => c.Name == "E");
        Assert.Equal(new BookSeries("S", 5m), merged.Series);
        Assert.Equal(new BookSeries("S", 2m), sameSeries.Series);
        Assert.Equal(new BookSeries("Other"), newSeries.Series);
        Assert.Same(extracted, EffectiveMetadata.Merge(extracted, null));
    }

    private static async Task<T> WithServiceAsync<T>(LibraryHarness harness, Func<MetadataOverrideService, Task<T>> action)
    {
        await using var scope = harness.Services.CreateAsyncScope();
        return await action(scope.ServiceProvider.GetRequiredService<MetadataOverrideService>());
    }
}
