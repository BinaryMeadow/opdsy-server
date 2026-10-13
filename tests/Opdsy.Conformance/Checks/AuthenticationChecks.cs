using System.Net;
using System.Text.Json;

namespace Opdsy.Conformance.Checks;

internal static class Auth
{
    public const string DocumentType = "application/opds-authentication+json";
    public const string DocumentRel = "http://opds-spec.org/auth/document";
    public const string BasicType = "http://opds-spec.org/auth/basic";

    public static readonly Uri DocumentSchema = new("https://drafts.opds.io/schema/authentication.schema.json");

    public static async Task<Fetched> FetchAnonymousAsync(CheckContext context, Uri uri, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, uri);
        using var response = await context.Anonymous.SendAsync(request, cancellationToken);
        var body = await response.Content.ReadAsByteArrayAsync(cancellationToken);
        return new Fetched(uri, response.StatusCode, response.Headers, response.Content.Headers, body);
    }

    public static Uri? DocumentLink(Fetched response)
    {
        if (!response.Headers.TryGetValues("Link", out var values))
        {
            return null;
        }

        foreach (var value in values.SelectMany(v => v.Split(',')))
        {
            var parts = value.Split(';', StringSplitOptions.TrimEntries);
            if (parts.Length > 1
                && parts[0].StartsWith('<') && parts[0].EndsWith('>')
                && parts.Skip(1).Any(p => string.Equals(p, $"rel=\"{DocumentRel}\"", StringComparison.Ordinal))
                && Uri.TryCreate(response.Uri, parts[0][1..^1], out var uri))
            {
                return uri;
            }
        }

        return null;
    }

    public static async Task<string?> ValidateDocumentAsync(CheckContext context, Fetched response, CancellationToken cancellationToken)
    {
        if (!string.Equals(response.MediaType, DocumentType, StringComparison.OrdinalIgnoreCase))
        {
            return $"{response.Uri} has Content-Type {response.MediaType}, expected {DocumentType}.";
        }

        var schema = await context.Schemas.LoadAsync(DocumentSchema, cancellationToken);
        var errors = schema.Validate(response.Text);
        if (errors.Count > 0)
        {
            return $"{response.Uri} is not a valid Authentication for OPDS document: " + string.Join("; ", errors.Take(5).Select(e => $"{e.Path} {e.Kind}"));
        }

        using var document = JsonDocument.Parse(response.Body);
        var methods = Opds.Collection(document.RootElement, "authentication");
        return methods.Any(m => string.Equals(Opds.Text(m, "type"), BasicType, StringComparison.Ordinal))
            ? null
            : $"{response.Uri} does not offer {BasicType}.";
    }
}

internal sealed class AuthenticationChallengeCheck : ICheck
{
    public string Id => "auth.challenge";
    public string Title => "Unauthenticated requests get 401 with the authentication document, a Link header and a Basic challenge";
    public string SpecReference => "7.1.15, 7.7.4";

    public async Task<CheckOutcome> RunAsync(CheckContext context, CancellationToken cancellationToken)
    {
        var response = await Auth.FetchAnonymousAsync(context, Opds.Root(context), cancellationToken);
        if (response.Status != HttpStatusCode.Unauthorized)
        {
            return CheckOutcome.Fail($"An unauthenticated request to the root feed returned {(int)response.Status}, expected 401.");
        }

        if (!response.Headers.WwwAuthenticate.Any(c => string.Equals(c.Scheme, "Basic", StringComparison.OrdinalIgnoreCase) && c.Parameter?.Contains("realm=", StringComparison.Ordinal) == true))
        {
            return CheckOutcome.Fail("The 401 response has no WWW-Authenticate: Basic challenge with a realm.");
        }

        if (Auth.DocumentLink(response) is null)
        {
            return CheckOutcome.Fail($"The 401 response has no Link header with rel=\"{Auth.DocumentRel}\".");
        }

        return await Auth.ValidateDocumentAsync(context, response, cancellationToken) is { } error
            ? CheckOutcome.Fail("The 401 body: " + error)
            : CheckOutcome.Pass();
    }
}

internal sealed class AuthenticationDocumentCheck : ICheck
{
    public string Id => "auth.document";
    public string Title => "The authentication document is served anonymously at a stable URL, validates and identifies itself";
    public string SpecReference => "7.1.15";

