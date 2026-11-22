using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Opdsy.Server.Data.Entities;
using Opdsy.Server.Library.Configuration;
using Opdsy.Server.Library.Scanning;

namespace Opdsy.Server.Library.Tests;

public sealed class LibraryOptionsTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public void Defaults_are_valid_and_resolve_a_single_books_library()
    {
        var options = new LibraryOptions { BooksDirectory = "/srv/books" };

        Assert.True(new LibraryOptionsValidator().Validate(null, options).Succeeded);
        var library = Assert.Single(options.ResolveLibraries());
        Assert.Equal(LibraryOptions.DefaultLibraryName, library.Name);
        Assert.Equal(Path.GetFullPath("/srv/books"), library.RootPath);
        Assert.Equal(TimeSpan.FromHours(6), options.Scanning.ReconciliationInterval);
        Assert.Equal(TimeSpan.FromDays(7), options.Scanning.MissingGracePeriod);
        Assert.True(options.Scanning.WatcherEnabled);
    }

    [Fact]
    public void Relative_library_paths_resolve_under_books_directory()
    {
        var options = new LibraryOptions { BooksDirectory = "/srv/books" };
        options.Libraries.Add(new LibraryDefinition { Name = "Fiction", Path = "fiction" });
        options.Libraries.Add(new LibraryDefinition { Name = "Extra", Path = "/mnt/extra" });

        var resolved = options.ResolveLibraries();

        Assert.Equal(Path.GetFullPath("/srv/books/fiction"), resolved[0].RootPath);
        Assert.Equal(Path.GetFullPath("/mnt/extra"), resolved[1].RootPath);
    }

    [Fact]
    public void Library_kind_limits_imports_unless_include_patterns_are_set()
    {
        var options = new LibraryOptions { BooksDirectory = "/srv/books" };
        options.Libraries.Add(new LibraryDefinition { Name = "Audio", Path = "audio", Kind = LibraryKind.Audiobooks });
        options.Libraries.Add(new LibraryDefinition { Name = "Comics", Path = "comics", Kind = LibraryKind.Comics, Include = ["**/*.cbz"] });
        options.Libraries.Add(new LibraryDefinition { Name = "Mixed", Path = "mixed" });

        var resolved = options.ResolveLibraries();

        Assert.Equal(LibraryKind.Audiobooks, resolved[0].Kind);
        Assert.Contains("**/*.m4b", resolved[0].Include);
        Assert.DoesNotContain("**/*.epub", resolved[0].Include);
        Assert.Equal(["**/*.cbz"], resolved[1].Include);
        Assert.Empty(resolved[2].Include);
    }

    [Fact]
    public void Invalid_settings_produce_clear_failures()
    {
        var options = new LibraryOptions { BooksDirectory = "/srv/books" };
        options.Scanning.BatchSize = 0;
        options.Scanning.ReconciliationInterval = TimeSpan.Zero;
        options.Scanning.ThrottleDelay = TimeSpan.FromSeconds(-1);
        options.Cache.SizeLimitMegabytes = 0;
        options.Pages.CacheSizeLimitMegabytes = 0;
        options.Pages.PdfDpi = 10;
        options.Pages.PdfMaxWidth = 10;
        options.Formats.MaxPageMegabytes = 0;
        options.Libraries.Add(new LibraryDefinition { Name = "", Path = "a" });
        options.Libraries.Add(new LibraryDefinition { Name = "Dup", Path = "b", Include = ["../escape/**"] });
        options.Libraries.Add(new LibraryDefinition { Name = "dup", Path = "b/inner", Exclude = ["/abs"] });
        options.Libraries.Add(new LibraryDefinition { Name = "Managed", Path = "m", Mode = OrganisationMode.Managed, Template = "{author}/{title}", FallbackTemplates = ["{author}"] });
        options.Libraries.Add(new LibraryDefinition { Name = "Plain", Path = "p", FallbackTemplates = ["{title}"] });

        var result = new LibraryOptionsValidator().Validate(null, options);

        Assert.True(result.Failed);
        foreach (var expected in new[] { "BatchSize", "ReconciliationInterval", "must not be negative", "SizeLimitMegabytes", "needs a Name", "invalid glob", "must be unique", "must not be the same as, or inside", "CacheSizeLimitMegabytes", "PdfDpi", "PdfMaxWidth", "MaxPageMegabytes", "fallback template 1 is not valid", "FallbackTemplates, which apply only in Managed mode" })
        {
            Assert.Contains(expected, result.FailureMessage, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void Missing_books_directory_fails()
    {
        var result = new LibraryOptionsValidator().Validate(null, new LibraryOptions { BooksDirectory = " " });

        Assert.Contains("Opdsy:BooksDirectory is required.", result.FailureMessage, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Catalogue_synchronises_configured_libraries_and_retires_removed_ones()
    {
        await using var harness = await LibraryHarness.CreateAsync(s =>
        {
            s["Opdsy:Libraries:0:Name"] = "Fiction";
            s["Opdsy:Libraries:0:Path"] = "fiction";
            s["Opdsy:Libraries:1:Name"] = "Comics";
            s["Opdsy:Libraries:1:Path"] = "comics";
            s["Opdsy:Libraries:1:Exclude:0"] = "tmp/**";
        });
        var catalogue = harness.Services.GetRequiredService<LibraryCatalogue>();

        var ids = await catalogue.SynchroniseAsync(Ct);
        var again = await catalogue.SynchroniseAsync(Ct);
        var libraries = await harness.QueryAsync(db => db.Libraries.AsNoTracking().OrderBy(l => l.Id).ToListAsync(Ct));

        Assert.Equal(2, ids.Count);
        Assert.Equal(ids, again);
        Assert.Equal(["Fiction", "Comics"], libraries.Select(l => l.Name));
        Assert.Equal(["tmp/**"], libraries[1].ExcludePatterns);
        Assert.Equal(Path.Combine(harness.Books, "comics"), catalogue.RootPathOf(ids[1]));
        Assert.Null(catalogue.RootPathOf(999));

        await harness.QueryAsync(async db =>
        {
            db.Libraries.Add(new Data.Entities.Library { Name = "Retired", RootPath = "/nowhere" });
            return await db.SaveChangesAsync(Ct);
        });
        await catalogue.SynchroniseAsync(Ct);
        var retired = await harness.QueryAsync(db => db.Libraries.AsNoTracking().SingleAsync(l => l.Name == "Retired", Ct));

        Assert.True(retired.IsOffline);
        Assert.DoesNotContain(retired.Id, catalogue.ConfiguredLibraryIds);
    }
}
