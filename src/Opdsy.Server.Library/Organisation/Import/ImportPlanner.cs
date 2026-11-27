using Opdsy.Server.Library.Paths;
using Opdsy.Server.Library.Scanning;
using Opdsy.Server.Metadata;
using Opdsy.Server.Metadata.Audio;
using Opdsy.Server.Metadata.Online;

namespace Opdsy.Server.Library.Organisation.Import;

public sealed record ImportPlanRequest(int LibraryId, string SourceDirectory, LibraryRoot Root, PathTemplate Template, DateTimeOffset CreatedAt)
{
    public IReadOnlySet<string>? Only { get; init; }
}

public sealed class ImportPlanner(BookExtractor extractor)
{
    public const int MaxItems = 10_000;
    public const int MaxSuffix = 1000;

    private static readonly EnumerationOptions WalkOptions = new()
    {
        RecurseSubdirectories = true,
        IgnoreInaccessible = true,
        AttributesToSkip = FileAttributes.Hidden | FileAttributes.System | FileAttributes.ReparsePoint,
        ReturnSpecialDirectories = false,
    };

    public async Task<ImportPlan> PlanAsync(ImportPlanRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var incoming = new PathGuard(request.SourceDirectory);
        var sources = Enumerate(incoming);
        if (request.Only is { } only)
        {
            sources = [.. sources.Where(only.Contains)];
        }

        var truncated = sources.Count > MaxItems;
        var context = new PlanContext(request, incoming);
        foreach (var group in await SplitPartsAsync(context, Group(sources.Take(MaxItems)), cancellationToken))
        {
            await PlanGroupAsync(context, group, cancellationToken);
        }

        return new ImportPlan(
            Guid.NewGuid().ToString("N"),
            request.LibraryId,
            incoming.Root,
            request.Root.Guard.Root,
            request.Template.Text,
            request.CreatedAt,
            truncated,
            [.. context.Items.OrderBy(i => i.Index)]);
    }

    private static List<string> Enumerate(PathGuard incoming)
    {
        if (!Directory.Exists(incoming.Root))
        {
            return [];
        }

        return [.. Directory.EnumerateFiles(incoming.Root, "*", WalkOptions)
            .Where(f => !IncomingClutter.IsInClutter(incoming.Root, f))
            .Where(incoming.Contains)
            .Select(f => Path.GetRelativePath(incoming.Root, f).Replace(Path.DirectorySeparatorChar, '/'))
            .Order(StringComparer.Ordinal)];
    }

    private static List<List<string>> Group(IEnumerable<string> sources)
    {
        var groups = new List<List<string>>();
        var tracks = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        foreach (var source in sources)
        {
            if (!AudiobookGrouper.IsGroupedTrack(source))
            {
                groups.Add([source]);
                continue;
            }

            var directory = AudiobookGrouper.DirectoryOf(source);
            if (!tracks.TryGetValue(directory, out var list))
            {
                list = [];
                tracks[directory] = list;
                groups.Add(list);
            }

            list.Add(source);
        }

        return groups;
    }

    private async Task<List<List<string>>> SplitPartsAsync(PlanContext context, List<List<string>> groups, CancellationToken cancellationToken)
    {
        var parts = groups.Where(g => g.Count == 1 && AudiobookGrouper.IsPart(g[0])).Select(g => g[0])
            .GroupBy(AudiobookGrouper.DirectoryOf, StringComparer.Ordinal)
            .Where(d => d.Count() > 1)
            .SelectMany(d => d)
            .ToHashSet(StringComparer.Ordinal);
        if (parts.Count == 0)
        {
            return groups;
        }

        var tracks = new List<AudiobookTrack>();
        foreach (var source in parts)
        {
            var extracted = await extractor.ExtractAsync(context.FullSource(source), source, cancellationToken);
            tracks.Add(new AudiobookTrack(source, extracted is null || extracted.Failed ? null : new BookReadResult(extracted.Metadata, null)));
        }

        var books = tracks.GroupBy(t => AudiobookGrouper.DirectoryOf(t.RelativePath), StringComparer.Ordinal)
            .SelectMany(AudiobookParts.Partition)
            .ToDictionary(b => b[0].RelativePath, b => b.Select(t => t.RelativePath).ToList(), StringComparer.Ordinal);
        return [.. groups
            .Where(g => !parts.Contains(g[0]) || books.ContainsKey(g[0]))
            .Select(g => books.TryGetValue(g[0], out var book) ? book : g)];
    }

