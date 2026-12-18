using Opdsy.Server.Data;
using Opdsy.Server.Data.Entities;

namespace Opdsy.Server.Opds.Tests;

internal static class StandardCatalogue
{
    public static async Task SeedAsync(OpdsTestHost host)
    {
        var covers = host.Directory.Combine("covers");
        await host.SeedAsync(db =>
        {
            Populate(db, host.Directory.Combine("books", "fiction"), host.Directory.Combine("books", "archive"));
            return Task.CompletedTask;
        });
        FakeCoverSource.Write(covers, 1, "cover", 600, 900);
        FakeCoverSource.Write(covers, 1, "thumbnail-256", 256, 384);
        FakeCoverSource.Write(covers, 1, "thumbnail-512", 512, 768);
    }

    private static void Populate(OpdsyDbContext db, string fictionRoot, string archiveRoot)
    {
        var fiction = Seed.Library(db, "Fiction", fictionRoot);
        var archive = Seed.Library(db, "Archive", archiveRoot, offline: true);
        var writer = new Contributor { Name = "Ada Quill", SortAs = "Quill, Ada" };
        var translator = new Contributor { Name = "Bram Fennick", SortAs = "Fennick, Bram" };
        var reader = new Contributor { Name = "Cora Voice" };
        var series = new Series { Name = "The Lantern Cycle" };
        var adventure = new Tag { Name = "Adventure" };
        var schemed = new Tag { Name = "Fiction / General", Scheme = "https://www.bisg.org/bisac" };
        var loose = new Tag { Name = "Loose", Scheme = "not a uri" };

        var first = Seed.Book(db, fiction, "The Lantern Keeper", 1, "Lantern Keeper, The");
        first.Subtitle = "A Tale of Light";
        first.Description = "A keeper tends a lantern.";
        first.Language = "en_GB";
        first.Publisher = "Sample Press";
        first.Published = new DateOnly(2001, 2, 3);
        first.Series = series;
        first.SeriesPosition = 2m;
        first.Contributors.Add(new PublicationContributor { Contributor = writer, Role = "author", Position = 0 });
        first.Contributors.Add(new PublicationContributor { Contributor = translator, Role = "translator", Position = 0 });
        first.Contributors.Add(new PublicationContributor { Contributor = reader, Role = "narrator", Position = 0 });
        first.Tags.Add(adventure);
        first.Tags.Add(schemed);
        first.Images.Add(new Image { Rel = "cover", MediaType = "image/png", Width = 600, Height = 900, CachePath = "c" });
        first.Images.Add(new Image { Rel = "thumbnail-256", MediaType = "image/png", Width = 256, Height = 384, CachePath = "t2" });
        first.Images.Add(new Image { Rel = "thumbnail-512", MediaType = "image/png", Width = 512, Height = 768, CachePath = "t5" });

        db.SaveChanges();

        var second = Seed.Book(db, fiction, "Before the Lantern", 2);
        second.Language = "fr";
        second.Series = series;
        second.SeriesPosition = 1.5m;
        second.Contributors.Add(new PublicationContributor { Contributor = writer, Role = "author", Position = 0 });
        second.Contributors.Add(new PublicationContributor { Contributor = translator, Role = "colorist", Position = 1 });
        second.Contributors.Add(new PublicationContributor { Contributor = reader, Role = "letterer", Position = 2 });
        second.Tags.Add(loose);
        second.Files.First().IsMissing = true;
        second.Files.First().MissingSince = Seed.Time.AddDays(1);
        second.UnavailableSince = Seed.Time.AddDays(1);

        db.SaveChanges();

        var third = Seed.Book(db, archive, "Catalogue of Shelves", 3);
        third.Language = "not a language!";
        third.Contributors.Add(new PublicationContributor { Contributor = translator, Role = "editor", Position = 0 });
        third.Tags.Add(adventure);

        db.SaveChanges();

        var orphan = new Publication { Identifier = "urn:uuid:orphan", Title = "Orphan", SortTitle = "Orphan", Modified = Seed.Time, Added = Seed.Time };
        orphan.Tags.Add(new Tag { Name = "Hidden" });
        db.Publications.Add(orphan);

        var owner = new User { UserName = "curator", PasswordHash = "x", CreatedAt = Seed.Time };
        db.Users.Add(owner);
        var picks = new Collection { Uid = Guid.NewGuid(), Owner = owner, Name = "Staff picks", Description = "Chosen by the staff.", CreatedAt = Seed.Time, UpdatedAt = Seed.Time };
        picks.Items.Add(new CollectionItem { Publication = third, Position = 0 });
        picks.Items.Add(new CollectionItem { Publication = first, Position = 1 });
        db.Collections.Add(picks);
        var hidden = new Collection { Uid = Guid.NewGuid(), Owner = owner, Name = "Hidden picks", CreatedAt = Seed.Time, UpdatedAt = Seed.Time };
        hidden.Items.Add(new CollectionItem { Publication = orphan, Position = 0 });
        db.Collections.Add(hidden);
    }
}
