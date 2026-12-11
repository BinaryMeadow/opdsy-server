using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;

namespace Opdsy.Conformance.Checks;

internal static class Divina
{
    public const string MediaType = "application/divina+json";
    public const string Profile = "https://readium.org/webpub-manifest/profiles/divina";
    public const string SampleRel = "http://opds-spec.org/acquisition/sample";
    public const int MaxWidthProbe = 160;

    public static readonly Uri ManifestSchema = new("https://readium.org/webpub-manifest/schema/publication.schema.json");

    public static bool IsManifestLink(JsonElement link) =>
        string.Equals(Opds.Text(link, "type"), MediaType, StringComparison.OrdinalIgnoreCase) && !Opds.HasRel(link, SampleRel);

    public static async Task<(Uri? Manifest, Uri? Sample, string? Error)> LinksAsync(CheckContext context, CancellationToken cancellationToken)
    {
        var (document, self, error) = await Opds.FirstPublicationAsync(context, p => Opds.Links(p).Any(IsManifestLink), cancellationToken);
        if (document is null)
        {
            return (null, null, error);
        }

        using (document)
        {
            var links = Opds.Links(document.RootElement).ToList();
            var manifest = links.Where(IsManifestLink).Select(l => Opds.Resolve(self!, l)).FirstOrDefault();
            var sample = links.Where(l => Opds.HasRel(l, SampleRel)).Select(l => Opds.Resolve(self!, l)).FirstOrDefault();
            return manifest is null ? (null, null, $"{self} lists a DiViNa link without a usable href.") : (manifest, sample, null);
        }
    }

    public static async Task<(JsonDocument? Manifest, string? Error)> FetchAsync(CheckContext context, Uri uri, CancellationToken cancellationToken)
    {
        var fetched = await Opds.FetchAsync(context, uri, cancellationToken, r => r.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue(MediaType)));
        if (fetched.Status != HttpStatusCode.OK)
        {
            return (null, $"{uri} returned {(int)fetched.Status} for Accept: {MediaType}.");
        }

        if (!string.Equals(fetched.MediaType, MediaType, StringComparison.OrdinalIgnoreCase))
        {
            return (null, $"{uri} has Content-Type {fetched.MediaType}, expected {MediaType}.");
        }

        var schema = await context.Schemas.LoadAsync(ManifestSchema, cancellationToken);
        var errors = schema.Validate(fetched.Text);
        if (errors.Count > 0)
        {
            return (null, $"{uri} is not a valid Readium Web Publication Manifest: " + string.Join("; ", errors.Take(5).Select(e => $"{e.Path} {e.Kind}")));
        }

        JsonDocument? document = JsonDocument.Parse(fetched.Body);
        try
        {
            if (Problem(uri, document.RootElement) is { } problem)
            {
                return (null, problem);
            }

            var valid = document;
            document = null;
            return (valid, null);
        }
        finally
        {
            document?.Dispose();
        }
    }

    public static IReadOnlyList<JsonElement> ReadingOrder(JsonDocument manifest) =>
        Opds.Collection(manifest.RootElement, "readingOrder").ToList();

    public static (int Width, int Height)? Dimensions(byte[] image)
    {
        if (image.Length >= 24 && image[0] == 0x89 && image[1] == 0x50 && image[2] == 0x4E && image[3] == 0x47)
        {
            return (BigEndian(image, 16), BigEndian(image, 20));
        }

        return image.Length > 4 && image[0] == 0xFF && image[1] == 0xD8 ? JpegDimensions(image) : null;
    }

    private static string? Problem(Uri uri, JsonElement root)
    {
        var metadata = root.GetProperty("metadata");
        var conforms = metadata.TryGetProperty("conformsTo", out var value)
            && (value.ValueKind == JsonValueKind.Array
                ? value.EnumerateArray().Any(v => v.GetString() == Profile)
                : value.GetString() == Profile);
        if (!conforms)
        {
            return $"{uri} does not declare conformsTo {Profile}.";
        }

        var items = Opds.Collection(root, "readingOrder").ToList();
        if (items.Count == 0)
        {
            return $"{uri} has an empty readingOrder.";
        }

        var bad = items.FirstOrDefault(i => Opds.Text(i, "type")?.StartsWith("image/", StringComparison.OrdinalIgnoreCase) != true
            || Opds.Text(i, "href") is null
            || Opds.Number(i, "width") is not > 0
            || Opds.Number(i, "height") is not > 0);
        return bad.ValueKind == JsonValueKind.Object ? $"{uri} has a readingOrder item without an image type, href, width and height." : null;
    }

    private static int BigEndian(byte[] data, int offset) =>
        (data[offset] << 24) | (data[offset + 1] << 16) | (data[offset + 2] << 8) | data[offset + 3];

    private static (int Width, int Height)? JpegDimensions(byte[] data)
    {
        var position = 2;
        while (position + 9 < data.Length && data[position] == 0xFF)
        {
            var marker = data[position + 1];
            var length = (data[position + 2] << 8) | data[position + 3];
            if (marker is >= 0xC0 and <= 0xCF and not 0xC4 and not 0xC8 and not 0xCC)
            {
                return ((data[position + 7] << 8) | data[position + 8], (data[position + 5] << 8) | data[position + 6]);
            }

            position += 2 + length;
        }

        return null;
    }
}

internal sealed class DivinaManifestCheck : ICheck
{
    public string Id => "divina.manifest";
    public string Title => "Comics link a DiViNa manifest that validates, answers its exact media type and carries validators";
    public string SpecReference => "7.2.1, 7.1.14";

