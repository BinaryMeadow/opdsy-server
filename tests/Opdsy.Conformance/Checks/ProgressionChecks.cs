using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace Opdsy.Conformance.Checks;

internal static class Progression
{
    public const string Rel = "http://opds-spec.org/progression";
    public const string MediaType = "application/opds-progression+json";
    public const string AuthenticationType = "application/opds-authentication+json";
    public const string ErrorRegistry = "https://registry.opds.io/error#";
    public const string ContinueReading = "Continue reading";

    public static readonly Uri Schema = new("https://drafts.opds.io/schema/progression.schema.json");

    public static JsonElement? Link(JsonElement publication) =>
        Opds.Links(publication).Where(l => Opds.HasRel(l, Rel)).Select(l => (JsonElement?)l).FirstOrDefault();

    public static string? LinkProblem(JsonElement publication, Uri source)
    {
        if (Link(publication) is not { } link)
        {
            return $"A publication in {source} has no {Rel} link.";
        }

        if (!string.Equals(Opds.Text(link, "type"), MediaType, StringComparison.Ordinal))
        {
            return $"A progression link in {source} is not typed {MediaType}.";
        }

        return link.TryGetProperty("properties", out var properties)
            && properties.TryGetProperty("authenticate", out var authenticate)
            && authenticate.ValueKind == JsonValueKind.Object
            && Opds.Text(authenticate, "href") is { Length: > 0 }
            && string.Equals(Opds.Text(authenticate, "type"), AuthenticationType, StringComparison.Ordinal)
                ? null
                : $"A progression link in {source} lacks properties.authenticate with an href and the type {AuthenticationType}.";
    }

    public static async Task<(Uri? Uri, string? Title, CheckOutcome? Outcome)> TargetAsync(CheckContext context, CancellationToken cancellationToken)
    {
        if (context.Credentials is null)
        {
            return (null, null, Opds.Skip("No credentials were supplied."));
        }

        var (publication, self, error) = await Opds.FirstPublicationAsync(context, p => Link(p) is not null, cancellationToken);
        if (publication is null)
        {
            return (null, null, error is null ? CheckOutcome.Fail("No publication links progression.") : CheckOutcome.Fail(error));
        }

        using (publication)
        {
            var title = publication.RootElement.GetProperty("metadata").GetProperty("title").GetString();
            return (Opds.Resolve(self!, Link(publication.RootElement)!.Value), title, null);
        }
    }

    public static string Document(DateTimeOffset modified, double progression) =>
        JsonSerializer.Serialize(new Dictionary<string, object>
        {
            ["modified"] = modified.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture),
            ["progression"] = progression,
            ["device"] = new Dictionary<string, string> { ["id"] = "urn:uuid:4f5c0a8e-6a52-4c7e-9a43-0c6f2d1e7b11", ["name"] = "OPDSy conformance suite" },
        });

    public static Task<Fetched> PutAsync(CheckContext context, Uri uri, string body, CancellationToken cancellationToken) =>
        Opds.FetchAsync(context, uri, cancellationToken, r =>
        {
            r.Content = new StringContent(body, Encoding.UTF8);
            r.Content.Headers.ContentType = new MediaTypeHeaderValue(MediaType);
            r.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue(MediaType));
        }, HttpMethod.Put);

    public static Task<Fetched> GetAsync(CheckContext context, Uri uri, CancellationToken cancellationToken) =>
        Opds.FetchAsync(context, uri, cancellationToken, r => r.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue(MediaType)));

    public static async Task<string?> DocumentProblemAsync(CheckContext context, Fetched fetched, CancellationToken cancellationToken)
    {
        if (!string.Equals(fetched.MediaType, MediaType, StringComparison.OrdinalIgnoreCase))
        {
            return $"{fetched.Uri} answered with Content-Type {fetched.MediaType}, expected {MediaType}.";
        }

        var schema = await context.Schemas.LoadAsync(Schema, cancellationToken);
        var errors = schema.Validate(fetched.Text);
        return errors.Count == 0
            ? null
            : $"{fetched.Uri} returned an invalid progression document: " + string.Join("; ", errors.Take(5).Select(e => $"{e.Path} {e.Kind}"));
    }

    public static string? ProblemTypeMismatch(Fetched fetched, HttpStatusCode status, string error)
    {
        if (fetched.Status != status)
        {
            return $"{fetched.Uri} returned {(int)fetched.Status}, expected {(int)status}.";
        }

        if (!string.Equals(fetched.MediaType, Opds.ProblemType, StringComparison.OrdinalIgnoreCase))
        {
            return $"{fetched.Uri} answered {(int)status} with Content-Type {fetched.MediaType}, expected {Opds.ProblemType}.";
        }

        using var problem = JsonDocument.Parse(fetched.Body);
        var type = Opds.Text(problem.RootElement, "type");
        return string.Equals(type, ErrorRegistry + error, StringComparison.Ordinal)
            ? null
            : $"{fetched.Uri} answered {(int)status} with type {type}, expected {ErrorRegistry + error}.";
    }

    public static double? Value(Fetched fetched)
    {
        using var document = JsonDocument.Parse(fetched.Body);
        return document.RootElement.TryGetProperty("progression", out var value) && value.ValueKind == JsonValueKind.Number ? value.GetDouble() : null;
    }
}

