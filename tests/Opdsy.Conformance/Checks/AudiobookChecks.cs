using System.IO.Compression;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;

namespace Opdsy.Conformance.Checks;

internal static class Audiobooks
{
    public const string MediaType = "application/audiobook+json";
    public const string PackageType = "application/audiobook+zip";
    public const string Profile = "https://readium.org/webpub-manifest/profiles/audiobook";
    public const string ManifestEntry = "manifest.json";
    public const double SampleSeconds = 300;

    public static bool IsManifestLink(JsonElement link) =>
        string.Equals(Opds.Text(link, "type"), MediaType, StringComparison.OrdinalIgnoreCase) && !Opds.HasRel(link, Divina.SampleRel);

    public static bool IsPackageLink(JsonElement link) =>
        string.Equals(Opds.Text(link, "type"), PackageType, StringComparison.OrdinalIgnoreCase) && Opds.IsAvailable(link);

    public static async Task<(AudiobookLinks? Links, string? Error)> LinksAsync(CheckContext context, Func<IReadOnlyList<JsonElement>, bool> predicate, CancellationToken cancellationToken)
    {
        var (document, self, error) = await Opds.FirstPublicationAsync(context, p => predicate([.. Opds.Links(p)]), cancellationToken);
        if (document is null)
        {
            return (null, error);
        }

        using (document)
        {
            var links = Opds.Links(document.RootElement).ToList();
            var manifest = links.Where(IsManifestLink).Select(l => Opds.Resolve(self!, l)).FirstOrDefault();
            var sample = links.Where(l => Opds.HasRel(l, Divina.SampleRel) && string.Equals(Opds.Text(l, "type"), MediaType, StringComparison.OrdinalIgnoreCase)).Select(l => Opds.Resolve(self!, l)).FirstOrDefault();
            var package = links.Where(IsPackageLink).Select(l => (JsonElement?)l).FirstOrDefault();
            return manifest is null
                ? (null, $"{self} lists an audiobook link without a usable href.")
                : (new AudiobookLinks(manifest, sample, package is { } p ? Opds.Resolve(self!, p) : null, package is { } q ? IndirectTypes(q) : []), null);
        }
    }

    public static async Task<(JsonDocument? Manifest, string? Error)> FetchAsync(CheckContext context, Uri uri, CancellationToken cancellationToken)
    {
        var fetched = await Opds.FetchAsync(context, uri, cancellationToken, r => r.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue(MediaType)));
        if (fetched.Status != HttpStatusCode.OK)
        {
            return (null, $"{uri} returned {(int)fetched.Status} for Accept: {MediaType}.");
        }

