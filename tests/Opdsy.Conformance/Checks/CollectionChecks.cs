using System.Globalization;
using System.Net;
using System.Net.Http.Json;

namespace Opdsy.Conformance.Checks;

internal sealed class CollectionCheck : ICheck
{
    public string Id => "collections.feeds";
    public string Title => "A curated collection appears in the Collections navigation feed, has a valid acquisition feed in OPDS 2.0 and OPDS 1.2, and its publications link back through belongsTo.collection";
    public string SpecReference => "7.1, 7.2";

    public async Task<CheckOutcome> RunAsync(CheckContext context, CancellationToken cancellationToken)
    {
        if (context.Credentials is null)
        {
            return Opds.Skip("Creating a collection needs credentials.");
        }

        var (publication, self, error) = await Opds.FirstPublicationAsync(context, _ => true, cancellationToken);
        using (publication)
        {
            if (error is not null)
            {
                return CheckOutcome.Fail(error);
            }

            if (self is null)
            {
                return Opds.Skip("The catalogue has no publications.");
            }
        }

        var uid = Guid.NewGuid();
        var name = "Conformance " + uid.ToString("N")[..8];
        var sync = new Uri(context.BaseUrl, "opds/v2/me/collections/" + uid.ToString("D"));
        var id = await CreateAsync(context, sync, name, int.Parse(self.Segments[^1], CultureInfo.InvariantCulture), cancellationToken);
        if (id is null)
        {
            return CheckOutcome.Fail("The sync API did not create a collection that the Collections feed lists.");
        }

        try
        {
            return await VerifyAsync(context, name, id.Value, self, cancellationToken) is { } problem
                ? CheckOutcome.Fail(problem)
                : new CheckOutcome(CheckStatus.Passed, $"Collection {name} is listed, valid in both versions and linked from its publication.");
        }
        finally
        {
            using var _ = await context.Http.DeleteAsync(sync, cancellationToken);
        }
    }

    private static async Task<string?> VerifyAsync(CheckContext context, string name, int id, Uri publication, CancellationToken cancellationToken)
    {
        var (_, root, rootError) = await Opds.FetchJsonAsync(context, Opds.Root(context), Opds.FeedType, cancellationToken);
        using (root)
        {
            if (root is null)
            {
                return rootError;
            }

            if (!Opds.Collection(root.RootElement, "navigation").Any(n => Opds.Text(n, "title") == "Collections"))
            {
                return "The root feed has no Collections navigation entry.";
            }
        }

        var (_, list, listError) = await Opds.FetchJsonAsync(context, new Uri(context.BaseUrl, "opds/v2/collections"), Opds.FeedType, cancellationToken);
        using (list)
        {
            if (list is null)
            {
                return listError;
            }

            if (!Opds.Collection(list.RootElement, "navigation").Any(n => Opds.Text(n, "title") == name))
            {
                return $"/opds/v2/collections does not list {name}.";
            }
        }

        var feedUri = new Uri(context.BaseUrl, "opds/v2/collections/" + id.ToString(CultureInfo.InvariantCulture));
        var (_, feed, feedError) = await Opds.FetchJsonAsync(context, feedUri, Opds.FeedType, cancellationToken);
        using (feed)
        {
            if (feed is null)
            {
                return feedError;
            }

            if (!Opds.Collection(feed.RootElement, "publications").Any(p => Opds.Href(p, "self", feedUri) == publication))
            {
                return $"{feedUri} does not list {publication}.";
            }
        }

        var (_, atom, atomError) = await Atom.FetchAsync(context, new Uri(Atom.Root(context) + "/collections/" + id.ToString(CultureInfo.InvariantCulture)), cancellationToken);
        if (atom is null)
        {
            return atomError;
        }

        return await BelongsToAsync(context, publication, feedUri, cancellationToken);
    }

    private static async Task<string?> BelongsToAsync(CheckContext context, Uri publication, Uri feedUri, CancellationToken cancellationToken)
    {
        var (_, document, error) = await Opds.FetchJsonAsync(context, publication, Opds.PublicationType, cancellationToken);
        using (document)
        {
            if (document is null)
            {
                return error;
            }

            var linked = document.RootElement.GetProperty("metadata").TryGetProperty("belongsTo", out var belongsTo)
                && belongsTo.TryGetProperty("collection", out var collections)
                && collections.EnumerateArray().Any(c => Opds.Links(c).Any(l => Opds.Resolve(publication, l) == feedUri));
            return linked ? null : $"{publication} does not link to {feedUri} in belongsTo.collection.";
        }
    }

    private static async Task<int?> CreateAsync(CheckContext context, Uri sync, string name, int publicationId, CancellationToken cancellationToken)
    {
        var body = new
        {
            name,
            showOnHome = false,
            updatedAt = DateTimeOffset.UtcNow,
            items = new[] { new { publicationId, position = 0 } },
        };
        using var created = await context.Http.PutAsJsonAsync(sync, body, cancellationToken);
        if (created.StatusCode != HttpStatusCode.Created)
        {
            return null;
        }

        var collections = new Uri(context.BaseUrl, "opds/v2/collections");
        var (_, list, _) = await Opds.FetchJsonAsync(context, collections, Opds.FeedType, cancellationToken);
        using (list)
        {
            var href = list is null
                ? null
                : Opds.Collection(list.RootElement, "navigation").Where(n => Opds.Text(n, "title") == name).Select(n => Opds.Text(n, "href")).FirstOrDefault();
            return href is not null && int.TryParse(new Uri(collections, href).Segments[^1], CultureInfo.InvariantCulture, out var id) ? id : null;
        }
    }
}
