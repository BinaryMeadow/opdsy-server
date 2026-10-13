using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

var options = LoadOptions.Parse(args);
if (options is null)
{
    await Console.Error.WriteLineAsync(LoadOptions.Usage);
    return 2;
}

var password = Environment.GetEnvironmentVariable("OPDSY_LOAD_PASSWORD");
if (string.IsNullOrEmpty(password))
{
    await Console.Error.WriteLineAsync("Set OPDSY_LOAD_PASSWORD to the password of --user.");
    return 2;
}

using var handler = new SocketsHttpHandler
{
    MaxConnectionsPerServer = Math.Max(options.VirtualUsers, 1) * 2,
    PooledConnectionLifetime = TimeSpan.FromMinutes(10),
    AutomaticDecompression = DecompressionMethods.None,
};
using var client = new HttpClient(handler) { BaseAddress = options.Url, Timeout = TimeSpan.FromSeconds(60) };
client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes($"{options.User}:{password}")));
client.DefaultRequestHeaders.UserAgent.ParseAdd("opdsy-load-test/1.0");

if (options.WaitFor is { } expected)
{
    var elapsed = await Discovery.WaitForAsync(client, expected, options.WaitTimeout);
    if (elapsed is null)
    {
        await Console.Error.WriteLineAsync($"The library did not reach {expected} publications within {options.WaitTimeout}.");
        return 1;
    }

    await Console.Out.WriteLineAsync(string.Create(CultureInfo.InvariantCulture, $"Scanned {expected} publications after {elapsed.Value.TotalSeconds:F1} s."));
    if (options.Duration == TimeSpan.Zero)
    {
        return 0;
    }
}

var targets = await Discovery.DiscoverAsync(client, options);
await Console.Out.WriteLineAsync($"Discovered {targets.FeedPages} feed pages, {targets.Publications.Count} publications, {targets.Facets.Count} facets, {targets.Pages.Count} comic pages and {targets.Downloads.Count} downloads.");
var scenarios = Scenarios.Build(targets, options.Scenarios);
if (scenarios.Count == 0)
{
    await Console.Error.WriteLineAsync("No scenario has targets to request.");
    return 1;
}

if (options.Warmup > TimeSpan.Zero)
{
    await Runner.RunAsync(client, scenarios, options.VirtualUsers, options.Warmup);
}

var results = await Runner.RunAsync(client, scenarios, options.VirtualUsers, options.Duration);
var report = Report.Render(results, options);
await Console.Out.WriteLineAsync(report);
if (options.JsonPath is { } jsonPath)
{
    await File.WriteAllTextAsync(jsonPath, Report.Json(results, options));
}

return results.Values.Sum(r => r.Errors) * 100.0 > results.Values.Sum(r => r.Count) * options.MaxErrorPercent ? 1 : 0;

internal sealed record LoadOptions(Uri Url, string User, int VirtualUsers, TimeSpan Duration, TimeSpan Warmup, int? WaitFor, TimeSpan WaitTimeout, IReadOnlySet<string> Scenarios, string? JsonPath, double MaxErrorPercent, int MaxWidth)
{
    public const string Usage = """
        Usage: dotnet run build/load-test.cs -- --url <base url> --user <name> [options]
          --vus <n>             concurrent virtual users (default 8)
          --duration <time>     measured run time, for example 60s or 2m (default 60s, 0 to only wait)
          --warmup <time>       unmeasured warm-up before the run (default 10s)
          --scenarios <list>    comma-separated: browse,search,facets,publication,cover,page,download,progression (default all)
          --wait-for <n>        first wait until the libraries hold n publications and print the time taken
          --wait-timeout <time> how long to wait (default 60m)
          --max-width <px>      maxWidth for comic pages (default 1024)
          --max-errors <pct>    exit with 1 when more requests than this fail (default 1)
          --json <file>         also write the results as JSON
        The password is read from OPDSY_LOAD_PASSWORD.
        """;

    public static readonly string[] AllScenarios = ["browse", "search", "facets", "publication", "cover", "page", "download", "progression"];

