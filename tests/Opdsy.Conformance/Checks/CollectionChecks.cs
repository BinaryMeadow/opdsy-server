using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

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
            return Opds.Skip("Creating a collection needs administrator credentials.");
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

        var token = await TokenAsync(context, cancellationToken);
        if (token is null)
        {
            return Opds.Skip("The credentials cannot use the admin API.");
        }

        var name = "Conformance " + Guid.NewGuid().ToString("N")[..8];
        var id = await CreateAsync(context, token, name, int.Parse(self.Segments[^1], CultureInfo.InvariantCulture), cancellationToken);
        if (id is null)
        {
            return CheckOutcome.Fail("The admin API did not create a collection.");
        }

        try
        {
            return await VerifyAsync(context, name, id.Value, self, cancellationToken) is { } problem
                ? CheckOutcome.Fail(problem)
                : new CheckOutcome(CheckStatus.Passed, $"Collection {name} is listed, valid in both versions and linked from its publication.");
        }
        finally
        {
            using var request = Admin(HttpMethod.Delete, new Uri(context.BaseUrl, "api/admin/collections/" + id.Value.ToString(CultureInfo.InvariantCulture)), token);
            using var _ = await context.Http.SendAsync(request, cancellationToken);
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

    private static async Task<string?> TokenAsync(CheckContext context, CancellationToken cancellationToken)
    {
        using var response = await context.Http.GetAsync(new Uri(context.BaseUrl, "api/antiforgery"), cancellationToken);
        if (response.StatusCode != HttpStatusCode.OK)
        {
            return null;
        }

        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
        return Opds.Text(body.RootElement, "token");
    }

    private static async Task<int?> CreateAsync(CheckContext context, string token, string name, int publicationId, CancellationToken cancellationToken)
    {
        using var create = Admin(HttpMethod.Post, new Uri(context.BaseUrl, "api/admin/collections"), token, new { name });
        using var created = await context.Http.SendAsync(create, cancellationToken);
        if (created.StatusCode != HttpStatusCode.Created)
        {
            return null;
        }

        using var body = JsonDocument.Parse(await created.Content.ReadAsStringAsync(cancellationToken));
        var id = Opds.Number(body.RootElement, "id")!.Value;
        using var add = Admin(HttpMethod.Post, new Uri(context.BaseUrl, $"api/admin/collections/{id.ToString(CultureInfo.InvariantCulture)}/items"), token, new { publicationIds = new[] { publicationId } });
        using var added = await context.Http.SendAsync(add, cancellationToken);
        return added.StatusCode == HttpStatusCode.OK ? id : null;
    }

    private static HttpRequestMessage Admin(HttpMethod method, Uri uri, string token, object? body = null)
    {
        var request = new HttpRequestMessage(method, uri) { Content = body is null ? null : JsonContent.Create(body) };
        request.Headers.Add("X-CSRF-TOKEN", token);
        return request;
    }
}
