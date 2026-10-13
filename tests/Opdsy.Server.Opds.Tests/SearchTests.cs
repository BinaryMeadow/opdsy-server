using System.Net;
using System.Text.Json;
using Opdsy.Server.Data.Entities;
using Opdsy.Server.Opds.Feeds;
using static Opdsy.Server.Opds.Tests.PaginationTests;

namespace Opdsy.Server.Opds.Tests;

public sealed class SearchTests
{
    private static readonly string[] Titles =
    [
        "Café Society",
        "Война и мир",
        "ألف ليلة وليلة",
        "東京物語",
        "こころ",
        "채식주의자",
        "The Lantern Keeper",
        "Naïve Cartography",
    ];

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("cafe", "Café Society")]
    [InlineData("CAFÉ", "Café Society")]
    [InlineData("cafe\u0301", "Café Society")]
    [InlineData("naive", "Naïve Cartography")]
    [InlineData("война", "Война и мир")]
    [InlineData("ВОЙ", "Война и мир")]
    [InlineData("мир", "Война и мир")]
    [InlineData("ليلة", "ألف ليلة وليلة")]
    [InlineData("東京", "東京物語")]
    [InlineData("京物", "東京物語")]
    [InlineData("物語", "東京物語")]
    [InlineData("ころ", "こころ")]
    [InlineData("주의", "채식주의자")]
    [InlineData("lant kee", "The Lantern Keeper")]
    public async Task Finds_titles_across_scripts(string query, string expected)
    {
        await using var host = await StartAsync();

        using var feed = await GetAsync(host, "/opds/v2/search?query=" + Uri.EscapeDataString(query));

        Assert.Equal([expected], Publications(feed));
        Assert.Equal(1, Count(feed));
    }

    [Theory]
    [InlineData("大阪")]
    [InlineData("物京")]
    [InlineData("lantern society")]
    [InlineData("mira")]
    public async Task Does_not_match_unrelated_text(string query)
    {
        await using var host = await StartAsync();

        using var feed = await GetAsync(host, "/opds/v2/search?query=" + Uri.EscapeDataString(query));

        Assert.Empty(Publications(feed));
        Assert.Equal(0, Count(feed));
    }

    [Theory]
    [InlineData("\"")]
    [InlineData("\"\"\"")]
    [InlineData("\" OR \"")]
    [InlineData("keeper\" OR title:*")]
    [InlineData("NEAR(lantern keeper)")]
    [InlineData("lantern NOT keeper")]
    [InlineData("lantern OR society")]
    [InlineData("*")]
    [InlineData("^")]
    [InlineData("title:lantern")]
    [InlineData("{title}: lantern")]
    [InlineData("- lantern")]
    [InlineData(")(")]
    [InlineData("\u0301")]
    [InlineData("\0")]
    [InlineData("'; DROP TABLE Publications; --")]
    public async Task Hostile_input_is_treated_as_literal_text(string query)
    {
        await using var host = await StartAsync();

        using var response = await host.Client.GetAsync(new Uri("/opds/v2/search?query=" + Uri.EscapeDataString(query), UriKind.Relative), Token);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var feed = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Token));
        Assert.DoesNotContain("Café Society", Publications(feed));
        using var all = await GetAsync(host, "/opds/v2/libraries/1");
        Assert.Equal(Titles.Length, Count(all));
    }

    [Theory]
    [InlineData("^lantern")]
    [InlineData("lantern*")]
    [InlineData("\"lantern\"")]
    [InlineData("+lantern")]
    public async Task Operator_characters_are_ignored_around_real_words(string query)
    {
        await using var host = await StartAsync();

        using var feed = await GetAsync(host, "/opds/v2/search?query=" + Uri.EscapeDataString(query));

        Assert.Equal(["The Lantern Keeper"], Publications(feed));
    }

    [Fact]
    public async Task Overlong_or_overly_complex_queries_are_rejected()
    {
        await using var host = await StartAsync();

        var tooLong = new string('a', SearchExpression.MaximumLength + 1);
        var tooMany = string.Join(' ', Enumerable.Range(0, SearchExpression.MaximumTerms + 1).Select(i => "w" + i));

        await AssertProblemAsync(host, "/opds/v2/search?query=" + tooLong);
        await AssertProblemAsync(host, "/opds/v2/search?query=" + Uri.EscapeDataString(tooMany));
        await AssertProblemAsync(host, "/opds/v2/search");
        await AssertProblemAsync(host, "/opds/v2/search?query=a&query=b");
        await AssertProblemAsync(host, "/opds/v2/search?query=a&sort=position");
    }

    [Fact]
    public async Task Title_and_author_restrict_to_their_fields()
    {
        await using var host = await OpdsTestHost.StartAsync();
        await StandardCatalogue.SeedAsync(host);

        using var byAuthor = await GetAsync(host, "/opds/v2/search?author=quill");
        using var titleAsAuthor = await GetAsync(host, "/opds/v2/search?author=lantern");
        using var byTitle = await GetAsync(host, "/opds/v2/search?title=lantern&author=ada");
        using var bySubtitle = await GetAsync(host, "/opds/v2/search?title=tale");
        using var byDescription = await GetAsync(host, "/opds/v2/search?query=tends");
        using var bySeries = await GetAsync(host, "/opds/v2/search?query=cycle");
        using var bySubject = await GetAsync(host, "/opds/v2/search?query=adventure");
        using var descriptionAsTitle = await GetAsync(host, "/opds/v2/search?title=tends");

        Assert.Contains("The Lantern Keeper", Publications(byAuthor));
        Assert.Empty(Publications(titleAsAuthor));
        Assert.Contains("The Lantern Keeper", Publications(byTitle));
        Assert.Equal(["The Lantern Keeper"], Publications(bySubtitle));
        Assert.Equal(["The Lantern Keeper"], Publications(byDescription));
        Assert.Contains("The Lantern Keeper", Publications(bySeries));
        Assert.Contains("The Lantern Keeper", Publications(bySubject));
        Assert.DoesNotContain("Before the Lantern", Publications(bySubject));
        Assert.Empty(Publications(descriptionAsTitle));
    }

    [Fact]
    public async Task Language_alone_lists_matching_publications()
    {
        await using var host = await OpdsTestHost.StartAsync();
        await StandardCatalogue.SeedAsync(host);

        using var english = await GetAsync(host, "/opds/v2/search?language=en");
        using var british = await GetAsync(host, "/opds/v2/search?language=EN_gb");
        using var none = await GetAsync(host, "/opds/v2/search?language=e");

        Assert.Equal(["The Lantern Keeper"], Publications(english));
        Assert.Equal(["The Lantern Keeper"], Publications(british));
        Assert.Empty(Publications(none));
    }

    [Fact]
    public async Task Search_never_reveals_publications_from_hidden_libraries()
    {
        await using var host = await OpdsTestHost.StartAsync();
        await host.SeedAsync(db =>
        {
            var open = Seed.Library(db, "Open", host.Directory.Combine("open"));
            var hidden = Seed.Library(db, "Hidden", host.Directory.Combine("hidden"));
            Seed.Book(db, open, "Shared Lantern", 1);
            Seed.Book(db, hidden, "Secret Lantern", 2).Language = "de";
            var both = Seed.Book(db, open, "Twin Lantern", 3);
            both.Files.Add(new LibraryFile { Library = hidden, RelativePath = "twin.pdf", MediaType = "application/pdf", Length = 1, LastModified = Seed.Time });
            return Task.CompletedTask;
        });
        host.Access.LibraryIds = new HashSet<int> { 1 };

        using var feed = await GetAsync(host, "/opds/v2/search?query=lantern");
        using var secret = await GetAsync(host, "/opds/v2/search?query=secret");
        using var german = await GetAsync(host, "/opds/v2/search?language=de");
        var text = feed.RootElement.GetRawText();

        Assert.Equal(["Shared Lantern", "Twin Lantern"], Publications(feed));
        Assert.Equal(2, Count(feed));
        Assert.Empty(Publications(secret));
        Assert.Equal(0, Count(secret));
        Assert.Empty(Publications(german));
        Assert.DoesNotContain("Secret", text, StringComparison.Ordinal);
        Assert.DoesNotContain("application/pdf", text, StringComparison.Ordinal);
        Assert.DoesNotContain("\"de\"", text, StringComparison.Ordinal);
        Assert.All(FacetCounts(feed), count => Assert.True(count <= 2, $"A facet advertised {count} items."));
    }

    [Fact]
    public async Task Search_results_paginate_and_keep_the_query()
    {
        await using var host = await OpdsTestHost.StartAsync(pageSize: 7);
        await SeedBooksAsync(host, 30, index: true);

        var titles = new List<string>();
        string? next = "/opds/v2/search?query=book&sort=title";
        while (next is not null)
        {
            using var page = await GetAsync(host, next);
            Assert.Equal(30, Count(page));
            titles.AddRange(Publications(page));
            next = Link(page, "next");
            if (next is not null)
            {
                Assert.Contains("query=book", next, StringComparison.Ordinal);
                Assert.Contains("sort=title", next, StringComparison.Ordinal);
            }
        }

        Assert.Equal(Enumerable.Range(1, 30).Select(i => $"Book {i:D5}"), titles);
    }

    [Fact]
    public async Task Relevance_orders_better_matches_first()
    {
        await using var host = await OpdsTestHost.StartAsync();
        await host.SeedAsync(db =>
        {
            var library = Seed.Library(db, "Fiction", host.Directory.Combine("fiction"));
            Seed.Book(db, library, "Aardvark Tales", 1).Description = "A story mentioning a lighthouse once.";
            Seed.Book(db, library, "Lighthouse Lighthouse", 2);
            return Task.CompletedTask;
        });

        using var relevance = await GetAsync(host, "/opds/v2/search?query=lighthouse");
        using var title = await GetAsync(host, "/opds/v2/search?query=lighthouse&sort=title");

        Assert.Equal(["Lighthouse Lighthouse", "Aardvark Tales"], Publications(relevance));
        Assert.Equal(["Aardvark Tales", "Lighthouse Lighthouse"], Publications(title));
    }

    [Fact]
    public void Expressions_quote_every_term()
    {
        var error = SearchExpression.TryBuild(new SearchCriteria("a\"b NEAR", "東京", "o'brien"), out var plan);

        Assert.Null(error);
        Assert.False(plan.MatchesNothing);
        Assert.Equal("(\"a\"* AND \"b\"* AND \"NEAR\"*) AND {title subtitle} : (\"東 京\"*) AND {contributors} : (\"o\"* AND \"brien\"*)", plan.Match);
        Assert.Equal("\"x\"\"y\"*", SearchExpression.Phrase("x\"y"));
        Assert.Empty(SearchExpression.Terms("  "));
    }

    [Fact]
    public void Punctuation_only_criteria_match_nothing()
    {
        var error = SearchExpression.TryBuild(new SearchCriteria("\"*^", null, null), out var plan);

        Assert.Null(error);
        Assert.True(plan.MatchesNothing);
        Assert.Null(plan.Match);
    }

    [Fact]
    public async Task Search_link_is_templated_in_feeds()
    {
        await using var host = await StartAsync();

        using var root = await GetAsync(host, "/opds/v2");
        var search = root.RootElement.GetProperty("links").EnumerateArray().Single(l => l.GetProperty("rel").GetString() == "search");

        Assert.Equal("http://localhost/opds/v2/search{?query,title,author,language}", search.GetProperty("href").GetString());
        Assert.True(search.GetProperty("templated").GetBoolean());
        Assert.Equal("application/opds+json", search.GetProperty("type").GetString());
    }

    internal static int Count(JsonDocument feed) => feed.RootElement.GetProperty("metadata").GetProperty("numberOfItems").GetInt32();

    internal static IEnumerable<int> FacetCounts(JsonDocument feed) =>
        feed.RootElement.GetProperty("facets").EnumerateArray()
            .SelectMany(f => f.GetProperty("links").EnumerateArray())
            .Select(l => l.GetProperty("properties").GetProperty("numberOfItems").GetInt32());

    internal static async Task AssertProblemAsync(OpdsTestHost host, string path)
    {
        using var response = await host.Client.GetAsync(new Uri(path, UriKind.Relative), Token);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    private static async Task<OpdsTestHost> StartAsync()
    {
        var host = await OpdsTestHost.StartAsync();
        await host.SeedAsync(db =>
        {
            var library = Seed.Library(db, "World", host.Directory.Combine("world"));
            for (var i = 0; i < Titles.Length; i++)
            {
                Seed.Book(db, library, Titles[i], i + 1);
            }

            return Task.CompletedTask;
        });
        return host;
    }
}