    private async Task PlanGroupAsync(PlanContext context, List<string> group, CancellationToken cancellationToken)
    {
        var unsupported = group.Where(s => !extractor.IsSupported(s)).ToList();
        foreach (var source in unsupported)
        {
            context.Add(source, null, null, "The format is not supported.");
        }

        var supported = group.Except(unsupported).ToList();
        if (supported.Count == 0)
        {
            return;
        }

        var metadata = await ReadAsync(context, supported, cancellationToken);
        var fields = OrganisationFields.From(metadata, supported[0]);
        var segments = context.Request.Template.Expand(fields);
        context.Current = metadata;
        if (supported.Count == 1 && !AudiobookGrouper.IsGroupedTrack(supported[0]))
        {
            PlanFile(context, supported[0], segments, metadata.Title);
        }
        else
        {
            PlanTracks(context, supported, segments, metadata.Title);
        }

        context.Current = null;
    }

    private async Task<BookMetadata> ReadAsync(PlanContext context, List<string> sources, CancellationToken cancellationToken)
    {
        var tracks = new List<AudiobookTrack>();
        foreach (var source in sources)
        {
            var extracted = await extractor.ExtractAsync(context.FullSource(source), source, cancellationToken);
            tracks.Add(new AudiobookTrack(source, extracted is null || extracted.Failed ? null : new BookReadResult(extracted.Metadata, null)));
            if (sources.Count == 1)
            {
                return extracted?.Metadata ?? FilenameMetadataParser.Parse(source);
            }
        }

        return AudiobookAssembler.Combine(AudiobookAssembler.Order(tracks), Path.GetFileName(AudiobookGrouper.DirectoryOf(sources[0]))).Metadata;
    }

    private static void PlanFile(PlanContext context, string source, IReadOnlyList<string> segments, string? title)
    {
        var folder = string.Join('/', segments.Take(segments.Count - 1));
        var extension = Path.GetExtension(source).ToLowerInvariant();
        for (var n = 1; n <= MaxSuffix; n++)
        {
            var name = segments[^1] + (n == 1 ? "" : $" ({n})") + extension;
            var target = folder.Length == 0 ? name : folder + "/" + name;
            if (context.IsIdenticalAt(target, source))
            {
                context.Add(source, null, title, $"An identical copy is already in the library at {target}.");
                return;
            }

            if (context.Claim(target, source))
            {
                context.Add(source, target, title, context.Reject(target));
                return;
            }
        }

        context.Add(source, null, title, "No free file name was found for this book.");
    }

    private static void PlanTracks(PlanContext context, List<string> sources, IReadOnlyList<string> segments, string? title)
    {
        for (var n = 1; n <= MaxSuffix; n++)
        {
            var directory = string.Join('/', segments) + (n == 1 ? "" : $" ({n})");
            if (!context.Claim(directory))
            {
                continue;
            }

            foreach (var source in sources)
            {
                var name = SafePathSegment.Sanitise(Path.GetFileNameWithoutExtension(source)) + Path.GetExtension(source).ToLowerInvariant();
                var target = directory + "/" + name;
                context.Add(source, target, title, context.Claim(target) ? context.Reject(target) : "Two tracks have the same name.");
            }

            return;
        }

        foreach (var source in sources)
        {
            context.Add(source, null, title, "No free folder name was found for this audiobook.");
        }
    }

    private sealed class PlanContext(ImportPlanRequest request, PathGuard incoming)
    {
        private readonly Dictionary<string, string?> claimed = new(StringComparer.OrdinalIgnoreCase);