internal sealed class ProgressionRoundTripCheck : ICheck
{
    public string Id => "progression.round-trip";
    public string Title => "Progression is private, accepts a valid document with PUT and returns it with GET, and feeds Continue reading";
    public string SpecReference => "7.4.1, 7.4.2, 7.4.3, 7.4.5";

    public async Task<CheckOutcome> RunAsync(CheckContext context, CancellationToken cancellationToken)
    {
        var (uri, title, outcome) = await Progression.TargetAsync(context, cancellationToken);
        if (outcome is not null)
        {
            return outcome;
        }

        using (var anonymous = await context.Anonymous.GetAsync(uri, cancellationToken))
        {
            if (anonymous.StatusCode != HttpStatusCode.Unauthorized)
            {
                return CheckOutcome.Fail($"An anonymous GET of {uri} returned {(int)anonymous.StatusCode}, expected 401.");
            }
        }

        var body = Progression.Document(DateTimeOffset.UtcNow, 0.25);
        var schema = await context.Schemas.LoadAsync(Progression.Schema, cancellationToken);
        if (schema.Validate(body).Count > 0)
        {
            return CheckOutcome.Fail("The suite's own progression document does not validate against the pinned schema.");
        }

        var put = await Progression.PutAsync(context, uri!, body, cancellationToken);
        if (put.Status is not (HttpStatusCode.OK or HttpStatusCode.Created))
        {
            return CheckOutcome.Fail($"PUT {uri} returned {(int)put.Status}, expected 200 or 201.");
        }

        var get = await Progression.GetAsync(context, uri!, cancellationToken);
        var problem = await Progression.DocumentProblemAsync(context, put, cancellationToken)
            ?? (get.Status == HttpStatusCode.OK ? null : $"GET {uri} returned {(int)get.Status}.")
            ?? await Progression.DocumentProblemAsync(context, get, cancellationToken)
            ?? (Progression.Value(get) == 0.25 ? null : $"GET {uri} did not return the stored progression.")
            ?? await ContinueReadingProblemAsync(context, title, cancellationToken);
        return problem is null ? new CheckOutcome(CheckStatus.Passed, $"PUT returned {(int)put.Status}.") : CheckOutcome.Fail(problem);
    }

