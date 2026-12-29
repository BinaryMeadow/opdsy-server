using Microsoft.EntityFrameworkCore;
using Opdsy.Server.Data.Entities;
using Opdsy.Server.Testing;

namespace Opdsy.Server.Library.Tests;

public sealed class ReimportIdentityTests
{
    private const string Title = "Hitler's U-Boat War";
    private const string Author = "Clay Blair";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Edited_copy_at_a_new_path_keeps_the_publication_file_and_user_state()
    {
        await using var harness = await LibraryHarness.CreateAsync();
        const string identifier = "urn:uuid:5f1d3c1e-7a51-4f4e-9d1e-0c3f8b1f2a11";
        harness.AddBook("Clay Blair/Hitler's U-Boat War (12)/book.epub", Book(identifier));
        await harness.ScanAsync();
        var before = (await harness.FilesAsync()).Single();
        var userId = await AddUserStateAsync(harness, before.PublicationId!.Value);

        File.Delete(harness.Book("Clay Blair/Hitler's U-Boat War (12)/book.epub"));
        harness.AddBook("Clay Blair/Hitler's U-Boat War (13)/Hitler's U-Boat War - Clay Blair.epub", Book(identifier, "Edited in Calibre.").WithCover(60, 90));
        var result = await harness.ScanAsync();

        var after = (await harness.FilesAsync()).Single();
        var publication = Assert.Single(await harness.PublicationsAsync());
        Assert.Equal(1, result.Counters.Replaced);
        Assert.Equal(before.Id, after.Id);
        Assert.Equal("Clay Blair/Hitler's U-Boat War (13)/Hitler's U-Boat War - Clay Blair.epub", after.RelativePath);
        Assert.False(after.IsMissing);
        Assert.NotEqual(before.ContentHash, after.ContentHash);
        Assert.Equal(before.PublicationId, publication.Id);
        Assert.Equal(before.Publication!.Identifier, publication.Identifier);
        Assert.Equal("Edited in Calibre.", publication.Description);
        Assert.Null(publication.UnavailableSince);
        Assert.NotEmpty(publication.Images);
        await AssertUserStateAsync(harness, userId, publication.Id);
    }

    [Fact]
    public async Task Book_returning_after_its_file_was_purged_rejoins_its_publication()
    {
        await using var harness = await LibraryHarness.CreateAsync(s => s["Opdsy:Scanning:MissingGracePeriod"] = "00:00:00");
        const string identifier = "urn:isbn:9780679457428";
        harness.AddBook("u-boat.epub", Book(identifier));
        harness.AddBook("unread.epub", new EpubBuilder { Title = "Unread" });
        await harness.ScanAsync();
        var before = (await harness.FilesAsync()).Single(f => f.RelativePath == "u-boat.epub");
        var userId = await AddUserStateAsync(harness, before.PublicationId!.Value);

        File.Delete(harness.Book("u-boat.epub"));
        File.Delete(harness.Book("unread.epub"));
        harness.AddBook("keep.epub", new EpubBuilder { Title = "Keep" });
        var purge = await harness.ScanAsync();
        var retained = await harness.PublicationsAsync();
        Assert.Equal(2, purge.Counters.Purged);
        var kept = Assert.Single(retained, p => p.Id == before.PublicationId);
        Assert.Empty(kept.Files);
        Assert.NotNull(kept.UnavailableSince);
        Assert.DoesNotContain(retained, p => p.Title == "Unread");

        harness.Clock.Advance(TimeSpan.FromDays(30));
        harness.AddBook("returned/u-boat (new download).epub", Book(identifier, "A fresh copy."));
        var result = await harness.ScanAsync();

        var publication = Assert.Single(await harness.PublicationsAsync(), p => p.Title == Title);
        Assert.Equal(1, result.Counters.Replaced);
        Assert.Equal(before.PublicationId, publication.Id);
        Assert.Equal(before.Publication!.Identifier, publication.Identifier);
        Assert.Equal("returned/u-boat (new download).epub", Assert.Single(publication.Files).RelativePath);
        Assert.Null(publication.UnavailableSince);
        await AssertUserStateAsync(harness, userId, publication.Id);
    }

    [Fact]
    public async Task Copy_while_the_original_is_still_on_disk_stays_a_separate_publication()
    {
        await using var harness = await LibraryHarness.CreateAsync();
        const string identifier = "urn:uuid:0b2a7e1c-5d0e-4a4f-8f43-3a1d1c9c0001";
        harness.AddBook("original.epub", Book(identifier));
        await harness.ScanAsync();

        harness.AddBook("copy.epub", Book(identifier, "Another edition."));
        var result = await harness.ScanAsync();

        Assert.Equal(0, result.Counters.Replaced);
        Assert.Equal(2, (await harness.PublicationsAsync()).Count);
    }

    [Fact]
    public async Task Books_with_different_identifiers_are_not_matched()
    {
        await using var harness = await LibraryHarness.CreateAsync();
        harness.AddBook("first.epub", Book("urn:uuid:11111111-1111-4111-8111-111111111111"));
        await harness.ScanAsync();
        var before = (await harness.PublicationsAsync()).Single();

        File.Delete(harness.Book("first.epub"));
        harness.AddBook("second.epub", Book("urn:uuid:22222222-2222-4222-8222-222222222222"));
        var result = await harness.ScanAsync();

        Assert.Equal(0, result.Counters.Replaced);
        Assert.Contains(await harness.PublicationsAsync(), p => p.Id != before.Id && p.Files.Any(f => !f.IsMissing));
    }