    public static LoadOptions? Parse(string[] args)
    {
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        for (var i = 0; i + 1 < args.Length; i += 2)
        {
            if (!args[i].StartsWith("--", StringComparison.Ordinal))
            {
                return null;
            }

            values[args[i][2..]] = args[i + 1];
        }

        if (args.Length % 2 != 0 || !values.TryGetValue("url", out var url) || !values.TryGetValue("user", out var user) || !Uri.TryCreate(url, UriKind.Absolute, out var uri))
        {
            return null;
        }

        var scenarios = values.TryGetValue("scenarios", out var list) && list != "all"
            ? list.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToHashSet(StringComparer.Ordinal)
            : AllScenarios.ToHashSet(StringComparer.Ordinal);
        if (!scenarios.IsSubsetOf(AllScenarios))
        {
            return null;
        }

        return new LoadOptions(
            uri,
            user,
            Number(values, "vus", 8),
            Time(values, "duration", TimeSpan.FromSeconds(60)),
            Time(values, "warmup", TimeSpan.FromSeconds(10)),
            values.ContainsKey("wait-for") ? Number(values, "wait-for", 0) : null,
            Time(values, "wait-timeout", TimeSpan.FromMinutes(60)),
            scenarios,
            values.GetValueOrDefault("json"),
            values.TryGetValue("max-errors", out var maxErrors) ? double.Parse(maxErrors, CultureInfo.InvariantCulture) : 1,
            Number(values, "max-width", 1024));
    }

    private static int Number(Dictionary<string, string> values, string key, int fallback) =>
        values.TryGetValue(key, out var raw) ? int.Parse(raw, CultureInfo.InvariantCulture) : fallback;

    private static TimeSpan Time(Dictionary<string, string> values, string key, TimeSpan fallback)
    {
        if (!values.TryGetValue(key, out var raw))
        {
            return fallback;
        }

        var unit = raw[^1];
        var amount = double.Parse(char.IsDigit(unit) ? raw : raw[..^1], CultureInfo.InvariantCulture);
        return unit switch
        {
            'm' => TimeSpan.FromMinutes(amount),
            'h' => TimeSpan.FromHours(amount),
            _ => TimeSpan.FromSeconds(amount),
        };
    }
}

internal sealed record Targets(
    List<string> FeedPageUrls,
    List<string> Facets,
    List<string> Publications,
    List<string> Covers,
    List<string> Pages,
    List<string> Downloads,
    List<string> Progressions,
    List<string> SearchTerms)
{
    public int FeedPages => FeedPageUrls.Count;
}

internal static class Discovery
{
    public const string OpdsJson = "application/opds+json";
    public const string Divina = "application/divina+json";
    public const string ProgressionType = "application/opds-progression+json";
    private const string ProgressionRel = "http://opds-spec.org/progression";
    private const int SampledPages = 25;

    public static async Task<TimeSpan?> WaitForAsync(HttpClient client, int expected, TimeSpan timeout)
    {
        var clock = Stopwatch.StartNew();
        var last = -1;
        while (clock.Elapsed < timeout)
        {
            var total = await TotalAsync(client);
            if (total >= expected)
            {
                return clock.Elapsed;
            }

            if (total != last && total > 0)
            {
                await Console.Out.WriteLineAsync(string.Create(CultureInfo.InvariantCulture, $"  {clock.Elapsed.TotalSeconds,7:F1} s: {total} publications"));
                last = total;
            }

            await Task.Delay(TimeSpan.FromSeconds(total > 0 ? 2 : 0.5));
        }

        return null;
    }

    public static async Task<Targets> DiscoverAsync(HttpClient client, LoadOptions options)
    {
        var targets = new Targets([], [], [], [], [], [], [], ["harbour", "lantern", "silent", "mercer", "chronicles", "garden", "fitzgerald", "history"]);
        using var libraries = await GetJsonAsync(client, "/opds/v2/libraries", OpdsJson);
        foreach (var entry in Collection(libraries.RootElement, "navigation"))
        {
            var href = Href(entry);
            var count = entry.TryGetProperty("properties", out var p) && p.TryGetProperty("numberOfItems", out var n) ? n.GetInt32() : 0;
            if (href is null || count == 0)
            {
                continue;
            }

            await SampleLibraryAsync(client, href, count, targets, options);
        }

        return targets;
    }

