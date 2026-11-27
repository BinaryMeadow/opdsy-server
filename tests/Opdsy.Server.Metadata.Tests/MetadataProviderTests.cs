using System.Net;
using Opdsy.Server.Metadata.Online;
using Opdsy.Server.Metadata.Online.Providers;
using Opdsy.Server.Testing;

namespace Opdsy.Server.Metadata.Tests;

public sealed class MetadataProviderTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Open_library_isbn_lookup_follows_edition_work_and_author()
    {
        using var harness = new MetadataHarness();
        harness.Handler
            .OnJson($"/isbn/{MetadataFixtures.HobbitIsbn13}.json", MetadataFixtures.OpenLibraryEdition)
            .OnJson("/works/OL262758W.json", MetadataFixtures.OpenLibraryWork)
            .OnJson("/authors/OL26320A.json", MetadataFixtures.OpenLibraryAuthor);
        var provider = new OpenLibraryProvider();

        var results = await provider.SearchAsync(new MetadataQuery { Isbn = MetadataFixtures.HobbitIsbn13 }, harness.Context(provider.Info.Id), Ct);

        var hobbit = Assert.Single(results);
        Assert.Equal("OL7353617M", hobbit.CandidateId);
        Assert.Equal("The Hobbit", hobbit.Title);
        Assert.Equal("or There and Back Again", hobbit.Subtitle);
        Assert.Equal(["J.R.R. Tolkien"], hobbit.Authors);
        Assert.Equal("HarperCollins", hobbit.Publisher);
        Assert.Equal(1995, hobbit.Published?.Year);
        Assert.Equal("en", hobbit.Language);
        Assert.Equal("Middle-earth", hobbit.Series);
        Assert.Equal(0m, hobbit.SeriesPosition);
        Assert.Equal(["Fantasy", "Dragons"], hobbit.Tags);
        Assert.Equal(MetadataFixtures.HobbitIsbn13, hobbit.Isbn13);
        Assert.Equal(310, hobbit.PageCount);
        Assert.Contains("Bilbo", hobbit.Description, StringComparison.Ordinal);
        Assert.Equal("https://covers.openlibrary.org/b/id/8406786-L.jpg?default=false", hobbit.CoverUrl?.AbsoluteUri);
        Assert.True(hobbit.MatchedByIdentifier);
        Assert.Empty(harness.Handler.Unmatched);
    }

    [Fact]
    public async Task Open_library_reads_the_series_linked_from_the_work()
    {
        using var harness = new MetadataHarness();
        harness.Handler
            .OnJson("/isbn/9780230704169.json", """{ "key": "/books/OL28240573M", "title": "Blood of the Mantis", "subtitle": "Shadows of the Apt - Book Three", "works": [{ "key": "/works/OL15026872W" }] }""")
            .OnJson("/works/OL15026872W.json", """{ "key": "/works/OL15026872W", "series": [{ "series": { "key": "/series/OL337242L" } }] }""")
            .OnJson("/series/OL337242L.json", """{ "name": "Shadows of the Apt" }""");
        var provider = new OpenLibraryProvider();

        var results = await provider.SearchAsync(new MetadataQuery { Isbn = "9780230704169" }, harness.Context(provider.Info.Id), Ct);

        var mantis = Assert.Single(results);
        Assert.Equal("Shadows of the Apt", mantis.Series);
        Assert.Equal(3m, mantis.SeriesPosition);
    }

    [Fact]
    public async Task Open_library_links_to_the_work_when_the_edition_has_no_key()
    {
        using var harness = new MetadataHarness();
        harness.Handler
            .OnJson("/isbn/9780230704169.json", """{ "title": "Blood of the Mantis", "works": [{ "key": "/works/OL15026872W" }] }""")
            .OnJson("/works/OL15026872W.json", """{ "key": "/works/OL15026872W" }""");
        var provider = new OpenLibraryProvider();

        var results = await provider.SearchAsync(new MetadataQuery { Isbn = "9780230704169" }, harness.Context(provider.Info.Id), Ct);

        Assert.Equal(new Uri("https://openlibrary.org/works/OL15026872W"), Assert.Single(results).SourceUrl);
    }

    [Fact]
    public async Task Open_library_falls_back_to_title_search()
    {
        using var harness = new MetadataHarness();
        harness.Handler
            .OnJson("/search.json?title=The%20Hobbit&author=J.R.R.%20Tolkien", MetadataFixtures.OpenLibrarySearch)
            .OnJson("/works/OL262758W.json", MetadataFixtures.OpenLibraryWork)
            .OnJson("/works/OL1W.json", "{}", HttpStatusCode.NotFound);
        var provider = new OpenLibraryProvider();

        var results = await provider.SearchAsync(new MetadataQuery { Title = "The Hobbit", Authors = ["J.R.R. Tolkien"], Isbn = "9780000000002" }, harness.Context(provider.Info.Id), Ct);

        Assert.Equal(2, results.Count);
        Assert.Equal("OL262758W", results[0].CandidateId);
        Assert.Equal(1937, results[0].Published?.Year);
        Assert.Equal(MetadataFixtures.HobbitIsbn13, results[0].Isbn13);
        Assert.Contains("Bilbo", results[0].Description, StringComparison.Ordinal);
        Assert.Equal(new BookRating(4.26, 812, "Open Library"), results[0].Rating);
        Assert.Null(results[1].Rating);
        Assert.Contains("ratings_average", harness.Handler.Requests.Last(r => r.AbsolutePath == "/search.json").Query, StringComparison.Ordinal);
        Assert.Equal(1, harness.Handler.Count("/isbn/9780000000002.json"));
    }

    [Fact]
    public async Task Open_library_searches_by_title_alone_when_the_author_search_finds_other_titles()
    {
        using var harness = new MetadataHarness();
        harness.Handler
            .OnJson("title=Lord%20of%20the%20Fleas&author=Dav%20Pilkey", """{ "docs": [{ "key": "/works/OL9W", "title": "Dog Man Series 1-6 Books Collection Set", "author_name": ["Dav Pilkey"] }] }""")
            .OnJson("title=Lord%20of%20the%20Fleas&limit", """{ "docs": [{ "key": "/works/OL5W", "title": "Lord of the Fleas" }] }""")
            .OnJson("/works/", "{}", HttpStatusCode.NotFound);
        var provider = new OpenLibraryProvider();

        var results = await provider.SearchAsync(new MetadataQuery { Title = "Lord of the Fleas", Authors = ["Dav Pilkey"] }, harness.Context(provider.Info.Id), Ct);

        Assert.Equal(["OL5W", "OL9W"], results.Select(r => r.CandidateId));
    }

    [Fact]
    public async Task Open_library_keeps_to_the_author_search_when_it_finds_the_title()
    {
        using var harness = new MetadataHarness();
        harness.Handler
            .OnJson("&author=", """{ "docs": [{ "key": "/works/OL5W", "title": "Lord of the Fleas", "author_name": ["Dav Pilkey"] }] }""")
            .OnJson("/works/", "{}", HttpStatusCode.NotFound);
        var provider = new OpenLibraryProvider();

        var results = await provider.SearchAsync(new MetadataQuery { Title = "Lord of the Fleas", Authors = ["Dav Pilkey"] }, harness.Context(provider.Info.Id), Ct);

        Assert.Equal("OL5W", Assert.Single(results).CandidateId);
        Assert.Equal(0, harness.Handler.Count("Fleas&limit"));
    }

    [Fact]
    public async Task Open_library_author_has_bio_and_photo()
    {
        using var harness = new MetadataHarness();
        harness.Handler
            .OnJson("/search/authors.json", MetadataFixtures.OpenLibraryAuthorSearch)
            .OnJson("/authors/OL26320A.json", MetadataFixtures.OpenLibraryAuthor);
        var provider = new OpenLibraryProvider();

        var author = await provider.FindAuthorAsync("J.R.R. Tolkien", harness.Context(provider.Info.Id), Ct);

        Assert.NotNull(author);
        Assert.Equal("OL26320A", author.AuthorId);
        Assert.Contains("philologist", author.Biography, StringComparison.Ordinal);
        Assert.Equal("https://covers.openlibrary.org/a/id/6155606-L.jpg?default=false", author.PhotoUrl?.AbsoluteUri);
    }

    [Fact]
    public async Task Google_books_parses_volumes_and_sanitises_description()
    {
        using var harness = new MetadataHarness();
        harness.Handler.OnJson("www.googleapis.com/books/v1/volumes?q=isbn%3A9780261103344", MetadataFixtures.GoogleBooksVolumes);
        var provider = new GoogleBooksProvider();

        var results = await provider.SearchAsync(new MetadataQuery { Isbn = MetadataFixtures.HobbitIsbn13 }, harness.Context(provider.Info.Id, "secret-key"), Ct);

        var book = Assert.Single(results);
        Assert.Equal("pD6arNyKyi8C", book.CandidateId);
        Assert.Equal(["J. R. R. Tolkien"], book.Authors);
        Assert.Equal(new DateOnly(2012, 2, 15), book.Published);
        Assert.Equal(MetadataFixtures.HobbitIsbn13, book.Isbn13);
        Assert.Equal(MetadataFixtures.HobbitIsbn10, book.Isbn10);
        Assert.Equal(["Fiction", "Fantasy", "Epic"], book.Tags);
        Assert.Equal(new BookRating(4.5, 1203, "Google Books"), book.Rating);
        Assert.DoesNotContain("<script", book.Description, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(Uri.UriSchemeHttps, book.CoverUrl?.Scheme);
        Assert.DoesNotContain("edge=curl", book.CoverUrl?.AbsoluteUri, StringComparison.Ordinal);
        Assert.True(book.MatchedByIdentifier);
        Assert.Contains("key=secret-key", harness.Handler.Requests.Single().AbsoluteUri, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Google_books_cache_key_excludes_the_api_key()
    {
        using var harness = new MetadataHarness();
        harness.Handler.OnJson("www.googleapis.com", MetadataFixtures.GoogleBooksVolumes);
        var provider = new GoogleBooksProvider();
        var query = new MetadataQuery { Isbn = MetadataFixtures.HobbitIsbn13 };

        await provider.SearchAsync(query, harness.Context(provider.Info.Id, "first"), Ct);
        await provider.SearchAsync(query, harness.Context(provider.Info.Id, "second"), Ct);

        Assert.Single(harness.Handler.Requests);
    }

    [Fact]
    public async Task Apple_books_parses_ebooks_and_audiobooks()
    {
        using var harness = new MetadataHarness();
        harness.Handler
            .OnJson("/lookup?isbn=", MetadataFixtures.AppleBooksLookup)
            .OnJson("media=audiobook", MetadataFixtures.AppleAudiobookSearch);
        var provider = new AppleBooksProvider();
        var context = harness.Context(provider.Info.Id);

        var ebook = Assert.Single(await provider.SearchAsync(new MetadataQuery { Isbn = MetadataFixtures.HobbitIsbn13 }, context, Ct));
        var audio = Assert.Single(await provider.SearchAsync(new MetadataQuery { Title = "The Hobbit", MediaKind = MediaKinds.Audiobook }, context, Ct));

        Assert.Equal("471295345", ebook.CandidateId);
        Assert.Equal(["Fantasy"], ebook.Tags);
        Assert.Contains("600x600bb", ebook.CoverUrl?.AbsoluteUri, StringComparison.Ordinal);
        Assert.True(ebook.MatchedByIdentifier);
        Assert.Equal("1234567", audio.CandidateId);
        Assert.Equal(MediaKinds.Audiobook, audio.MediaKind);
        Assert.Equal(["Sci-Fi & Fantasy"], audio.Tags);
        Assert.Equal(new BookRating(4.5, 96, "Apple Books"), ebook.Rating);
        Assert.Null(audio.Rating);
    }

    [Fact]
    public async Task Apple_books_strips_retail_decorations_from_titles_and_keeps_the_series()
    {
        using var harness = new MetadataHarness();
        harness.Handler.OnJson("media=ebook", """{ "results": [{ "wrapperType": "ebook", "trackId": 1, "trackName": "Dog Man: Lord of the Fleas: A Graphic Novel (Dog Man #5): From the Creator of Captain Underpants", "artistName": "Dav Pilkey" }] }""");
        var provider = new AppleBooksProvider();
        var query = new MetadataQuery { Title = "Dog Man: Lord of the Fleas", Authors = ["Dav Pilkey"] };

        var book = Assert.Single(await provider.SearchAsync(query, harness.Context(provider.Info.Id), Ct));

        Assert.Equal("Dog Man: Lord of the Fleas", book.Title);
        Assert.Equal("Dog Man", book.Series);
        Assert.Equal(5m, book.SeriesPosition);
        Assert.True(CandidateScorer.Score(query, book).Score >= 0.95);
    }

    [Fact]
    public async Task Apple_books_leaves_audiobooks_out_of_ebook_matches()
    {
        using var harness = new MetadataHarness();
        harness.Handler.OnJson("media=ebook", """{ "results": [{ "wrapperType": "audiobook", "collectionId": 2, "collectionName": "The Hobbit (Unabridged)", "artistName": "J. R. R. Tolkien" }, { "wrapperType": "ebook", "trackId": 1, "trackName": "The Hobbit", "artistName": "J. R. R. Tolkien" }] }""");
        var provider = new AppleBooksProvider();
        var query = new MetadataQuery { Title = "The Hobbit", Authors = ["J. R. R. Tolkien"] };

        var book = Assert.Single(await provider.SearchAsync(query, harness.Context(provider.Info.Id), Ct));

        Assert.Equal("1", book.CandidateId);
        Assert.Equal(MediaKinds.Book, book.MediaKind);
    }

    [Fact]
    public async Task Google_books_strips_retail_decorations_and_takes_the_series_from_the_title()
    {
        using var harness = new MetadataHarness();
        harness.Handler.OnJson("www.googleapis.com", """{ "items": [{ "id": "g1", "volumeInfo": { "title": "Dog Man: Lord of the Fleas: A Graphic Novel (Dog Man #5): From the Creator of Captain Underpants", "subtitle": "Lord of the Fleas", "authors": ["Dav Pilkey"] } }] }""");
        var provider = new GoogleBooksProvider();

        var book = Assert.Single(await provider.SearchAsync(new MetadataQuery { Title = "Dog Man: Lord of the Fleas", Authors = ["Dav Pilkey"] }, harness.Context(provider.Info.Id), Ct));

        Assert.Equal("Dog Man: Lord of the Fleas", book.Title);
        Assert.Null(book.Subtitle);
        Assert.Equal("Dog Man", book.Series);
        Assert.Equal(5m, book.SeriesPosition);
    }

    [Fact]
    public async Task Hardcover_search_uses_the_featured_series_position_and_drops_promotional_subtitles()
    {
        using var harness = new MetadataHarness();
        harness.Handler.OnBody("search", """{ "data": { "search": { "results": { "hits": [{ "document": { "id": "429206", "title": "Dog Man: Lord of the Fleas", "subtitle": "Lord of the Fleas: from the Creator of Captain Underpants", "author_names": ["Dav Pilkey"], "series_names": ["Dog Man"], "featured_series": { "position": 5.0, "series": { "name": "Dog Man" } } } }] } } } }""");
        var provider = new HardcoverProvider();

        var book = Assert.Single(await provider.SearchAsync(new MetadataQuery { Title = "Dog Man: Lord of the Fleas", Authors = ["Dav Pilkey"] }, harness.Context(provider.Info.Id, "hc-token"), Ct));

        Assert.Equal("Dog Man", book.Series);
        Assert.Equal("5", book.SeriesPosition?.ToString(System.Globalization.CultureInfo.InvariantCulture));
        Assert.Null(book.Subtitle);
    }

    [Fact]
    public async Task Hardcover_searches_by_title_alone_when_the_author_search_finds_other_titles()
    {
        using var harness = new MetadataHarness();
        harness.Handler
            .OnBody("\"q\":\"The Hobbit Tolkien\"", """{ "data": { "search": { "results": { "hits": [{ "document": { "id": "1", "title": "The Art of The Hobbit by J.R.R. Tolkien", "author_names": ["Wayne G. Hammond"] } }] } } } }""")
            .OnBody("\"q\":\"The Hobbit\"", """{ "data": { "search": { "results": { "hits": [{ "document": { "id": "2", "title": "The Hobbit", "author_names": ["J.R.R. Tolkien"] } }] } } } }""");
        var provider = new HardcoverProvider();

        var results = await provider.SearchAsync(new MetadataQuery { Title = "The Hobbit", Authors = ["Tolkien"] }, harness.Context(provider.Info.Id, "hc-token"), Ct);

        Assert.Equal(["2", "1"], results.Select(r => r.CandidateId));
    }

    [Fact]
    public async Task Audnexus_parses_book_by_asin_and_author()
    {
        using var harness = new MetadataHarness();
        harness.Handler
            .OnJson($"/books/{MetadataFixtures.HobbitAsin}", MetadataFixtures.AudnexusBook)
            .OnJson("/authors?name=", MetadataFixtures.AudnexusAuthorSearch)
            .OnJson("/authors/B000AQ0842", MetadataFixtures.AudnexusAuthor);
        var provider = new AudnexusProvider();
        var context = harness.Context(provider.Info.Id);

        var book = Assert.Single(await provider.SearchAsync(new MetadataQuery { Asin = MetadataFixtures.HobbitAsin, MediaKind = MediaKinds.Audiobook }, context, Ct));
        var none = await provider.SearchAsync(new MetadataQuery { Title = "The Hobbit" }, context, Ct);
        var author = await provider.FindAuthorAsync("J. R. R. Tolkien", context, Ct);

        Assert.Equal(MetadataFixtures.HobbitAsin, book.Asin);
        Assert.Equal(["Andy Serkis"], book.Narrators);
        Assert.Equal("en", book.Language);
        Assert.Equal("Middle-earth", book.Series);
        Assert.Equal(1m, book.SeriesPosition);
        Assert.Equal(["Fantasy", "Classics"], book.Tags);
        Assert.Equal(new DateOnly(2020, 9, 17), book.Published);
        Assert.Equal("https://m.media-amazon.com/images/I/hobbit.jpg", book.CoverUrl?.AbsoluteUri);
        Assert.Empty(none);
        Assert.NotNull(author);
        Assert.Contains("Oxford", author.Biography, StringComparison.Ordinal);
        Assert.NotNull(author.PhotoUrl);
    }

    [Fact]
    public async Task Comicvine_finds_issue_by_series_and_number_with_writers()
    {
        using var harness = new MetadataHarness();
        harness.Handler
            .OnJson("/api/search/?resources=volume", MetadataFixtures.ComicVineVolumes)
            .OnJson("/api/issues/?filter=volume:42721,issue_number:1", MetadataFixtures.ComicVineIssues)
            .OnJson("/api/issue/4000-338640/", MetadataFixtures.ComicVineIssueDetail);
        var provider = new ComicVineProvider();

        var results = await provider.SearchAsync(new MetadataQuery { Series = "Saga", SeriesPosition = 1, MediaKind = MediaKinds.Comic }, harness.Context(provider.Info.Id, "cv-key"), Ct);

        var issue = Assert.Single(results);
        Assert.Equal("338640", issue.CandidateId);
        Assert.Equal("Chapter One", issue.Title);
        Assert.Equal("Saga", issue.Series);
        Assert.Equal(1m, issue.SeriesPosition);
        Assert.Equal("Image", issue.Publisher);
        Assert.Equal(["Brian K. Vaughan"], issue.Authors);
        Assert.Equal(MediaKinds.Comic, issue.MediaKind);
        Assert.All(harness.Handler.Requests, u => Assert.Contains("api_key=cv-key", u.Query, StringComparison.Ordinal));
    }

    [Fact]
    public async Task Comicvine_requires_a_key_and_reports_invalid_keys()
    {
        using var harness = new MetadataHarness();
        harness.Handler.OnJson("comicvine.gamespot.com", MetadataFixtures.ComicVineInvalidKey);
        var provider = new ComicVineProvider();
        var query = new MetadataQuery { Title = "Saga", MediaKind = MediaKinds.Comic };

        var missing = await Assert.ThrowsAsync<OnlineMetadataException>(() => provider.SearchAsync(query, harness.Context(provider.Info.Id), Ct));
        var invalid = await Assert.ThrowsAsync<OnlineMetadataException>(() => provider.SearchAsync(query, harness.Context(provider.Info.Id, "bad"), Ct));

        Assert.Equal(MetadataFailure.MissingApiKey, missing.Failure);
        Assert.Equal(MetadataFailure.Unauthorised, invalid.Failure);
    }

    [Fact]
    public async Task Hardcover_parses_edition_and_search_with_bearer_token()
    {
        using var harness = new MetadataHarness();
        harness.Handler.OnBody("editions", MetadataFixtures.HardcoverEdition).OnBody("search", MetadataFixtures.HardcoverSearch);
        var provider = new HardcoverProvider();
        var context = harness.Context(provider.Info.Id, "Bearer hc-token");

        var edition = Assert.Single(await provider.SearchAsync(new MetadataQuery { Isbn = MetadataFixtures.HobbitIsbn13 }, context, Ct));
        var search = Assert.Single(await provider.SearchAsync(new MetadataQuery { Title = "The Hobbit", Authors = ["Tolkien"] }, context, Ct));

        Assert.Equal("377938", edition.CandidateId);
        Assert.Equal(["J.R.R. Tolkien"], edition.Authors);
        Assert.Equal("HarperCollins", edition.Publisher);
        Assert.Equal("Middle-earth", edition.Series);
        Assert.Equal(new DateOnly(1995, 4, 10), edition.Published);
        Assert.Equal("https://assets.hardcover.app/editions/hobbit.jpg", edition.CoverUrl?.AbsoluteUri);
        Assert.Equal("377938", search.CandidateId);
        Assert.Equal(MetadataFixtures.HobbitIsbn13, search.Isbn13);
        Assert.Equal(1937, search.Published?.Year);
        Assert.Equal(new BookRating(4.31, 2741, "Hardcover"), edition.Rating);
        Assert.Equal(new BookRating(4.3, 2741, "Hardcover"), search.Rating);
        Assert.All(harness.Handler.AuthorizationHeaders, h => Assert.Equal("Bearer hc-token", h));
        Assert.All(harness.Handler.Bodies, b => Assert.Contains("\"variables\"", b, StringComparison.Ordinal));
    }

    [Fact]
    public async Task Hardcover_reports_rejected_tokens()
    {
        using var harness = new MetadataHarness();
        harness.Handler.OnJson("api.hardcover.app", MetadataFixtures.HardcoverUnauthorised);
        var provider = new HardcoverProvider();

        var error = await Assert.ThrowsAsync<OnlineMetadataException>(() => provider.TestAsync(harness.Context(provider.Info.Id, "nope"), Ct));
        var missing = await Assert.ThrowsAsync<OnlineMetadataException>(() => provider.TestAsync(harness.Context(provider.Info.Id), Ct));

        Assert.Equal(MetadataFailure.Unauthorised, error.Failure);
        Assert.Equal(MetadataFailure.MissingApiKey, missing.Failure);
    }

    [Fact]
    public void Image_urls_from_other_hosts_are_dropped()
    {
        var info = new GoogleBooksProvider().Info;

        Assert.Null(ProviderValues.SafeImage("https://evil.example/cover.jpg", info));
        Assert.Null(ProviderValues.SafeImage("javascript:alert(1)", info));
        Assert.Equal("https://books.google.com/x.jpg", ProviderValues.SafeImage("http://books.google.com/x.jpg", info)?.AbsoluteUri);
    }

    [Fact]
    public void Registry_exposes_all_six_providers()
    {
        var registry = MetadataProviderRegistry.CreateDefault();

        Assert.Equal(MetadataProviderIds.All, registry.All.Select(p => p.Info.Id));
        Assert.All(registry.All, p => Assert.All(p.Info.ApiHosts, h => Assert.DoesNotContain("/", h, StringComparison.Ordinal)));
        Assert.Equal([MetadataProviderIds.OpenLibrary, MetadataProviderIds.Audnexus], registry.AuthorProviders.Select(p => p.Info.Id));
    }
}