        return !string.Equals(fetched.MediaType, MediaType, StringComparison.OrdinalIgnoreCase)
            ? (null, $"{uri} has Content-Type {fetched.MediaType}, expected {MediaType}.")
            : await ValidateAsync(context, uri.ToString(), fetched.Text, cancellationToken);
    }

    public static async Task<(JsonDocument? Manifest, string? Error)> ValidateAsync(CheckContext context, string source, string json, CancellationToken cancellationToken)
    {
        var schema = await context.Schemas.LoadAsync(Divina.ManifestSchema, cancellationToken);
        var errors = schema.Validate(json);
        if (errors.Count > 0)
        {
            return (null, $"{source} is not a valid Readium Web Publication Manifest: " + string.Join("; ", errors.Take(5).Select(e => $"{e.Path} {e.Kind}")));
        }

        JsonDocument? document = JsonDocument.Parse(json);
        try
        {
            if (Problem(source, document.RootElement) is { } problem)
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

    public static double Duration(JsonElement element) =>
        element.TryGetProperty("duration", out var value) && value.ValueKind == JsonValueKind.Number ? value.GetDouble() : 0;

    private static string[] IndirectTypes(JsonElement link) =>
        link.TryGetProperty("properties", out var properties)
        && properties.TryGetProperty("indirectAcquisition", out var indirect)
        && indirect.ValueKind == JsonValueKind.Array
            ? [.. indirect.EnumerateArray().Select(i => Opds.Text(i, "type")).OfType<string>()]
            : [];

    private static string? Problem(string source, JsonElement root)
    {
        var metadata = root.GetProperty("metadata");
        var conforms = metadata.TryGetProperty("conformsTo", out var value)
            && (value.ValueKind == JsonValueKind.Array
                ? value.EnumerateArray().Any(v => v.GetString() == Profile)
                : value.GetString() == Profile);
        if (!conforms)
        {
            return $"{source} does not declare conformsTo {Profile}.";
        }

        var items = Opds.Collection(root, "readingOrder").ToList();
        if (items.Count == 0)
        {
            return $"{source} has an empty readingOrder.";
        }

        if (items.Any(i => Opds.Text(i, "type")?.StartsWith("audio/", StringComparison.OrdinalIgnoreCase) != true || Opds.Text(i, "href") is null || Duration(i) is not > 0))
        {
            return $"{source} has a readingOrder item without an audio type, href and duration.";
        }

        var total = items.Sum(Duration);
        return Math.Abs(Duration(metadata) - total) > 1
            ? $"{source} declares a duration of {Duration(metadata)} seconds, but its readingOrder adds up to {total}."
            : null;
    }
}

internal sealed record AudiobookLinks(Uri Manifest, Uri? Sample, Uri? Package, IReadOnlyList<string> PackageContents);

internal sealed class AudiobookManifestCheck : ICheck
{
    public string Id => "audiobook.manifest";
    public string Title => "Audiobooks link a Readium audiobook manifest that validates, answers only its exact media type and carries validators";
    public string SpecReference => "7.3.3, 7.1.10";

    public async Task<CheckOutcome> RunAsync(CheckContext context, CancellationToken cancellationToken)
    {
        var (links, error) = await Audiobooks.LinksAsync(context, l => l.Any(Audiobooks.IsManifestLink), cancellationToken);
        if (links is null)
        {
            return error is null ? Opds.Skip("No publication links an audiobook manifest.") : CheckOutcome.Fail(error);
        }

        var (manifest, problem) = await Audiobooks.FetchAsync(context, links.Manifest, cancellationToken);
        if (manifest is null)
        {
            return CheckOutcome.Fail(problem!);
        }

        using (manifest)
        {
            var html = await Opds.FetchAsync(context, links.Manifest, cancellationToken, r => r.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("text/html")));
            if (html.Status != HttpStatusCode.NotAcceptable)
            {
                return CheckOutcome.Fail($"{links.Manifest} returned {(int)html.Status} for Accept: text/html, expected 406.");
            }

            var outcome = await Conditional.CheckAsync(context, links.Manifest, Audiobooks.MediaType, cancellationToken);
            if (outcome.Status != CheckStatus.Passed)
            {
                return outcome;
            }

            var (chapters, chapterProblem) = await ChaptersAsync(context, cancellationToken);
            return chapterProblem is null
                ? new CheckOutcome(CheckStatus.Passed, $"{Audiobooks.ReadingOrder(manifest).Count} tracks described{chapters}.")
                : CheckOutcome.Fail(chapterProblem);
        }
    }

    private static async Task<(string Summary, string? Problem)> ChaptersAsync(CheckContext context, CancellationToken cancellationToken)
    {
        var (single, error) = await Audiobooks.LinksAsync(context, l => l.Any(Audiobooks.IsManifestLink) && l.Count(IsTrack) == 1, cancellationToken);
        if (single is null)
        {
            return (string.Empty, error);
        }

        var (manifest, problem) = await Audiobooks.FetchAsync(context, single.Manifest, cancellationToken);
        using (manifest)
        {
            return manifest is null
                ? (string.Empty, problem)
                : ($"; a single-file audiobook has {Opds.Collection(manifest.RootElement, "toc").Count()} table of contents entries", null);
        }
    }

    private static bool IsTrack(JsonElement link) =>
        Opds.HasRel(link, Opds.OpenAccess) && Opds.Text(link, "type")?.StartsWith("audio/", StringComparison.OrdinalIgnoreCase) == true;
}

internal sealed class AudiobookTrackCheck : ICheck
{
    public string Id => "audiobook.tracks";
    public string Title => "Audiobook tracks stream with their audio media type, validators, byte ranges and 416 for unsatisfiable ranges";
    public string SpecReference => "7.3.4, 7.1.18";

