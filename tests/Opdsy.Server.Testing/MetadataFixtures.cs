namespace Opdsy.Server.Testing;

public static class MetadataFixtures
{
    public const string HobbitIsbn13 = "9780261103344";
    public const string HobbitIsbn10 = "0261103342";
    public const string HobbitAsin = "B0099SNOW8";

    public const string OpenLibraryEdition = """
        {
          "key": "/books/OL7353617M",
          "title": "The Hobbit",
          "subtitle": "or There and Back Again",
          "publishers": ["HarperCollins"],
          "publish_date": "1995",
          "languages": [{ "key": "/languages/eng" }],
          "series": ["Middle-earth #0"],
          "isbn_13": ["9780261103344"],
          "isbn_10": ["0261103342"],
          "number_of_pages": 310,
          "covers": [8406786],
          "works": [{ "key": "/works/OL262758W" }],
          "authors": [{ "key": "/authors/OL26320A" }]
        }
        """;

    public const string OpenLibraryWork = """
        {
          "key": "/works/OL262758W",
          "title": "The Hobbit",
          "description": { "type": "/type/text", "value": "Bilbo Baggins is swept into a quest." },
          "subjects": ["Fantasy", "Dragons", "Fantasy"],
          "authors": [{ "author": { "key": "/authors/OL26320A" } }]
        }
        """;

    public const string OpenLibraryAuthor = """
        {
          "key": "/authors/OL26320A",
          "name": "J.R.R. Tolkien",
          "bio": { "type": "/type/text", "value": "John Ronald Reuel Tolkien was an English writer and philologist." },
          "photos": [6155606, -1]
        }
        """;

    public const string OpenLibrarySearch = """
        {
          "numFound": 2,
          "docs": [
            {
              "key": "/works/OL262758W",
              "title": "The Hobbit",
              "author_name": ["J.R.R. Tolkien"],
              "first_publish_year": 1937,
              "isbn": ["9780261103344", "0261103342"],
              "publisher": ["Allen & Unwin"],
              "language": ["eng"],
              "cover_i": 8406786,
              "subject": ["Fantasy"],
              "ratings_average": 4.256,
              "ratings_count": 812
            },
            {
              "key": "/works/OL1W",
              "title": "The Hobbit Companion",
              "author_name": ["Someone Else"],
              "first_publish_year": 2001
            }
          ]
        }
        """;

    public const string OpenLibraryAuthorSearch = """
        { "numFound": 1, "docs": [{ "key": "OL26320A", "name": "J. R. R. Tolkien" }] }
        """;

    public const string GoogleBooksVolumes = """
        {
          "kind": "books#volumes",
          "totalItems": 1,
          "items": [
            {
              "id": "pD6arNyKyi8C",
              "volumeInfo": {
                "title": "The Hobbit",
                "authors": ["J. R. R. Tolkien"],
                "publisher": "HarperCollins UK",
                "publishedDate": "2012-02-15",
                "description": "<p>A great modern classic.</p><script>alert(1)</script>",
                "industryIdentifiers": [
                  { "type": "ISBN_10", "identifier": "0261103342" },
                  { "type": "ISBN_13", "identifier": "9780261103344" }
                ],
                "pageCount": 320,
                "averageRating": 4.5,
                "ratingsCount": 1203,
                "categories": ["Fiction / Fantasy / Epic"],
                "imageLinks": { "thumbnail": "http://books.google.com/books/content?id=pD6arNyKyi8C&printsec=frontcover&img=1&zoom=1&edge=curl" },
                "language": "en",
                "infoLink": "https://books.google.com/books?id=pD6arNyKyi8C"
              }
            }
          ]
        }
        """;

    public const string AppleBooksLookup = """
        {
          "resultCount": 1,
          "results": [
            {
              "wrapperType": "ebook",
              "kind": "ebook",
              "trackId": 471295345,
              "trackName": "The Hobbit",
              "artistName": "J. R. R. Tolkien",
              "description": "Bilbo Baggins enjoys a quiet life.",
              "releaseDate": "2012-09-18T07:00:00Z",
              "genres": ["Fantasy", "Books"],
              "artworkUrl100": "https://is1-ssl.mzstatic.com/image/thumb/Publication/100x100bb.jpg",
              "averageUserRating": 4.5,
              "userRatingCount": 96,
              "trackViewUrl": "https://books.apple.com/gb/book/the-hobbit/id471295345"
            }
          ]
        }
        """;

