using Microsoft.Extensions.Options;

namespace Opdsy.Server.Library.Configuration;

public sealed class LibraryOptionsValidator : IValidateOptions<LibraryOptions>
{
    public ValidateOptionsResult Validate(string? name, LibraryOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var failures = new List<string>();
        ValidateScanning(options.Scanning, failures);
        ValidateFormats(options.Formats, failures);
        ValidatePages(options.Pages, failures);
        if (options.Cache.SizeLimitMegabytes < 1)
        {
            failures.Add("Opdsy:Cache:SizeLimitMegabytes must be at least 1.");
        }

        if (string.IsNullOrWhiteSpace(options.BooksDirectory))
        {
            failures.Add("Opdsy:BooksDirectory is required.");
        }
        else
        {
            ValidateLibraries(options, failures);
        }

        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }

    private static void ValidateScanning(ScanningOptions scanning, List<string> failures)
    {
        if (scanning.BatchSize is < 1 or > 1000)
        {
            failures.Add("Opdsy:Scanning:BatchSize must be between 1 and 1000.");
        }

        if (scanning.ReconciliationInterval < TimeSpan.FromSeconds(1))
        {
            failures.Add("Opdsy:Scanning:ReconciliationInterval must be at least one second.");
        }

        if (scanning.IncomingInterval < TimeSpan.FromSeconds(1))
        {
            failures.Add("Opdsy:Scanning:IncomingInterval must be at least one second.");
        }

        if (scanning.MissingGracePeriod < TimeSpan.Zero || scanning.ThrottleDelay < TimeSpan.Zero || scanning.WatcherDebounce < TimeSpan.Zero)
        {
            failures.Add("Opdsy:Scanning:MissingGracePeriod, ThrottleDelay and WatcherDebounce must not be negative.");
        }
    }

    private static void ValidateFormats(FormatOptions formats, List<string> failures)
    {
        if (formats.ExtractionTimeout < TimeSpan.FromSeconds(1) || formats.ExtractionTimeout > TimeSpan.FromHours(1))
        {
            failures.Add("Opdsy:Formats:ExtractionTimeout must be between one second and one hour.");
        }

        if (formats.MaxArchiveEntries is < 1 or > 1_000_000 || formats.MaxCompressionRatio is < 1 or > 100_000 || formats.MaxAudiobookTracks is < 1 or > 100_000)
        {
            failures.Add("Opdsy:Formats:MaxArchiveEntries, MaxCompressionRatio and MaxAudiobookTracks must be between 1 and their documented maximums.");
        }

        long[] sizes = [formats.MaxArchiveUncompressedMegabytes, formats.MaxEntryMegabytes, formats.MaxCoverMegabytes, formats.MaxPdfRenderMegabytes, formats.MaxPageMegabytes];
        if (sizes.Any(s => s is < 1 or > 1_048_576))
        {
            failures.Add("Opdsy:Formats:MaxArchiveUncompressedMegabytes, MaxEntryMegabytes, MaxCoverMegabytes, MaxPdfRenderMegabytes and MaxPageMegabytes must be between 1 and 1048576.");
        }
    }

    private static void ValidatePages(PageOptions pages, List<string> failures)
    {
        if (pages.CacheSizeLimitMegabytes < 1)
        {
            failures.Add("Opdsy:Pages:CacheSizeLimitMegabytes must be at least 1.");
        }

        if (pages.PdfDpi is < 36 or > 600)
        {
            failures.Add("Opdsy:Pages:PdfDpi must be between 36 and 600.");
        }

        if (pages.PdfMaxWidth is < 256 or > 8192)
        {
            failures.Add("Opdsy:Pages:PdfMaxWidth must be between 256 and 8192.");
        }
    }

    private static void ValidateLibraries(LibraryOptions options, List<string> failures)
    {
        foreach (var library in options.Libraries)
        {
            if (string.IsNullOrWhiteSpace(library.Name) || library.Name.Trim().Length > 200)
            {
                failures.Add("Every entry in Opdsy:Libraries needs a Name of 1 to 200 characters.");
            }

            if (library.Include.Concat(library.Exclude).Any(p => !IsValidPattern(p)))
            {
                failures.Add($"Opdsy:Libraries '{library.Name}' has an invalid glob: patterns must be relative and must not contain '..'.");
            }

            LibraryOrganisationValidator.Validate(library, failures);
        }

        var resolved = options.ResolveLibraries();
        if (resolved.GroupBy(l => l.Name, StringComparer.OrdinalIgnoreCase).Any(g => g.Count() > 1))
        {
            failures.Add("Opdsy:Libraries names must be unique.");
        }

        if (HasOverlappingRoots(resolved))
        {
            failures.Add("Opdsy:Libraries paths must not be the same as, or inside, another library's path.");
        }

        ValidateIncoming(resolved, failures);
    }

    private static void ValidateIncoming(IReadOnlyList<ResolvedLibrary> libraries, List<string> failures)
    {
        foreach (var library in libraries.Where(l => l.IncomingPath is not null))
        {
            var incoming = library.IncomingPath!;
            if (libraries.Any(other => Overlaps(incoming, other.RootPath)))
            {
                failures.Add($"Opdsy:Libraries '{library.Name}' Incoming must be outside every library folder, not the same as, inside or around one.");
            }

            if (libraries.Any(other => other != library && other.IncomingPath is { } second && Overlaps(incoming, second)))
            {
                failures.Add($"Opdsy:Libraries '{library.Name}' Incoming must not overlap another library's Incoming folder.");
            }
        }
    }

    private static bool IsValidPattern(string pattern) =>
        !string.IsNullOrWhiteSpace(pattern)
        && !Path.IsPathRooted(pattern)
        && !pattern.Replace('\\', '/').Split('/').Contains("..");

    internal static bool Overlaps(string a, string b)
    {
        var first = Path.TrimEndingDirectorySeparator(a) + Path.DirectorySeparatorChar;
        var second = Path.TrimEndingDirectorySeparator(b) + Path.DirectorySeparatorChar;
        return first.StartsWith(second, StringComparison.OrdinalIgnoreCase) || second.StartsWith(first, StringComparison.OrdinalIgnoreCase);
    }

    private static bool HasOverlappingRoots(IReadOnlyList<ResolvedLibrary> libraries)
    {
        var roots = libraries.Select(l => Path.TrimEndingDirectorySeparator(l.RootPath) + Path.DirectorySeparatorChar).ToList();
        return roots.SelectMany((a, i) => roots.Skip(i + 1).Select(b => (a, b)))
            .Any(p => p.a.StartsWith(p.b, StringComparison.OrdinalIgnoreCase) || p.b.StartsWith(p.a, StringComparison.OrdinalIgnoreCase));
    }
}