    public async Task<CheckOutcome> RunAsync(CheckContext context, CancellationToken cancellationToken)
    {
        var (links, error) = await Audiobooks.LinksAsync(context, l => l.Any(Audiobooks.IsManifestLink), cancellationToken);
        if (links is null)
        {
            return error is null ? Opds.Skip("No publication links an audiobook manifest.") : CheckOutcome.Fail(error);
        }

        var (manifest, problem) = await Audiobooks.FetchAsync(context, links.Manifest, cancellationToken);
        if (manifest is null)
        {
            return CheckOutcome.Fail(problem!);
        }

        using (manifest)
        {
            var item = Audiobooks.ReadingOrder(manifest)[^1];
            var track = Opds.Resolve(links.Manifest, item)!;
            var partial = await Opds.FetchAsync(context, track, cancellationToken, r => r.Headers.Range = new RangeHeaderValue(10, 19));
            if (partial.Status != HttpStatusCode.PartialContent || partial.Body.Length != 10 || partial.ContentHeaders.ContentRange?.Length is not { } length)
            {
                return CheckOutcome.Fail($"{track} returned {(int)partial.Status} with {partial.Body.Length} bytes for bytes=10-19.");
            }

            if (!string.Equals(partial.MediaType, Opds.Text(item, "type"), StringComparison.OrdinalIgnoreCase))
            {
                return CheckOutcome.Fail($"{track} has Content-Type {partial.MediaType}, but the manifest says {Opds.Text(item, "type")}.");
            }

            if (partial.Headers.ETag is null || partial.ContentHeaders.LastModified is null)
            {
                return CheckOutcome.Fail($"{track} lacks ETag or Last-Modified on a partial response.");
            }

            var beyond = await Opds.FetchAsync(context, track, cancellationToken, r => r.Headers.Range = new RangeHeaderValue(length + 10, null));
            return beyond.Status == HttpStatusCode.RequestedRangeNotSatisfiable
                ? CheckOutcome.Pass()
                : CheckOutcome.Fail($"{track} returned {(int)beyond.Status} for a range beyond its {length} bytes, expected 416.");
        }
    }
}

internal sealed class AudiobookPackageCheck : ICheck
{
    public string Id => "audiobook.package";
    public string Title => "Packaged audiobooks are stored ZIPs with a valid manifest, describe their contents and resume byte for byte";
    public string SpecReference => "7.3.6, 7.1.9, 7.1.18";

    public async Task<CheckOutcome> RunAsync(CheckContext context, CancellationToken cancellationToken)
    {
        var (links, error) = await Audiobooks.LinksAsync(context, l => l.Any(Audiobooks.IsPackageLink), cancellationToken);
        if (links?.Package is not { } uri)
        {
            return error is null ? Opds.Skip("No publication links a packaged audiobook.") : CheckOutcome.Fail(error);
        }

        var full = await Opds.FetchAsync(context, uri, cancellationToken);
        if (full.Status != HttpStatusCode.OK || !string.Equals(full.MediaType, Audiobooks.PackageType, StringComparison.OrdinalIgnoreCase) || full.CachingProblem() is not null)
        {
            return CheckOutcome.Fail($"{uri} returned {(int)full.Status} {full.MediaType}; expected 200 {Audiobooks.PackageType} with validators. {full.CachingProblem()}".TrimEnd());
        }

        if (await ContentProblemAsync(context, links, full.Body, cancellationToken) is { } problem)
        {
            return CheckOutcome.Fail(problem);
        }

        var middle = full.Body.Length / 2;
        var resumed = await Opds.FetchAsync(context, uri, cancellationToken, r =>
        {
            r.Headers.Range = new RangeHeaderValue(middle, null);
            r.Headers.IfRange = new RangeConditionHeaderValue(full.Headers.ETag!);
        });
        if (resumed.Status != HttpStatusCode.PartialContent || !resumed.Body.AsSpan().SequenceEqual(full.Body.AsSpan(middle)))
        {
            return CheckOutcome.Fail($"Resuming {uri} from byte {middle} returned {(int)resumed.Status} with {resumed.Body.Length} bytes that do not match the full download.");
        }

        var beyond = await Opds.FetchAsync(context, uri, cancellationToken, r => r.Headers.Range = new RangeHeaderValue(full.Body.Length + 10, null));
        return beyond.Status == HttpStatusCode.RequestedRangeNotSatisfiable
            ? new CheckOutcome(CheckStatus.Passed, $"{full.Body.Length} bytes; resumed from byte {middle}.")
            : CheckOutcome.Fail($"{uri} returned {(int)beyond.Status} for a range beyond its end, expected 416.");
    }