        public ImportPlanRequest Request => request;

        public List<ImportPlanItem> Items { get; } = [];

        public string FullSource(string source) => Path.Combine(incoming.Root, source);

        public bool Claim(string target, string? source = null)
        {
            if (claimed.ContainsKey(target))
            {
                return false;
            }

            var full = Path.Combine(request.Root.Guard.Root, target);
            if (File.Exists(full) || Directory.Exists(full) || ExistsIgnoringCase(full))
            {
                return false;
            }

            claimed[target] = source;
            return true;
        }

        public bool IsIdenticalAt(string target, string source)
        {
            var existing = claimed.TryGetValue(target, out var planned)
                ? planned is null ? null : FullSource(planned)
                : ImportPaths.Resolve(request.Root.Guard, target);
            return existing is not null && File.Exists(existing) && SameContent(existing, FullSource(source));
        }

        private static bool SameContent(string first, string second)
        {
            try
            {
                if (new FileInfo(first).Length != new FileInfo(second).Length)
                {
                    return false;
                }

                using var a = File.OpenRead(first);
                using var b = File.OpenRead(second);
                var left = new byte[81920];
                var right = new byte[81920];
                while (true)
                {
                    var read = a.ReadAtLeast(left, left.Length, throwOnEndOfStream: false);
                    if (read != b.ReadAtLeast(right, right.Length, throwOnEndOfStream: false) || !left.AsSpan(0, read).SequenceEqual(right.AsSpan(0, read)))
                    {
                        return false;
                    }

                    if (read == 0)
                    {
                        return true;
                    }
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                return false;
            }
        }

        private static bool ExistsIgnoringCase(string full)
        {
            var parent = Path.GetDirectoryName(full);
            var name = Path.GetFileName(full);
            return parent is not null && Directory.Exists(parent)
                && Directory.EnumerateFileSystemEntries(parent).Any(e => string.Equals(Path.GetFileName(e), name, StringComparison.OrdinalIgnoreCase));
        }

        public string? Reject(string target)
        {
            if (!ImportPaths.IsSafeTarget(request.Root.Guard, target))
            {
                return "The target path would be outside the library.";
            }

            return request.Root.Matches(target) ? null : "The target path is excluded by the library's include or exclude patterns.";
        }

        public BookMetadata? Current { get; set; }

        public void Add(string source, string? target, string? title, string? skipReason)
        {
            var info = new FileInfo(FullSource(source));
            var authors = Current?.GetAuthors().Select(a => a.Name).Take(10).ToList();
            Items.Add(new ImportPlanItem(Items.Count, source, skipReason is null ? target : null, info.Exists ? info.Length : 0, info.Exists ? info.LastWriteTimeUtc.Ticks : 0, title, skipReason)
            {
                Authors = authors is { Count: > 0 } ? authors : null,
                Isbn = Current is null ? null : Isbn.FromIdentifiers(Current.Identifiers),
                Asin = Current is null ? null : Asin.FromIdentifiers(Current.Identifiers),
            });
        }
    }
}

public static class ImportPaths
{
    public const int MaxPathLength = 1024;

    public static bool IsSafeTarget(PathGuard root, string target)
    {
        ArgumentNullException.ThrowIfNull(root);
        ArgumentNullException.ThrowIfNull(target);
        if (target.Length == 0 || target.Length > MaxPathLength || target.Contains('\\', StringComparison.Ordinal) || Path.IsPathRooted(target)
            || target.Split('/').Any(s => s.Length == 0 || s is "." or ".."))
        {
            return false;
        }

        var full = Path.GetFullPath(Path.Combine(root.Root, target));
        return root.Contains(full) && root.Contains(Path.GetDirectoryName(full)!);
    }

    public static string? Resolve(PathGuard root, string relative) =>
        IsSafeTarget(root, relative) ? Path.GetFullPath(Path.Combine(root.Root, relative)) : null;
}