    public async Task<CheckOutcome> RunAsync(CheckContext context, CancellationToken cancellationToken)
    {
        var (uri, _, error) = await Divina.LinksAsync(context, cancellationToken);
        if (uri is null)
        {
            return error is null ? Opds.Skip("No publication links a DiViNa manifest.") : CheckOutcome.Fail(error);
        }

        var (manifest, problem) = await Divina.FetchAsync(context, uri, cancellationToken);
        if (manifest is null)
        {
            return CheckOutcome.Fail(problem!);
        }

        using (manifest)
        {
            var outcome = await Conditional.CheckAsync(context, uri, Divina.MediaType, cancellationToken);
            return outcome.Status == CheckStatus.Passed
                ? new CheckOutcome(CheckStatus.Passed, $"{Divina.ReadingOrder(manifest).Count} pages described.")
                : outcome;
        }
    }
}

internal sealed class DivinaPageCheck : ICheck
{
    public string Id => "divina.pages";
    public string Title => "Pages match their manifest entry, carry validators, answer 304 and honour maxWidth";
    public string SpecReference => "7.2.5, 7.2.6, 7.2.7";

    public async Task<CheckOutcome> RunAsync(CheckContext context, CancellationToken cancellationToken)
    {
        var (uri, _, error) = await Divina.LinksAsync(context, cancellationToken);
        if (uri is null)
        {
            return error is null ? Opds.Skip("No publication links a DiViNa manifest.") : CheckOutcome.Fail(error);
        }

        var (manifest, problem) = await Divina.FetchAsync(context, uri, cancellationToken);
        if (manifest is null)
        {
            return CheckOutcome.Fail(problem!);
        }

        using (manifest)
        {
            var item = Divina.ReadingOrder(manifest)[0];
            var page = Opds.Resolve(uri, item)!;
            return await PageProblemAsync(context, page, item, cancellationToken) is { } pageProblem
                ? CheckOutcome.Fail(pageProblem)
                : await Conditional.CheckAsync(context, page, null, cancellationToken) is { Status: not CheckStatus.Passed } failed
                    ? failed
                    : await ResizeOutcomeAsync(context, page, Opds.Number(item, "width")!.Value, cancellationToken);
        }
    }

    private static async Task<string?> PageProblemAsync(CheckContext context, Uri page, JsonElement item, CancellationToken cancellationToken)
    {
        var fetched = await Opds.FetchAsync(context, page, cancellationToken);
        if (fetched.Status != HttpStatusCode.OK)
        {
            return $"{page} returned {(int)fetched.Status}.";
        }

        if (!string.Equals(fetched.MediaType, Opds.Text(item, "type"), StringComparison.OrdinalIgnoreCase))
        {
            return $"{page} has Content-Type {fetched.MediaType}, but the manifest says {Opds.Text(item, "type")}.";
        }

        var size = Divina.Dimensions(fetched.Body);
        return size is { } s && (s.Width != Opds.Number(item, "width") || s.Height != Opds.Number(item, "height"))
            ? $"{page} is {s.Width}x{s.Height}, but the manifest says {Opds.Number(item, "width")}x{Opds.Number(item, "height")}."
            : null;
    }

    private static async Task<CheckOutcome> ResizeOutcomeAsync(CheckContext context, Uri page, int width, CancellationToken cancellationToken)
    {
        if (width <= Divina.MaxWidthProbe)
        {
            return new CheckOutcome(CheckStatus.Passed, "The first page is too narrow to test maxWidth.");
        }

        var resized = new UriBuilder(page) { Query = "maxWidth=" + Divina.MaxWidthProbe }.Uri;
        var fetched = await Opds.FetchAsync(context, resized, cancellationToken);
        if (fetched.Status != HttpStatusCode.OK || fetched.Headers.ETag is null)
        {
            return CheckOutcome.Fail($"{resized} returned {(int)fetched.Status} or lacks an ETag.");
        }

        return Divina.Dimensions(fetched.Body) is { } size && size.Width > Divina.MaxWidthProbe
            ? CheckOutcome.Fail($"{resized} is {size.Width} pixels wide.")
            : CheckOutcome.Pass();
    }
}

internal sealed class DivinaSampleCheck : ICheck
{
    private const int SamplePages = 10;

    public string Id => "divina.sample";
    public string Title => "The comic sample is a DiViNa manifest listing the first pages";
    public string SpecReference => "7.1.12, 7.2.1";

    public async Task<CheckOutcome> RunAsync(CheckContext context, CancellationToken cancellationToken)
    {
        var (uri, sample, error) = await Divina.LinksAsync(context, cancellationToken);
        if (uri is null || sample is null)
        {
            return error is null ? Opds.Skip("No publication links a DiViNa sample.") : CheckOutcome.Fail(error);
        }

        var (full, problem) = await Divina.FetchAsync(context, uri, cancellationToken);
        if (full is null)
        {
            return CheckOutcome.Fail(problem!);
        }

        var (preview, sampleProblem) = await Divina.FetchAsync(context, sample, cancellationToken);
        using (full)
        using (preview)
        {
            if (preview is null)
            {
                return CheckOutcome.Fail(sampleProblem!);
            }

            var expected = Divina.ReadingOrder(full).Take(SamplePages).Select(i => Opds.Text(i, "href")).ToList();
            var actual = Divina.ReadingOrder(preview).Select(i => Opds.Text(i, "href")).ToList();
            return expected.SequenceEqual(actual, StringComparer.Ordinal)
                ? CheckOutcome.Pass()
                : CheckOutcome.Fail($"{sample} lists {actual.Count} pages; expected the first {expected.Count} of the full manifest.");
        }
    }
}