    private static async Task SampleLibraryAsync(HttpClient client, string href, int count, Targets targets, LoadOptions options)
    {
        using var first = await GetJsonAsync(client, href, OpdsJson);
        var perPage = first.RootElement.GetProperty("metadata").TryGetProperty("itemsPerPage", out var ipp) ? ipp.GetInt32() : 50;
        var lastPage = Math.Max(1, (count + perPage - 1) / perPage);
        foreach (var group in Collection(first.RootElement, "facets"))
        {
            targets.Facets.AddRange(Collection(group, "links").Select(Href).OfType<string>());
        }

        var separator = href.Contains('?', StringComparison.Ordinal) ? '&' : '?';
        targets.FeedPageUrls.AddRange(Enumerable.Range(1, lastPage).Select(page => string.Create(CultureInfo.InvariantCulture, $"{href}{separator}page={page}")));
        var sampled = Enumerable.Range(0, Math.Min(SampledPages, lastPage)).Select(i => 1 + (int)((long)i * lastPage / Math.Min(SampledPages, lastPage))).Distinct();
        foreach (var page in sampled)
        {
            using var feed = await GetJsonAsync(client, string.Create(CultureInfo.InvariantCulture, $"{href}{separator}page={page}"), OpdsJson);
            foreach (var publication in Collection(feed.RootElement, "publications"))
            {
                await AddPublicationAsync(client, publication, targets, options);
            }
        }
    }

    private static async Task AddPublicationAsync(HttpClient client, JsonElement publication, Targets targets, LoadOptions options)
    {
        var links = Collection(publication, "links").ToList();
        if (links.Find(l => HasRel(l, "self")) is { ValueKind: JsonValueKind.Object } self && Href(self) is { } selfHref)
        {
            targets.Publications.Add(selfHref);
        }

        if (links.Find(l => HasRel(l, ProgressionRel)) is { ValueKind: JsonValueKind.Object } progression && Href(progression) is { } progressionHref)
        {
            targets.Progressions.Add(progressionHref);
        }

        if (Collection(publication, "images").Select(Href).OfType<string>().FirstOrDefault() is { } cover)
        {
            targets.Covers.Add(cover);
        }

        foreach (var link in links.Where(l => l.TryGetProperty("rel", out _) && Rels(l).Any(r => r.StartsWith("http://opds-spec.org/acquisition", StringComparison.Ordinal))))
        {
            var type = link.TryGetProperty("type", out var t) ? t.GetString() : null;
            if (string.Equals(type, Divina, StringComparison.Ordinal) && targets.Pages.Count < 2000 && Href(link) is { } manifest)
            {
                await AddPagesAsync(client, manifest, targets, options);
            }
            else if (type is "application/epub+zip" or "application/vnd.comicbook+zip" && Href(link) is { } download)
            {
                targets.Downloads.Add(download);
            }
        }
    }

    private static async Task AddPagesAsync(HttpClient client, string manifest, Targets targets, LoadOptions options)
    {
        using var document = await GetJsonAsync(client, manifest, Divina);
        foreach (var item in Collection(document.RootElement, "readingOrder"))
        {
            if (Href(item) is { } page)
            {
                var separator = page.Contains('?', StringComparison.Ordinal) ? '&' : '?';
                targets.Pages.Add(string.Create(CultureInfo.InvariantCulture, $"{page}{separator}maxWidth={options.MaxWidth}"));
            }
        }
    }

    private static async Task<int> TotalAsync(HttpClient client)
    {
        try
        {
            using var libraries = await GetJsonAsync(client, "/opds/v2/libraries", OpdsJson);
            return Collection(libraries.RootElement, "navigation")
                .Sum(e => e.TryGetProperty("properties", out var p) && p.TryGetProperty("numberOfItems", out var n) ? n.GetInt32() : 0);
        }
        catch (HttpRequestException)
        {
            return 0;
        }
        catch (TaskCanceledException)
        {
            return 0;
        }
    }

    public static async Task<JsonDocument> GetJsonAsync(HttpClient client, string url, string accept)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue(accept));
        using var response = await client.SendAsync(request);
        response.EnsureSuccessStatusCode();
        await using var stream = await response.Content.ReadAsStreamAsync();
        return await JsonDocument.ParseAsync(stream);
    }

    private static IEnumerable<JsonElement> Collection(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Array
            ? value.EnumerateArray()
            : Array.Empty<JsonElement>();

    private static string? Href(JsonElement element) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty("href", out var href) ? href.GetString() : null;

    private static IEnumerable<string> Rels(JsonElement link) =>
        link.GetProperty("rel") switch
        {
            { ValueKind: JsonValueKind.String } single => [single.GetString()!],
            { ValueKind: JsonValueKind.Array } many => many.EnumerateArray().Select(r => r.GetString() ?? string.Empty),
            _ => [],
        };

    private static bool HasRel(JsonElement link, string rel) => link.TryGetProperty("rel", out _) && Rels(link).Contains(rel, StringComparer.Ordinal);
}