    private static async Task<string?> ContinueReadingProblemAsync(CheckContext context, string? title, CancellationToken cancellationToken)
    {
        var (_, root, error) = await Opds.FetchJsonAsync(context, Opds.Root(context), Opds.FeedType, cancellationToken);
        if (root is null)
        {
            return error;
        }

        using (root)
        {
            var group = Opds.Collection(root.RootElement, "groups")
                .FirstOrDefault(g => g.TryGetProperty("metadata", out var m) && Opds.Text(m, "title") == Progression.ContinueReading);
            if (group.ValueKind != JsonValueKind.Object)
            {
                return $"The root feed has no {Progression.ContinueReading} group after a PUT.";
            }

            return Opds.Collection(group, "publications").Any(p => Opds.Text(p.GetProperty("metadata"), "title") == title)
                ? null
                : $"The {Progression.ContinueReading} group does not list {title} after a PUT.";
        }
    }
}

internal sealed class ProgressionInvalidCheck : ICheck
{
    public string Id => "progression.invalid";
    public string Title => "Invalid progression documents and dates in the future get 400 progression-invalid-payload";
    public string SpecReference => "7.4.3, 7.4.4";

    public async Task<CheckOutcome> RunAsync(CheckContext context, CancellationToken cancellationToken)
    {
        var (uri, _, outcome) = await Progression.TargetAsync(context, cancellationToken);
        if (outcome is not null)
        {
            return outcome;
        }

        var before = await Progression.GetAsync(context, uri!, cancellationToken);
        var outOfRange = await Progression.PutAsync(context, uri!, Progression.Document(DateTimeOffset.UtcNow, 2), cancellationToken);
        var missing = await Progression.PutAsync(context, uri!, """{"progression":0.5}""", cancellationToken);
        var future = await Progression.PutAsync(context, uri!, Progression.Document(DateTimeOffset.UtcNow.AddDays(2), 0.5), cancellationToken);
        var after = await Progression.GetAsync(context, uri!, cancellationToken);
        var problem = Progression.ProblemTypeMismatch(outOfRange, HttpStatusCode.BadRequest, "progression-invalid-payload")
            ?? Progression.ProblemTypeMismatch(missing, HttpStatusCode.BadRequest, "progression-invalid-payload")
            ?? Progression.ProblemTypeMismatch(future, HttpStatusCode.BadRequest, "progression-invalid-payload")
            ?? (before.Body.AsSpan().SequenceEqual(after.Body) ? null : $"A rejected PUT changed the document stored at {uri}.");
        return problem is null ? CheckOutcome.Pass() : CheckOutcome.Fail(problem);
    }
}

internal sealed class ProgressionStaleCheck : ICheck
{
    public string Id => "progression.stale";
    public string Title => "A PUT older than the stored document gets 409 progression-date and leaves it unchanged";
    public string SpecReference => "7.4.3, 7.4.4";

    public async Task<CheckOutcome> RunAsync(CheckContext context, CancellationToken cancellationToken)
    {
        var (uri, _, outcome) = await Progression.TargetAsync(context, cancellationToken);
        if (outcome is not null)
        {
            return outcome;
        }

        var now = DateTimeOffset.UtcNow;
        var current = await Progression.PutAsync(context, uri!, Progression.Document(now, 0.4), cancellationToken);
        if (current.Status is not (HttpStatusCode.OK or HttpStatusCode.Created))
        {
            return CheckOutcome.Fail($"PUT {uri} returned {(int)current.Status}, expected 200 or 201.");
        }

        var before = await Progression.GetAsync(context, uri!, cancellationToken);
        var stale = await Progression.PutAsync(context, uri!, Progression.Document(now.AddHours(-1), 0.9), cancellationToken);
        var after = await Progression.GetAsync(context, uri!, cancellationToken);
        var problem = Progression.ProblemTypeMismatch(stale, HttpStatusCode.Conflict, "progression-date")
            ?? (before.Body.AsSpan().SequenceEqual(after.Body) && Progression.Value(after) == 0.4 ? null : $"A stale PUT changed the document stored at {uri}.");
        return problem is null ? CheckOutcome.Pass() : CheckOutcome.Fail(problem);
    }
}