    public const string AppleAudiobookSearch = """
        {
          "resultCount": 1,
          "results": [
            {
              "wrapperType": "audiobook",
              "collectionId": 1234567,
              "collectionName": "The Hobbit (Unabridged)",
              "averageUserRating": 9,
              "artistName": "J.R.R. Tolkien",
              "primaryGenreName": "Sci-Fi & Fantasy",
              "releaseDate": "2012-09-18T07:00:00Z",
              "artworkUrl100": "https://is1-ssl.mzstatic.com/image/thumb/Music/100x100bb.jpg",
              "collectionViewUrl": "https://books.apple.com/gb/audiobook/id1234567"
            }
          ]
        }
        """;

    public const string AudnexusBook = """
        {
          "asin": "B0099SNOW8",
          "title": "The Hobbit",
          "subtitle": "Unabridged",
          "authors": [{ "asin": "B000AQ0842", "name": "J.R.R. Tolkien" }],
          "narrators": [{ "name": "Andy Serkis" }],
          "summary": "<p>Bilbo Baggins is a hobbit.</p>",
          "publisherName": "HarperCollins",
          "releaseDate": "2020-09-17T00:00:00.000Z",
          "language": "english",
          "seriesPrimary": { "asin": "B07Q8", "name": "Middle-earth", "position": "1" },
          "genres": [{ "asin": "1", "name": "Fantasy", "type": "genre" }, { "asin": "2", "name": "Classics", "type": "tag" }],
          "isbn": "9780261103344",
          "image": "https://m.media-amazon.com/images/I/hobbit.jpg"
        }
        """;

    public const string AudnexusAuthorSearch = """
        [{ "asin": "B000AQ0842", "name": "J.R.R. Tolkien" }]
        """;

    public const string AudnexusAuthor = """
        {
          "asin": "B000AQ0842",
          "name": "J.R.R. Tolkien",
          "description": "Tolkien was a professor at Oxford.",
          "image": "https://m.media-amazon.com/images/I/tolkien.jpg"
        }
        """;

    public const string ComicVineVolumes = """
        {
          "status_code": 1,
          "error": "OK",
          "results": [{ "id": 42721, "name": "Saga", "start_year": "2012", "publisher": { "id": 1, "name": "Image" } }]
        }
        """;

    public const string ComicVineIssues = """
        {
          "status_code": 1,
          "error": "OK",
          "results": [
            {
              "id": 338640,
              "name": "Chapter One",
              "issue_number": "1",
              "volume": { "id": 42721, "name": "Saga" },
              "cover_date": "2012-03-01",
              "description": "<p>The start of an epic.</p>",
              "image": { "original_url": "https://comicvine.gamespot.com/a/uploads/original/saga1.jpg" },
              "site_detail_url": "https://comicvine.gamespot.com/saga-1/4000-338640/"
            }
          ]
        }
        """;

    public const string ComicVineIssueDetail = """
        {
          "status_code": 1,
          "error": "OK",
          "results": { "person_credits": [{ "name": "Brian K. Vaughan", "role": "writer" }, { "name": "Fiona Staples", "role": "artist, cover" }] }
        }
        """;

    public const string ComicVineInvalidKey = """
        { "status_code": 100, "error": "Invalid API Key", "results": [] }
        """;

    public const string HardcoverEdition = """
        {
          "data": {
            "editions": [
              {
                "id": 30405274,
                "title": "The Hobbit",
                "subtitle": null,
                "isbn_13": "9780261103344",
                "isbn_10": "0261103342",
                "release_date": "1995-04-10",
                "pages": 310,
                "publisher": { "name": "HarperCollins" },
                "image": { "url": "https://assets.hardcover.app/editions/hobbit.jpg" },
                "book": {
                  "id": 377938,
                  "title": "The Hobbit",
                  "description": "A reluctant hobbit goes on an adventure.",
                  "slug": "the-hobbit",
                  "release_year": 1937,
                  "rating": 4.31,
                  "ratings_count": 2741,
                  "contributions": [{ "author": { "name": "J.R.R. Tolkien" } }],
                  "book_series": [{ "position": 0, "series": { "name": "Middle-earth" } }]
                }
              }
            ]
          }
        }
        """;

    public const string HardcoverSearch = """
        {
          "data": {
            "search": {
              "results": {
                "found": 1,
                "hits": [
                  {
                    "document": {
                      "id": "377938",
                      "title": "The Hobbit",
                      "author_names": ["J.R.R. Tolkien"],
                      "release_year": 1937,
                      "isbns": ["9780261103344", "0261103342"],
                      "series_names": ["Middle-earth"],
                      "genres": ["Fantasy", "Classics"],
                      "rating": 4.3,
                      "ratings_count": 2741.0,
                      "slug": "the-hobbit",
                      "image": { "url": "https://assets.hardcover.app/books/hobbit.jpg" }
                    }
                  }
                ]
              }
            }
          }
        }
        """;

    public const string HardcoverUnauthorised = """
        { "errors": [{ "message": "Unable to verify JWT token", "extensions": { "code": "invalid-jwt" } }] }
        """;
}