    public async Task<CheckOutcome> RunAsync(CheckContext context, CancellationToken cancellationToken)
    {
        var challenge = await Auth.FetchAnonymousAsync(context, Opds.Root(context), cancellationToken);
        if (Auth.DocumentLink(challenge) is not { } link)
        {
            return CheckOutcome.Fail("No authentication document link was advertised.");
        }

        var response = await Auth.FetchAnonymousAsync(context, link, cancellationToken);
        if (response.Status != HttpStatusCode.OK)
        {
            return CheckOutcome.Fail($"{link} returned {(int)response.Status} to an anonymous request, expected 200.");
        }

        if (await Auth.ValidateDocumentAsync(context, response, cancellationToken) is { } error)
        {
            return CheckOutcome.Fail(error);
        }

        using var document = JsonDocument.Parse(response.Body);
        return string.Equals(Opds.Text(document.RootElement, "id"), link.AbsoluteUri, StringComparison.Ordinal)
            ? CheckOutcome.Pass()
            : CheckOutcome.Fail($"The document id {Opds.Text(document.RootElement, "id")} does not match its URL {link}.");
    }
}

internal sealed class AuthenticationRootLinkCheck : ICheck
{
    public string Id => "auth.root-link";
    public string Title => "The root feed links to the authentication document";
    public string SpecReference => "7.1.15";

    public async Task<CheckOutcome> RunAsync(CheckContext context, CancellationToken cancellationToken)
    {
        if (context.Credentials is null)
        {
            return Opds.Skip("No credentials were supplied.");
        }

        var root = Opds.Root(context);
        var (_, feed, error) = await Opds.FetchJsonAsync(context, root, Opds.FeedType, cancellationToken);
        if (feed is null)
        {
            return CheckOutcome.Fail(error!);
        }

        using (feed)
        {
            var link = Opds.Links(feed.RootElement).FirstOrDefault(l => Opds.HasRel(l, Auth.DocumentRel));
            if (link.ValueKind != JsonValueKind.Object || Opds.Resolve(root, link) is not { } href)
            {
                return CheckOutcome.Fail($"The root feed has no link with rel {Auth.DocumentRel}.");
            }

            if (!string.Equals(Opds.Text(link, "type"), Auth.DocumentType, StringComparison.Ordinal))
            {
                return CheckOutcome.Fail($"The authentication document link has type {Opds.Text(link, "type")}, expected {Auth.DocumentType}.");
            }

            var challenge = await Auth.FetchAnonymousAsync(context, root, cancellationToken);
            return Auth.DocumentLink(challenge) == href
                ? CheckOutcome.Pass()
                : CheckOutcome.Fail($"The root feed links to {href} but the challenge advertises {Auth.DocumentLink(challenge)}.");
        }
    }
}

internal sealed class UrlCredentialsCheck : ICheck
{
    public string Id => "auth.url-credentials";
    public string Title => "Credentials in query strings or paths never authenticate";
    public string SpecReference => "7.7.9";

    public async Task<CheckOutcome> RunAsync(CheckContext context, CancellationToken cancellationToken)
    {
        if (context.Credentials is not { } credentials)
        {
            return Opds.Skip("No credentials were supplied.");
        }

        var user = Uri.EscapeDataString(credentials.UserName);
        var password = Uri.EscapeDataString(credentials.Password);
        var basic = Uri.EscapeDataString("Basic " + Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(credentials.UserName + ":" + credentials.Password)));
        string[] paths =
        [
            $"opds/v2?username={user}&password={password}",
            $"opds/v2?user={user}&pass={password}&apikey={password}",
            $"opds/v2?authorization={basic}",
            $"opds/v2/libraries?u={user}&p={password}",
            $"./{user}:{password}/opds/v2",
            $"opds/v2/{user}/{password}",
        ];
        foreach (var path in paths)
        {
            var response = await Auth.FetchAnonymousAsync(context, new Uri(context.BaseUrl, path), cancellationToken);
            if (response.Status is HttpStatusCode.OK or HttpStatusCode.NotModified or HttpStatusCode.PartialContent)
            {
                return CheckOutcome.Fail($"A request with credentials in the URL was served with {(int)response.Status}.");
            }
        }

        return CheckOutcome.Pass();
    }
}
