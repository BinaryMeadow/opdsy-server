using System.Collections.Concurrent;
using System.Diagnostics.Metrics;
using Opdsy.Server.Library.Covers;
using Opdsy.Server.Library.Pages;
using Opdsy.Server.Library.Scanning;

namespace Opdsy.Server.Library.Diagnostics;

public sealed record LibrarySize(long Publications, long Files, long Missing);

public sealed class LibraryMetrics : IDisposable
{
    public const string MeterName = "Opdsy.Server";
    private readonly ConcurrentDictionary<string, LibrarySize> sizes = new(StringComparer.Ordinal);
    private readonly Counter<long> scans;
    private readonly Counter<long> scannedFiles;
    private readonly Histogram<double> scanDuration;
    private readonly Meter meter;

    public LibraryMetrics(IMeterFactory meterFactory, ImageCache covers, PageCache pages)
    {
        ArgumentNullException.ThrowIfNull(meterFactory);
        ArgumentNullException.ThrowIfNull(covers);
        ArgumentNullException.ThrowIfNull(pages);
        meter = meterFactory.Create(MeterName);
        scans = meter.CreateCounter<long>("opdsy.scans", "{scan}", "Library scans that finished, by outcome.");
        scannedFiles = meter.CreateCounter<long>("opdsy.scan.files", "{file}", "Files processed by library scans, by result.");
        scanDuration = meter.CreateHistogram<double>("opdsy.scan.duration", "s", "How long library scans took.");
        meter.CreateObservableGauge("opdsy.library.publications", () => Observe(s => s.Publications), "{publication}", "Publications available in each library.");
        meter.CreateObservableGauge("opdsy.library.files", () => Observe(s => s.Files), "{file}", "Files known in each library.");
        meter.CreateObservableGauge("opdsy.library.missing_files", () => Observe(s => s.Missing), "{file}", "Files that are missing from each library.");
        meter.CreateObservableGauge(
            "opdsy.cache.size",
            () => new[]
            {
                new Measurement<long>(covers.TotalBytes, new KeyValuePair<string, object?>("cache", "covers")),
                new Measurement<long>(pages.Cache.TotalBytes, new KeyValuePair<string, object?>("cache", "pages")),
            },
            "By",
            "Bytes used by each image cache.");
    }

    public void RecordScan(string library, ScanResult result, TimeSpan? duration)
    {
        ArgumentNullException.ThrowIfNull(result);
        var libraryTag = new KeyValuePair<string, object?>("library", library);
        var outcomeTag = new KeyValuePair<string, object?>("outcome", result.Outcome.ToString().ToLowerInvariant());
        scans.Add(1, libraryTag, outcomeTag);
        if (duration is { } elapsed)
        {
            scanDuration.Record(Math.Max(0, elapsed.TotalSeconds), libraryTag, outcomeTag);
        }

        var counters = result.Counters;
        AddFiles(library, "added", counters.Added);
        AddFiles(library, "updated", counters.Updated);
        AddFiles(library, "moved", counters.Moved);
        AddFiles(library, "restored", counters.Restored);
        AddFiles(library, "missing", counters.MarkedMissing);
        AddFiles(library, "purged", counters.Purged);
        AddFiles(library, "failed", counters.Failed);
    }

    public void Dispose() => meter.Dispose();

    public void SetLibrarySize(string library, LibrarySize size) => sizes[library] = size;

    public void RemoveLibrariesExcept(IReadOnlyCollection<string> libraries)
    {
        foreach (var name in sizes.Keys.Where(n => !libraries.Contains(n)))
        {
            sizes.TryRemove(name, out _);
        }
    }

    private void AddFiles(string library, string kind, int count)
    {
        if (count > 0)
        {
            scannedFiles.Add(count, new KeyValuePair<string, object?>("library", library), new KeyValuePair<string, object?>("result", kind));
        }
    }

    private IEnumerable<Measurement<long>> Observe(Func<LibrarySize, long> select) =>
        [.. sizes.Select(pair => new Measurement<long>(select(pair.Value), new KeyValuePair<string, object?>("library", pair.Key)))];
}