    private static async Task<string?> ContentProblemAsync(CheckContext context, AudiobookLinks links, byte[] body, CancellationToken cancellationToken)
    {
        await using var zip = new ZipArchive(new MemoryStream(body), ZipArchiveMode.Read);
        if (zip.Entries.Any(e => e.CompressedLength != e.Length))
        {
            return $"{links.Package} has compressed entries; audiobook packages must be stored.";
        }

        if (zip.GetEntry(Audiobooks.ManifestEntry) is not { } entry)
        {
            return $"{links.Package} has no {Audiobooks.ManifestEntry}.";
        }

        string json;
        await using (var stream = await entry.OpenAsync(cancellationToken))
        using (var reader = new StreamReader(stream))
        {
            json = await reader.ReadToEndAsync(cancellationToken);
        }

        var (manifest, problem) = await Audiobooks.ValidateAsync(context, $"{links.Package} {Audiobooks.ManifestEntry}", json, cancellationToken);
        if (manifest is null)
        {
            return problem;
        }

        using (manifest)
        {
            var items = Audiobooks.ReadingOrder(manifest);
            var missing = items.Select(i => Uri.UnescapeDataString(Opds.Text(i, "href")!)).FirstOrDefault(h => zip.GetEntry(h) is null);
            if (missing is not null)
            {
                return $"{links.Package} lists {missing} in its readingOrder but has no such entry.";
            }

            var types = items.Select(i => Opds.Text(i, "type")!).Distinct(StringComparer.OrdinalIgnoreCase);
            return types.All(t => links.PackageContents.Contains(t, StringComparer.OrdinalIgnoreCase))
                ? null
                : $"The package link's indirectAcquisition does not describe every track type ({string.Join(", ", types)}).";
        }
    }
}

internal sealed class AudiobookSampleCheck : ICheck
{
    public string Id => "audiobook.sample";
    public string Title => "The audiobook sample is a valid audiobook manifest covering at most the first five minutes, with playable tracks";
    public string SpecReference => "7.1.12, 7.3.3";

    public async Task<CheckOutcome> RunAsync(CheckContext context, CancellationToken cancellationToken)
    {
        var (links, error) = await Audiobooks.LinksAsync(context, l => l.Any(i => Opds.HasRel(i, Divina.SampleRel) && string.Equals(Opds.Text(i, "type"), Audiobooks.MediaType, StringComparison.OrdinalIgnoreCase)), cancellationToken);
        if (links?.Sample is not { } sample)
        {
            return error is null ? Opds.Skip("No publication links an audiobook sample.") : CheckOutcome.Fail(error);
        }

        var (full, problem) = await Audiobooks.FetchAsync(context, links.Manifest, cancellationToken);
        if (full is null)
        {
            return CheckOutcome.Fail(problem!);
        }

        var (preview, sampleProblem) = await Audiobooks.FetchAsync(context, sample, cancellationToken);
        using (full)
        using (preview)
        {
            if (preview is null)
            {
                return CheckOutcome.Fail(sampleProblem!);
            }

            var expected = Math.Min(Audiobooks.SampleSeconds, Audiobooks.Duration(full.RootElement.GetProperty("metadata")));
            var actual = Audiobooks.Duration(preview.RootElement.GetProperty("metadata"));
            if (actual > expected + 1 || actual < expected - 1)
            {
                return CheckOutcome.Fail($"{sample} lasts {actual} seconds; expected about {expected}.");
            }

            var last = Audiobooks.ReadingOrder(preview)[^1];
            var track = Opds.Resolve(sample, last)!;
            var head = await Opds.FetchAsync(context, track, cancellationToken, r => r.Headers.Range = new RangeHeaderValue(0, 9));
            return head.Status is HttpStatusCode.OK or HttpStatusCode.PartialContent && string.Equals(head.MediaType, Opds.Text(last, "type"), StringComparison.OrdinalIgnoreCase)
                ? new CheckOutcome(CheckStatus.Passed, $"{actual:0.#} seconds across {Audiobooks.ReadingOrder(preview).Count} tracks.")
                : CheckOutcome.Fail($"{track} returned {(int)head.Status} {head.MediaType}.");
        }
    }
}