internal sealed record Scenario(string Name, int Weight, Func<HttpRequestMessage> Request);

internal static class Scenarios
{
    public static List<Scenario> Build(Targets targets, IReadOnlySet<string> enabled)
    {
        var all = new List<Scenario>();
        Add(all, enabled, "browse", 30, targets.FeedPageUrls, url => Get(url, Discovery.OpdsJson));
        Add(all, enabled, "search", 10, targets.SearchTerms, term => Get("/opds/v2/search?query=" + Uri.EscapeDataString(term), Discovery.OpdsJson));
        Add(all, enabled, "facets", 10, targets.Facets, url => Get(url, Discovery.OpdsJson));
        Add(all, enabled, "publication", 15, targets.Publications, url => Get(url, "application/opds-publication+json"));
        Add(all, enabled, "cover", 15, targets.Covers, url => Get(url, "image/*"));
        Add(all, enabled, "page", 10, targets.Pages, url => Get(url, "image/*"));
        Add(all, enabled, "download", 5, targets.Downloads, url => Get(url, "*/*"));
        Add(all, enabled, "progression", 5, targets.Progressions, Put);
        return all;
    }

    private static void Add(List<Scenario> all, IReadOnlySet<string> enabled, string name, int weight, List<string> pool, Func<string, HttpRequestMessage> build)
    {
        if (enabled.Contains(name) && pool.Count > 0)
        {
            all.Add(new Scenario(name, weight, () => build(pool[RandomNumberGenerator.GetInt32(pool.Count)])));
        }
    }

    private static HttpRequestMessage Get(string url, string accept)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Accept.ParseAdd(accept);
        return request;
    }

    private static HttpRequestMessage Put(string url)
    {
        var body = Report.Write(w =>
        {
            w.WriteString("modified", DateTimeOffset.UtcNow.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture));
            w.WriteNumber("progression", RandomNumberGenerator.GetInt32(10_001) / 10_000.0);
            w.WriteStartObject("device");
            w.WriteString("id", "urn:uuid:0b6f3c1e-5d2a-4e8f-9c7b-1a2d3e4f5a6b");
            w.WriteString("name", "OPDSy load test");
            w.WriteEndObject();
        });
        var request = new HttpRequestMessage(HttpMethod.Put, url) { Content = new StringContent(body, Encoding.UTF8) };
        request.Content.Headers.ContentType = new MediaTypeHeaderValue(Discovery.ProgressionType);
        request.Headers.Accept.ParseAdd(Discovery.ProgressionType);
        return request;
    }
}

internal sealed class ScenarioResult
{
    private readonly ConcurrentBag<double> latencies = [];
    private int errors;
    private long bytes;

    public int Count => latencies.Count;

    public int Errors => errors;

    public long Bytes => Interlocked.Read(ref bytes);

    public ConcurrentDictionary<int, int> Statuses { get; } = new();

    public void Record(double milliseconds, int status, long size)
    {
        latencies.Add(milliseconds);
        Interlocked.Add(ref bytes, size);
        Statuses.AddOrUpdate(status, 1, (_, c) => c + 1);
        if (status is < 200 or >= 400)
        {
            Interlocked.Increment(ref errors);
        }
    }

    public double Percentile(double p)
    {
        var sorted = latencies.Order().ToArray();
        if (sorted.Length == 0)
        {
            return 0;
        }

        var rank = (int)Math.Ceiling(p / 100 * sorted.Length) - 1;
        return sorted[Math.Clamp(rank, 0, sorted.Length - 1)];
    }
}

internal static class Runner
{
    public static async Task<Dictionary<string, ScenarioResult>> RunAsync(HttpClient client, List<Scenario> scenarios, int virtualUsers, TimeSpan duration)
    {
        var results = scenarios.ToDictionary(s => s.Name, _ => new ScenarioResult(), StringComparer.Ordinal);
        var totalWeight = scenarios.Sum(s => s.Weight);
        var deadline = Stopwatch.GetTimestamp() + (long)(duration.TotalSeconds * Stopwatch.Frequency);
        var users = Enumerable.Range(0, virtualUsers).Select(_ => Task.Run(async () =>
        {
            var buffer = new byte[81920];
            while (Stopwatch.GetTimestamp() < deadline)
            {
                var scenario = Pick(scenarios, totalWeight);
                await SendAsync(client, scenario, results[scenario.Name], buffer);
            }
        }));
        await Task.WhenAll(users);
        return results;
    }