    [Fact]
    public async Task Shared_identifier_with_a_different_title_and_author_is_not_matched()
    {
        await using var harness = await LibraryHarness.CreateAsync();
        const string identifier = "urn:uuid:33333333-3333-4333-8333-333333333333";
        harness.AddBook("first.epub", Book(identifier));
        await harness.ScanAsync();

        File.Delete(harness.Book("first.epub"));
        var other = new EpubBuilder { Title = "Something Else", Identifier = identifier };
        other.Authors.Clear();
        other.Authors.Add(new EpubAuthor("Someone Else"));
        harness.AddBook("second.epub", other);
        var result = await harness.ScanAsync();

        Assert.Equal(0, result.Counters.Replaced);
        Assert.Equal(2, (await harness.PublicationsAsync()).Count);
    }

    [Fact]
    public async Task Books_without_identifiers_match_on_title_author_and_format()
    {
        await using var harness = await LibraryHarness.CreateAsync();
        harness.AddBook("first.epub", Book(string.Empty));
        await harness.ScanAsync();
        var before = (await harness.PublicationsAsync()).Single();

        File.Delete(harness.Book("first.epub"));
        harness.AddBook("renamed.epub", Book(string.Empty, "Re-saved."));
        var result = await harness.ScanAsync();

        Assert.Equal(1, result.Counters.Replaced);
        Assert.Equal(before.Id, Assert.Single(await harness.PublicationsAsync()).Id);
    }

    [Fact]
    public async Task Books_without_identifiers_by_a_different_author_are_not_matched()
    {
        await using var harness = await LibraryHarness.CreateAsync();
        harness.AddBook("first.epub", Book(string.Empty));
        await harness.ScanAsync();

        File.Delete(harness.Book("first.epub"));
        var other = Book(string.Empty, "Different.");
        other.Authors.Clear();
        other.Authors.Add(new EpubAuthor("Another Writer"));
        harness.AddBook("second.epub", other);
        var result = await harness.ScanAsync();

        Assert.Equal(0, result.Counters.Replaced);
        Assert.Equal(2, (await harness.PublicationsAsync()).Count);
    }

    [Fact]
    public async Task Ambiguous_matches_are_left_alone()
    {
        await using var harness = await LibraryHarness.CreateAsync();
        harness.AddBook("one.epub", Book(string.Empty));
        harness.AddBook("two.epub", Book(string.Empty, "Second copy."));
        await harness.ScanAsync();

        File.Delete(harness.Book("one.epub"));
        File.Delete(harness.Book("two.epub"));
        harness.AddBook("three.epub", Book(string.Empty, "Third copy."));
        var result = await harness.ScanAsync();

        Assert.Equal(0, result.Counters.Replaced);
        Assert.Equal(3, (await harness.PublicationsAsync()).Count);
    }

    private static EpubBuilder Book(string identifier, string? description = null)
    {
        var builder = new EpubBuilder { Title = Title, Identifier = identifier, Description = description };
        builder.Authors.Clear();
        builder.Authors.Add(new EpubAuthor(Author, "Blair, Clay"));
        return builder;
    }

    private static Task<int> AddUserStateAsync(LibraryHarness harness, int publicationId) =>
        harness.QueryAsync(async db =>
        {
            var now = harness.Clock.GetUtcNow();
            var user = new User { UserName = "reader", PasswordHash = "unused" };
            db.Users.Add(user);
            await db.SaveChangesAsync(Ct);
            var collection = new Collection { Uid = Guid.NewGuid(), OwnerUserId = user.Id, Name = "War", CreatedAt = now, UpdatedAt = now };
            db.Collections.Add(collection);
            await db.SaveChangesAsync(Ct);
            db.ReadingProgress.Add(new ReadingProgress { UserId = user.Id, PublicationId = publicationId, Progression = 0.42, Modified = now, UpdatedAt = now });
            db.Favourites.Add(new Favourite { UserId = user.Id, PublicationId = publicationId, AddedAt = now });
            db.Annotations.Add(new Annotation { UserId = user.Id, Id = Guid.NewGuid().ToString(), PublicationId = publicationId, Motivation = "highlighting", Created = now, Modified = now, Document = "{}" });
            db.CollectionItems.Add(new CollectionItem { CollectionId = collection.Id, PublicationId = publicationId, AddedAt = now });
            await db.SaveChangesAsync(Ct);
            return user.Id;
        });

    private static async Task AssertUserStateAsync(LibraryHarness harness, int userId, int publicationId)
    {
        var state = await harness.QueryAsync(async db => (
            Progress: await db.ReadingProgress.AsNoTracking().SingleAsync(p => p.UserId == userId, Ct),
            Favourite: await db.Favourites.AsNoTracking().SingleAsync(f => f.UserId == userId, Ct),
            Annotation: await db.Annotations.AsNoTracking().SingleAsync(a => a.UserId == userId, Ct),
            Item: await db.CollectionItems.AsNoTracking().SingleAsync(Ct)));
        Assert.Equal(publicationId, state.Progress.PublicationId);
        Assert.Equal(0.42, state.Progress.Progression);
        Assert.Equal(publicationId, state.Favourite.PublicationId);
        Assert.Equal(publicationId, state.Annotation.PublicationId);
        Assert.Equal(publicationId, state.Item.PublicationId);
    }
}
