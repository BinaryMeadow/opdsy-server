using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Opdsy.Server.Data;
using Opdsy.Server.Data.Entities;
using Opdsy.Server.Library.Scanning;
using Opdsy.Server.Metadata;
using Opdsy.Server.Testing;

namespace Opdsy.Server.Library.Tests;

public sealed class LibraryScannerTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task First_scan_adds_publications_with_metadata()
    {
        await using var harness = await LibraryHarness.CreateAsync();
        var builder = EpubBuilder.Epub3().WithCover(400, 600);
        builder.Title = "Rich Book";
        builder.Subjects.Add("Fantasy");
        builder.Collection = ("Saga", "1");
        harness.AddBook("Jane Writer/Rich Book.epub", builder);
        harness.AddBook("Other.epub");
        await File.WriteAllTextAsync(harness.Book("notes.docx"), "ignored", Ct);

        var result = await harness.ScanAsync();
        var publications = await harness.PublicationsAsync();

        Assert.Equal(ScanOutcome.Completed, result.Outcome);
        Assert.Equal(2, result.Counters.Added);
        Assert.Equal(2, publications.Count);
        var rich = publications.Single(p => p.Title == "Rich Book");
        Assert.Equal("Jane Writer", rich.Contributors.Single().Contributor!.Name);
        Assert.Equal("Writer, Jane", rich.Contributors.Single().Contributor!.SortAs);
        Assert.Equal("Fantasy", rich.Tags.Single().Name);
        Assert.Equal("Saga", rich.Series?.Name);
        Assert.Equal(1m, rich.SeriesPosition);
        Assert.Equal(3, rich.Images.Count);
        Assert.StartsWith("urn:uuid:", rich.Identifier, StringComparison.Ordinal);
        Assert.Equal("application/epub+zip", rich.Files.Single().MediaType);
        Assert.NotNull(rich.Files.Single().ContentHash);
    }

    [Fact]
    public async Task Combined_and_variant_author_names_resolve_to_one_contributor_each()
    {
        await using var harness = await LibraryHarness.CreateAsync();
        var first = EpubBuilder.Epub3();
        first.Title = "Stone";
        first.Authors.Clear();
        first.Authors.Add(new EpubAuthor("J. K. Rowling"));
        harness.AddBook("a/Stone.epub", first);
        await harness.ScanAsync();

        var second = EpubBuilder.Epub3();
        second.Title = "Chamber";
        second.Authors.Clear();
        second.Authors.Add(new EpubAuthor("J. K. Rowling"));
        second.Authors.Add(new EpubAuthor("J.K. Rowling, Mary GrandPré"));
        harness.AddBook("b/Chamber.epub", second);
        await harness.ScanAsync();

        var publications = await harness.PublicationsAsync();
        var chamber = publications.Single(p => p.Title == "Chamber");
        Assert.Equal(["J. K. Rowling", "Mary GrandPré"], chamber.Contributors.OrderBy(c => c.Position).Select(c => c.Contributor!.Name));
        Assert.Equal(
            publications.Single(p => p.Title == "Stone").Contributors.Single().ContributorId,
            chamber.Contributors.OrderBy(c => c.Position).First().ContributorId);
    }

    [Fact]
    public async Task Inverted_and_differently_cased_names_resolve_to_the_same_contributor()
    {
        await using var harness = await LibraryHarness.CreateAsync();
        var first = EpubBuilder.Epub3();
        first.Title = "Discount Armageddon";
        first.Authors.Clear();
        first.Authors.Add(new EpubAuthor("Seanan McGuire"));
        first.Contributors.Add(new EpubAuthor("calibre (7.4.0) [http://calibre-ebook.com]", null, "bkp"));
        harness.AddBook("a/Discount Armageddon.epub", first);
        await harness.ScanAsync();

        var second = EpubBuilder.Epub3();
        second.Title = "Midnight Blue-Light Special";
        second.Authors.Clear();
        second.Authors.Add(new EpubAuthor("Mcguire, Seanan"));
        harness.AddBook("b/Midnight Blue-Light Special.epub", second);
        await harness.ScanAsync();

        var publications = await harness.PublicationsAsync();
        var contributors = publications.SelectMany(p => p.Contributors).ToList();
        Assert.Single(contributors.Select(c => c.ContributorId).Distinct());
        Assert.Equal("Seanan McGuire", contributors[0].Contributor!.Name);
        Assert.All(publications, p => Assert.Equal("author", p.Contributors.Single().Role));
    }

    [Fact]
    public async Task Rescan_without_changes_is_stable()
    {
        await using var harness = await LibraryHarness.CreateAsync();
        harness.AddBook("a.epub");
        await harness.ScanAsync();
        var before = await harness.PublicationsAsync();

        var result = await harness.ScanAsync();
        var after = await harness.PublicationsAsync();

        Assert.Equal(0, result.Counters.Added + result.Counters.Updated + result.Counters.Moved + result.Counters.MarkedMissing);
        Assert.Equal(before.Single().Id, after.Single().Id);
        Assert.Equal(before.Single().Identifier, after.Single().Identifier);
    }

    [Fact]
    public async Task Rename_and_move_keep_the_publication()
    {
        await using var harness = await LibraryHarness.CreateAsync();
        harness.AddBook("a.epub");
        await harness.ScanAsync();
        var original = (await harness.PublicationsAsync()).Single();

        Directory.CreateDirectory(harness.Book("moved"));
        File.Move(harness.Book("a.epub"), harness.Book("moved/renamed.epub"));
        var result = await harness.ScanAsync();
        var files = await harness.FilesAsync();

        Assert.Equal(1, result.Counters.Moved);
        Assert.Equal(0, result.Counters.Added);
        Assert.Equal("moved/renamed.epub", files.Single().RelativePath);
        Assert.Equal(original.Id, files.Single().PublicationId);
        Assert.False(files.Single().IsMissing);
    }

    [Fact]
    public async Task Duplicate_copy_is_a_new_publication()
    {
        await using var harness = await LibraryHarness.CreateAsync();
        harness.AddBook("a.epub");
        await harness.ScanAsync();

        File.Copy(harness.Book("a.epub"), harness.Book("copy.epub"));
        var result = await harness.ScanAsync();

        Assert.Equal(1, result.Counters.Added);
        Assert.Equal(2, (await harness.PublicationsAsync()).Count);
    }

    [Fact]
    public async Task Edited_file_updates_extracted_metadata()
    {
        await using var harness = await LibraryHarness.CreateAsync();
        harness.AddBook("a.epub", new EpubBuilder { Title = "Before" });
        await harness.ScanAsync();

        harness.AddBook("a.epub", new EpubBuilder { Title = "After", Body = "Changed content" });
        File.SetLastWriteTimeUtc(harness.Book("a.epub"), DateTime.UtcNow.AddMinutes(5));
        var result = await harness.ScanAsync();

        Assert.Equal(1, result.Counters.Updated);
        Assert.Equal("After", (await harness.PublicationsAsync()).Single().Title);
    }

    [Fact]
    public async Task Touched_but_identical_file_is_not_re_extracted()
    {
        await using var harness = await LibraryHarness.CreateAsync();
        harness.AddBook("a.epub");
        await harness.ScanAsync();

        File.SetLastWriteTimeUtc(harness.Book("a.epub"), DateTime.UtcNow.AddMinutes(5));
        var result = await harness.ScanAsync();

        Assert.Equal(0, result.Counters.Updated);
    }

    [Fact]
    public async Task Invalid_books_fall_back_to_filename_metadata()
    {
        await using var harness = await LibraryHarness.CreateAsync();
        Directory.CreateDirectory(harness.Book("Some Author"));
        await File.WriteAllBytesAsync(harness.Book("Some Author/Broken Book.epub"), HostileEpubs.MalformedZip(), Ct);
        await File.WriteAllBytesAsync(harness.Book("Writer Name - Traversal.epub"), HostileEpubs.TraversalEntry(), Ct);
        harness.AddBook("Folder Author/Untitled.epub", EpubBuilder.WithoutMetadata());

        var result = await harness.ScanAsync();
        var publications = await harness.PublicationsAsync();

        Assert.Equal(3, result.Counters.Added);
        Assert.Contains(publications, p => p.Title == "Broken Book" && p.Contributors.Count == 0);
        Assert.Contains(publications, p => p.Title == "Traversal" && p.Contributors.Single().Contributor!.Name == "Writer Name");
        Assert.Contains(publications, p => p.Title == "Untitled" && p.Contributors.Count == 0);
        Assert.False(File.Exists(Path.Combine(harness.Scratch, "evil.txt")));
    }

    [Fact]
    public async Task Include_and_exclude_globs_filter_the_walk()
    {
        await using var harness = await LibraryHarness.CreateAsync(s =>
        {
            s["Opdsy:Libraries:0:Name"] = "Fiction";
            s["Opdsy:Libraries:0:Path"] = "fiction";
            s["Opdsy:Libraries:0:Include:0"] = "**/*.epub";
            s["Opdsy:Libraries:0:Exclude:0"] = "drafts/**";
        });
        harness.AddBook("fiction/keep.epub");
        harness.AddBook("fiction/drafts/skip.epub");
        harness.AddBook("fiction/.hidden/skip.epub");
        harness.AddBook("elsewhere.epub");

        await harness.ScanAsync();
        var files = await harness.FilesAsync();

        Assert.Equal("keep.epub", Assert.Single(files).RelativePath);
    }

    [Fact]
    public async Task Symlinked_files_are_not_followed_during_the_walk()
    {
        await using var harness = await LibraryHarness.CreateAsync();
        var outside = new EpubBuilder().WriteTo(Path.Combine(harness.Scratch, "outside.epub"));
        File.CreateSymbolicLink(harness.Book("link.epub"), outside);
        Directory.CreateSymbolicLink(harness.Book("linked-dir"), harness.Scratch);
        harness.AddBook("real.epub");

        await harness.ScanAsync();

        Assert.Equal("real.epub", Assert.Single(await harness.FilesAsync()).RelativePath);
    }

    [Fact]
    public async Task Interrupted_scan_resumes_and_completes_consistently()
    {
        using var interrupt = new CancellationTokenSource();
        var reads = 0;
        await using var harness = await LibraryHarness.CreateAsync(
            s => s["Opdsy:Scanning:BatchSize"] = "2",
            inner => new CallbackReader(inner, () =>
            {
                if (Interlocked.Increment(ref reads) == 5)
                {
                    interrupt.Cancel();
                }
            }));
        for (var i = 0; i < 9; i++)
        {
            harness.AddBook($"book-{i}.epub");
        }

        using var linked = CancellationTokenSource.CreateLinkedTokenSource(interrupt.Token, Ct);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => harness.ScanWithAsync(linked.Token));

        var partial = await harness.QueryAsync(async db => (
            Scans: await db.LibraryScans.AsNoTracking().ToListAsync(Ct),
            Files: await db.LibraryFiles.CountAsync(Ct),
            Orphans: await db.LibraryFiles.CountAsync(f => f.PublicationId == null, Ct)));
        var interrupted = Assert.Single(partial.Scans);
        Assert.Null(interrupted.CompletedAt);
        Assert.Equal(4, partial.Files);
        Assert.Equal(4, interrupted.FilesProcessed);
        Assert.Equal(0, partial.Orphans);

        var result = await harness.ScanAsync();
        var final = await harness.QueryAsync(async db => (
            Scans: await db.LibraryScans.AsNoTracking().ToListAsync(Ct),
            Files: await db.LibraryFiles.AsNoTracking().ToListAsync(Ct),
            Publications: await db.Publications.CountAsync(Ct)));

        Assert.True(result.Resumed);
        Assert.Equal(interrupted.Id, result.ScanId);
        Assert.Equal(5, result.Counters.Added);
        var completed = Assert.Single(final.Scans);
        Assert.NotNull(completed.CompletedAt);
        Assert.Equal(9, final.Files.Count);
        Assert.Equal(9, final.Publications);
        Assert.All(final.Files, f => Assert.False(f.IsMissing));
        Assert.All(final.Files, f => Assert.Equal(completed.Id, f.LastSeenScanId));
    }

    [Fact]
    public async Task Each_batch_tracks_only_its_own_entities()
    {
        var observer = new TrackedContributorObserver();
        await using var harness = await LibraryHarness.CreateAsync(services: s => Microsoft.Extensions.DependencyInjection.EntityFrameworkServiceCollectionExtensions.ConfigureDbContext<OpdsyDbContext>(s, o => o.AddInterceptors(observer)));
        for (var i = 0; i < 10; i++)
        {
            var builder = new EpubBuilder { Title = $"Book {i}" };
            builder.Authors.Clear();
            builder.Authors.Add(new EpubAuthor($"Author {i}", null));
            harness.AddBook($"book-{i}.epub", builder);
        }

        var result = await harness.ScanAsync();

        Assert.Equal(10, result.Counters.Added);
        Assert.NotEmpty(observer.Counts);
        Assert.All(observer.Counts, count => Assert.InRange(count, 0, 2));
    }

    [Fact]
    public async Task Unconfigured_library_is_not_scanned()
    {
        await using var harness = await LibraryHarness.CreateAsync();

        var result = await harness.Services.GetRequiredServiceOf<LibraryScanner>().ScanAsync(999, Ct);

        Assert.Equal(ScanOutcome.NotConfigured, result.Outcome);
    }

    private sealed class CallbackReader(IBookReader inner, Action onRead) : IBookReader
    {
        public string GetMediaType(string path) => inner.GetMediaType(path);

        public IReadOnlyCollection<string> Extensions => inner.Extensions;

        public Task<BookReadResult> ReadAsync(string path, CancellationToken cancellationToken)
        {
            onRead();
            return inner.ReadAsync(path, cancellationToken);
        }

        public Task<byte[]?> ReadCoverAsync(string path, CancellationToken cancellationToken) => inner.ReadCoverAsync(path, cancellationToken);
    }

    private sealed class TrackedContributorObserver : SaveChangesInterceptor
    {
        public List<int> Counts { get; } = [];

        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(eventData);
            Counts.Add(eventData.Context!.ChangeTracker.Entries<Contributor>().Count());
            return base.SavingChangesAsync(eventData, result, cancellationToken);
        }
    }
}

internal static class ServiceProviderTestExtensions
{
    public static T GetRequiredServiceOf<T>(this IServiceProvider services)
        where T : notnull =>
        Microsoft.Extensions.DependencyInjection.ServiceProviderServiceExtensions.GetRequiredService<T>(services);

}