    private static Scenario Pick(List<Scenario> scenarios, int totalWeight)
    {
        var roll = RandomNumberGenerator.GetInt32(totalWeight);
        foreach (var scenario in scenarios)
        {
            roll -= scenario.Weight;
            if (roll < 0)
            {
                return scenario;
            }
        }

        return scenarios[^1];
    }

    private static async Task SendAsync(HttpClient client, Scenario scenario, ScenarioResult result, byte[] buffer)
    {
        using var request = scenario.Request();
        var start = Stopwatch.GetTimestamp();
        try
        {
            using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead);
            await using var stream = await response.Content.ReadAsStreamAsync();
            long size = 0;
            int read;
            while ((read = await stream.ReadAsync(buffer)) > 0)
            {
                size += read;
            }

            result.Record(Stopwatch.GetElapsedTime(start).TotalMilliseconds, (int)response.StatusCode, size);
        }
        catch (HttpRequestException)
        {
            result.Record(Stopwatch.GetElapsedTime(start).TotalMilliseconds, 0, 0);
        }
        catch (TaskCanceledException)
        {
            result.Record(Stopwatch.GetElapsedTime(start).TotalMilliseconds, 0, 0);
        }
    }
}

internal static class Report
{
    public static string Render(Dictionary<string, ScenarioResult> results, LoadOptions options)
    {
        var seconds = options.Duration.TotalSeconds;
        var text = new StringBuilder();
        text.AppendLine(CultureInfo.InvariantCulture, $"{options.VirtualUsers} virtual users for {seconds:F0} s against {options.Url}");
        text.AppendLine("| Scenario | Requests | Requests/s | p50 ms | p95 ms | p99 ms | Errors | Statuses |");
        text.AppendLine("| --- | --: | --: | --: | --: | --: | --: | --- |");
        foreach (var (name, result) in results)
        {
            text.AppendLine(Row(name, result, seconds));
        }

        var count = results.Values.Sum(r => r.Count);
        var errors = results.Values.Sum(r => r.Errors);
        text.AppendLine(CultureInfo.InvariantCulture, $"| total | {count} | {count / seconds:F1} | | | | {Percent(errors, count)} | |");
        return text.ToString();
    }

    public static string Json(Dictionary<string, ScenarioResult> results, LoadOptions options) =>
        Write(w =>
        {
            w.WriteString("url", options.Url.ToString());
            w.WriteNumber("virtualUsers", options.VirtualUsers);
            w.WriteNumber("durationSeconds", options.Duration.TotalSeconds);
            w.WriteStartArray("scenarios");
            foreach (var (name, result) in results)
            {
                w.WriteStartObject();
                w.WriteString("name", name);
                w.WriteNumber("requests", result.Count);
                w.WriteNumber("errors", result.Errors);
                w.WriteNumber("bytes", result.Bytes);
                w.WriteNumber("p50", Math.Round(result.Percentile(50), 1));
                w.WriteNumber("p95", Math.Round(result.Percentile(95), 1));
                w.WriteNumber("p99", Math.Round(result.Percentile(99), 1));
                w.WriteStartObject("statuses");
                foreach (var (status, count) in result.Statuses.OrderBy(s => s.Key))
                {
                    w.WriteNumber(status.ToString(CultureInfo.InvariantCulture), count);
                }

                w.WriteEndObject();
                w.WriteEndObject();
            }

            w.WriteEndArray();
        });

    public static string Write(Action<Utf8JsonWriter> body)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            body(writer);
            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }

    private static string Row(string name, ScenarioResult result, double seconds)
    {
        var statuses = string.Join(' ', result.Statuses.OrderBy(s => s.Key).Select(s => string.Create(CultureInfo.InvariantCulture, $"{s.Key}x{s.Value}")));
        return string.Create(CultureInfo.InvariantCulture, $"| {name} | {result.Count} | {result.Count / seconds:F1} | {result.Percentile(50):F1} | {result.Percentile(95):F1} | {result.Percentile(99):F1} | {Percent(result.Errors, result.Count)} | {statuses} |");
    }

    private static string Percent(int errors, int count) =>
        count == 0 ? "0%" : string.Create(CultureInfo.InvariantCulture, $"{errors * 100.0 / count:F2}%");
}
