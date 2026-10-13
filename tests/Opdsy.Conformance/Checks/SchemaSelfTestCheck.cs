namespace Opdsy.Conformance.Checks;

internal sealed class SchemaSelfTestCheck : ICheck
{
    private static readonly Uri FeedSchema = new("https://specs.opds.io/schema/feed.schema.json");

    private const string ValidFeed = """
        {
          "metadata": { "title": "Self test" },
          "links": [ { "rel": "self", "href": "https://example.org/opds", "type": "application/opds+json" } ],
          "navigation": [ { "href": "https://example.org/new", "title": "New", "type": "application/opds+json" } ]
        }
        """;

    private const string InvalidFeed = """{ "metadata": { "title": "No links" } }""";

    private static readonly Uri PublicationSchema = new("https://specs.opds.io/schema/publication.schema.json");

    private const string ValidPublication = """
        {
          "metadata": { "title": "Self test", "author": [ { "name": "Ada", "sortAs": "Ada" } ] },
          "links": [ { "rel": "http://opds-spec.org/acquisition/open-access", "href": "https://example.org/book.epub", "type": "application/epub+zip" } ]
        }
        """;

    private const string InvalidContributor = """
        {
          "metadata": { "title": "Self test", "author": [ { "name": "Ada", "sortAs": 5 } ] },
          "links": [ { "rel": "http://opds-spec.org/acquisition/open-access", "href": "https://example.org/book.epub", "type": "application/epub+zip" } ]
        }
        """;

    public string Id => "suite.schemas.self-test";
    public string Title => "Pinned OPDS and Readium schemas load offline and discriminate valid from invalid feeds";
    public string SpecReference => "4.1";

    public async Task<CheckOutcome> RunAsync(CheckContext context, CancellationToken cancellationToken)
    {
        var schema = await context.Schemas.LoadAsync(FeedSchema, cancellationToken);
        var validErrors = schema.Validate(ValidFeed);
        if (validErrors.Count > 0)
        {
            return CheckOutcome.Fail("Valid feed rejected: " + string.Join("; ", validErrors.Select(e => $"{e.Path} {e.Kind}")));
        }

        if (schema.Validate(InvalidFeed).Count == 0)
        {
            return CheckOutcome.Fail("A feed without links was accepted.");
        }

        var publication = await context.Schemas.LoadAsync(PublicationSchema, cancellationToken);
        if (publication.Validate(ValidPublication).Count > 0)
        {
            return CheckOutcome.Fail("A valid publication was rejected.");
        }

        return publication.Validate(InvalidContributor).Count > 0
            ? CheckOutcome.Pass()
            : CheckOutcome.Fail("A contributor with a numeric sortAs was accepted, so nested Readium schemas are not being resolved.");
    }
}
