using System.Net;
using System.Text.Json;
using Opdsy.Server.Data.Entities;

namespace Opdsy.Server.Opds.Tests;

public sealed class RichMetadataTests : IAsyncLifetime
{
    private static readonly string[] Roles = ["author", "penciler", "inker", "colorist", "letterer", "artist", "illustrator", "editor"];

    private OpdsTestHost host = null!;

    public async ValueTask InitializeAsync()
    {
        host = await OpdsTestHost.StartAsync();
        await host.SeedAsync(async db =>
        {
            var library = Seed.Library(db, "Mixed", host.Directory.Combine("books", "mixed"));
            var comic = Seed.Book(db, library, "The Heist", 1);
            comic.Files.First().MediaType = "application/vnd.comicbook+zip";
            comic.NumberOfPages = 24;
            comic.ReadingProgression = "rtl";
            comic.Series = new Series { Name = "Capers" };
            comic.SeriesPosition = 4m;
            comic.Groups.Add(new PublicationGroup { Name = "The Long Arc", Kind = "storyArc", Position = 2m });
            comic.Groups.Add(new PublicationGroup { Name = "Heroes", Kind = "collection" });
            comic.Accessibility = new PublicationAccessibility { AccessModes = ["visual"], AccessModesSufficient = ["visual"] };
            comic.Tags.Add(new Tag { Name = "Adventure", Scheme = "https://example.com/genres", Code = "ADV" });
            for (var i = 0; i < Roles.Length; i++)
            {
                comic.Contributors.Add(new PublicationContributor { Contributor = new Contributor { Name = $"Person {i}", SortAs = $"{i}, Person" }, Role = Roles[i], Position = i });
            }

            await db.SaveChangesAsync();

            var audiobook = Seed.Book(db, library, "The Long Listen", 2);
            var first = audiobook.Files.First();
            first.MediaType = "audio/mpeg";
            first.RelativePath = "listen/02.mp3";
            first.Position = 1;
            File.Move(Path.Combine(library.RootPath, "book-00002.epub"), Directory.CreateDirectory(Path.Combine(library.RootPath, "listen")).FullName + "/02.mp3");
            await File.WriteAllBytesAsync(Path.Combine(library.RootPath, "listen", "01.mp3"), new byte[500], TestContext.Current.CancellationToken);
            audiobook.Files.Add(new LibraryFile
            {
                Library = library,
                RelativePath = "listen/01.mp3",
                MediaType = "audio/mpeg",
                Length = 500,
                LastModified = Seed.Time,
                Position = 0,
            });
            audiobook.Duration = 3723.5;
            audiobook.Contributors.Add(new PublicationContributor { Contributor = new Contributor { Name = "Ned Narrator" }, Role = "narrator", Position = 0 });
            audiobook.Accessibility = new PublicationAccessibility { AccessModes = ["auditory"], AccessModesSufficient = ["auditory"] };

            await db.SaveChangesAsync();

            var accessible = Seed.Book(db, library, "Accessible Book", 3);
            accessible.Accessibility = new PublicationAccessibility
            {
                ConformsTo = ["https://www.w3.org/TR/epub-a11y-11#wcag-2.1-aa"],
                AccessModes = ["textual", "visual"],
                AccessModesSufficient = ["textual", "textual,visual"],
                Features = ["structuralNavigation"],
                Hazards = ["none"],
                Summary = "Fully accessible.",
                CertifiedBy = "Certifier",
                Credential = "Gold",
                Report = "https://example.com/report",
            };
        });
    }

    public async ValueTask DisposeAsync() => await host.DisposeAsync();

    [Theory]
    [InlineData("comic", "/opds/v2/publications/1")]
    [InlineData("audiobook", "/opds/v2/publications/2")]
    [InlineData("accessible", "/opds/v2/publications/3")]
    public async Task Publication_matches_snapshot(string name, string path)
    {
        using var response = await host.Client.GetAsync(new Uri(path, UriKind.Relative), TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        await Snapshot.MatchJsonAsync(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken), name);
    }

    [Fact]
    public async Task Audiobook_uses_the_audiobook_type_and_orders_its_tracks()
    {
        var body = await host.Client.GetStringAsync(new Uri("/opds/v2/publications/2", UriKind.Relative), TestContext.Current.CancellationToken);
        using var document = JsonDocument.Parse(body);
        var metadata = document.RootElement.GetProperty("metadata");
        var acquisitions = document.RootElement.GetProperty("links").EnumerateArray()
            .Where(l => l.GetProperty("rel").ToString().Contains("acquisition", StringComparison.Ordinal))
            .Select(l => l.GetProperty("href").GetString())
            .ToList();

        Assert.Equal("http://schema.org/Audiobook", metadata.GetProperty("@type").GetString());
        Assert.Equal(3723.5, metadata.GetProperty("duration").GetDouble());
        Assert.Equal(2, acquisitions.Count);
        Assert.EndsWith("/files/3", acquisitions[0], StringComparison.Ordinal);
        Assert.EndsWith("/files/2", acquisitions[1], StringComparison.Ordinal);
    }
}
