using Opdsy.Server.Data.Entities;
using Opdsy.Server.Library.Organisation;
using Opdsy.Server.Metadata;

namespace Opdsy.Server.Library.Configuration;

public sealed class LibraryOptions
{
    public const string SectionName = "Opdsy";
    public const string DefaultLibraryName = "Books";

    public string ConfigDirectory { get; set; } = "/config";

    public string BooksDirectory { get; set; } = "/books";

    public List<LibraryDefinition> Libraries { get; set; } = [];

    public ScanningOptions Scanning { get; set; } = new();

    public CacheOptions Cache { get; set; } = new();

    public FormatOptions Formats { get; set; } = new();

    public PageOptions Pages { get; set; } = new();

    public IReadOnlyList<ResolvedLibrary> ResolveLibraries()
    {
        var books = Path.GetFullPath(BooksDirectory);
        if (Libraries.Count == 0)
        {
            return [new ResolvedLibrary(DefaultLibraryName, books, [], [], LibraryOrganisation.Filesystem, LibraryKind.Mixed)];
        }

        return [.. Libraries.Select(l => new ResolvedLibrary(
            l.Name.Trim(),
            string.IsNullOrWhiteSpace(l.Path) ? books : Path.GetFullPath(l.Path, books),
            LibraryKinds.Include(l.Kind, [.. l.Include.Where(p => !string.IsNullOrWhiteSpace(p)).Select(p => p.Trim())]),
            [.. l.Exclude.Where(p => !string.IsNullOrWhiteSpace(p)).Select(p => p.Trim())],
            l.ResolveOrganisation(),
            l.Kind,
            string.IsNullOrWhiteSpace(l.Incoming) ? null : Path.GetFullPath(l.Incoming.Trim(), books),
            l.SkipSubfolderMatching,
            l.ExcludeFromAuthors))];
    }
}

public sealed class LibraryDefinition
{
    public string Name { get; set; } = "";

    public string? Path { get; set; }

    public List<string> Include { get; set; } = [];

    public List<string> Exclude { get; set; } = [];

    public OrganisationMode Mode { get; set; } = OrganisationMode.Filesystem;

    public LibraryKind Kind { get; set; } = LibraryKind.Mixed;

    public string? Template { get; set; }

    public List<string> FallbackTemplates { get; set; } = [];

    public string? Incoming { get; set; }

    public bool SkipSubfolderMatching { get; set; }

    public bool ExcludeFromAuthors { get; set; }

    public List<HybridRuleDefinition> Rules { get; set; } = [];

    public LibraryOrganisation ResolveOrganisation() => Mode switch
    {
        OrganisationMode.Managed => new LibraryOrganisation(
            Mode,
            PathTemplate.TryParse(Template, isFileTemplate: true, out var template, out _) ? template.WithFallbacks(ParsedFallbacks()) : null,
            []),
        OrganisationMode.Hybrid => new LibraryOrganisation(Mode, null, [.. Rules.Where(r => r.Validate() is null).Select(r => r.ToRule())]),
        _ => LibraryOrganisation.Filesystem,
    };

    private IEnumerable<PathTemplate> ParsedFallbacks() =>
        FallbackTemplates.Select(ParseFallback).OfType<PathTemplate>();

    private static PathTemplate? ParseFallback(string text) =>
        PathTemplate.TryParse(text, isFileTemplate: true, out var parsed, out _) ? parsed : null;
}

public sealed class ScanningOptions
{
    public bool WatcherEnabled { get; set; } = true;

    public TimeSpan WatcherDebounce { get; set; } = TimeSpan.FromSeconds(2);

    public TimeSpan IncomingInterval { get; set; } = TimeSpan.FromSeconds(30);

    public TimeSpan ReconciliationInterval { get; set; } = TimeSpan.FromHours(6);

    public TimeSpan MissingGracePeriod { get; set; } = TimeSpan.FromDays(7);

    public int BatchSize { get; set; } = 100;

    public TimeSpan ThrottleDelay { get; set; } = TimeSpan.FromMilliseconds(10);
}

public sealed class FormatOptions
{
    public TimeSpan ExtractionTimeout { get; set; } = TimeSpan.FromMinutes(2);

    public int MaxArchiveEntries { get; set; } = 10_000;

    public long MaxArchiveUncompressedMegabytes { get; set; } = 8192;

    public long MaxEntryMegabytes { get; set; } = 256;

    public int MaxCompressionRatio { get; set; } = 100;

    public long MaxCoverMegabytes { get; set; } = 32;

    public long MaxPdfRenderMegabytes { get; set; } = 512;

    public long MaxPageMegabytes { get; set; } = 64;

    public int MaxAudiobookTracks { get; set; } = 2000;

    public FormatLimits ToLimits() => new()
    {
        MaxArchiveEntries = MaxArchiveEntries,
        MaxArchiveUncompressedBytes = MaxArchiveUncompressedMegabytes * FormatLimits.Megabyte,
        MaxEntryBytes = MaxEntryMegabytes * FormatLimits.Megabyte,
        MaxCompressionRatio = MaxCompressionRatio,
        MaxCoverBytes = MaxCoverMegabytes * FormatLimits.Megabyte,
        MaxPdfRenderBytes = MaxPdfRenderMegabytes * FormatLimits.Megabyte,
        MaxPageBytes = MaxPageMegabytes * FormatLimits.Megabyte,
        MaxAudiobookTracks = MaxAudiobookTracks,
    };
}

public sealed class CacheOptions
{
    public int SizeLimitMegabytes { get; set; } = 4096;
}

public sealed class PageOptions
{
    public int CacheSizeLimitMegabytes { get; set; } = 2048;

    public int PdfDpi { get; set; } = 150;

    public int PdfMaxWidth { get; set; } = 2048;
}

public sealed record ResolvedLibrary(string Name, string RootPath, IReadOnlyList<string> Include, IReadOnlyList<string> Exclude, LibraryOrganisation Organisation, LibraryKind Kind, string? IncomingPath = null, bool SkipSubfolderMatching = false, bool ExcludeFromAuthors = false);
