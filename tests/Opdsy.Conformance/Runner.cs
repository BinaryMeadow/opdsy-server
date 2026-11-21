using System.Diagnostics;
using System.Net.Http.Headers;
using System.Text;
using Opdsy.Conformance.Checks;
using Opdsy.Conformance.Reporting;
using Opdsy.Conformance.Schemas;

namespace Opdsy.Conformance;

internal static class Runner
{
    private static readonly ICheck[] Checks =
    [
        new SchemaSelfTestCheck(),
        new HealthLiveCheck(),
        new RootFeedCheck(),
        new PaginationCheck(),
        new SearchCheck(),
        new FacetsCheck(),
        new GroupsCheck(),
        new PublicationDocumentCheck(),
        new AcquisitionCheck(),
        new DownloadRangeCheck(),
        new DownloadConditionalCheck(),
        new FeedConditionalCheck(),
        new NegotiationCheck(),
        new ProblemDetailsCheck(),
        new AuthenticationChallengeCheck(),
        new AuthenticationDocumentCheck(),
        new AuthenticationRootLinkCheck(),
        new UrlCredentialsCheck(),
        new DivinaManifestCheck(),
        new DivinaPageCheck(),
        new DivinaSampleCheck(),
        new AudiobookManifestCheck(),
        new AudiobookTrackCheck(),
        new AudiobookPackageCheck(),
        new AudiobookSampleCheck(),
        new MetadataCheck(),
        new AccessibilityCheck(),
        new FormatCheck(),
        new ProgressionRoundTripCheck(),
        new ProgressionInvalidCheck(),
        new ProgressionStaleCheck(),
        new CrawlCheck(),
        new AtomCrawlCheck(),
        new AtomPaginationCheck(),
        new OpenSearchCheck(),
        new AtomFacetsCheck(),
        new PseCheck(),
        new FolderTreeCheck(),
        new CollectionCheck(),
    ];

    public static async Task<int> RunAsync(Options options, TextWriter output, CancellationToken cancellationToken)
    {
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("opdsy-conformance/0.1");
        var store = new SchemaStore(SchemaLock.Load(), options.SchemaCache);
        await store.EnsureAsync(http, output, cancellationToken);
        if (options.FetchOnly)
        {
            await output.WriteLineAsync($"Schemas ready in {options.SchemaCache}");
            return 0;
        }

        using var anonymous = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
        anonymous.DefaultRequestHeaders.UserAgent.ParseAdd("opdsy-conformance/0.1");
        Authenticate(http, options);
        var credentials = options.UserName is null ? null : new Credentials(options.UserName, options.Password ?? string.Empty);
        var context = new CheckContext(http, WithTrailingSlash(options.BaseUrl), new SchemaValidator(store), anonymous, credentials, options.RequiredMediaTypes, options.AtomDump);
        var results = new List<CheckResult>();
        foreach (var check in Checks)
        {
            var result = await RunCheckAsync(check, context, cancellationToken);
            results.Add(result);
            await output.WriteLineAsync($"{Symbol(result.Outcome.Status)} {check.Id} (spec {check.SpecReference}) {result.Outcome.Detail}".TrimEnd());
        }

        if (options.JUnitPath is not null)
        {
            JUnitWriter.Write(options.JUnitPath, results);
        }

        var failed = results.Count(r => r.Outcome.Status == CheckStatus.Failed);
        await output.WriteLineAsync($"{results.Count} checks, {failed} failed.");
        return failed == 0 ? 0 : 1;
    }

    private static async Task<CheckResult> RunCheckAsync(ICheck check, CheckContext context, CancellationToken cancellationToken)
    {
        var stopwatch = Stopwatch.StartNew();
        try
        {
            return new CheckResult(check, await check.RunAsync(context, cancellationToken), stopwatch.Elapsed);
        }
        catch (HttpRequestException ex)
        {
            return new CheckResult(check, CheckOutcome.Fail(ex.Message), stopwatch.Elapsed);
        }
        catch (TaskCanceledException ex) when (!cancellationToken.IsCancellationRequested)
        {
            return new CheckResult(check, CheckOutcome.Fail($"Timed out: {ex.Message}"), stopwatch.Elapsed);
        }
    }

    private static void Authenticate(HttpClient http, Options options)
    {
        if (options.UserName is null)
        {
            return;
        }

        var token = Convert.ToBase64String(Encoding.UTF8.GetBytes($"{options.UserName}:{options.Password}"));
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Basic", token);
    }

    private static Uri WithTrailingSlash(Uri uri) =>
        uri.AbsoluteUri.EndsWith('/') ? uri : new Uri(uri.AbsoluteUri + "/");

    private static string Symbol(CheckStatus status) => status switch
    {
        CheckStatus.Passed => "PASS",
        CheckStatus.Failed => "FAIL",
        CheckStatus.Skipped => "SKIP",
        _ => "????",
    };
}
