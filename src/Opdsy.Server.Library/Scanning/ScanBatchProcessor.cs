using Microsoft.EntityFrameworkCore;
using Opdsy.Server.Data;
using Opdsy.Server.Data.Entities;
using Opdsy.Server.Library.Paths;

namespace Opdsy.Server.Library.Scanning;

public sealed class ScanBatchProcessor(BookExtractor extractor, PublicationWriter writer, AudiobookGrouper audiobooks)
{
    public async Task ProcessAsync(OpdsyDbContext db, LibraryRoot root, LibraryScan scan, IReadOnlyList<string> paths, ScanCounters counters, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(root);
        ArgumentNullException.ThrowIfNull(scan);
        ArgumentNullException.ThrowIfNull(paths);
        ArgumentNullException.ThrowIfNull(counters);

        var existing = await db.LibraryFiles.Include(f => f.Publication)
            .Where(f => f.LibraryId == root.Id && paths.Contains(f.RelativePath))
            .ToDictionaryAsync(f => f.RelativePath, StringComparer.Ordinal, cancellationToken);
        var batch = new Batch(db, scan, counters, new HashSet<string>(StringComparer.Ordinal), new HashSet<string>(StringComparer.Ordinal), new HashSet<string>(StringComparer.Ordinal));

        foreach (var path in paths)
        {
            var info = new FileInfo(root.FullPath(path));
            if (!info.Exists)
            {
                continue;
            }

            if (existing.TryGetValue(path, out var file))
            {
                await ProcessKnownAsync(batch, file, info, cancellationToken);
            }
            else
            {
                await ProcessNewAsync(batch, root, path, info, cancellationToken);
            }

            counters.Processed++;
        }

        scan.FilesProcessed += paths.Count;
        await db.SaveChangesAsync(cancellationToken);

        var context = new AudiobookContext(scan, counters, batch.TriggeredTracks);
        foreach (var directory in batch.AudiobookDirectories.Order(StringComparer.Ordinal))
        {
            await audiobooks.AssembleAsync(db, root, directory, context, cancellationToken);
        }

        foreach (var directory in batch.PartDirectories.Order(StringComparer.Ordinal))
        {
            await audiobooks.AssemblePartsAsync(db, root, directory, context, cancellationToken);
        }
    }

    private async Task ProcessKnownAsync(Batch batch, LibraryFile file, FileInfo info, CancellationToken cancellationToken)
    {
        if (file.LastSeenScanId == batch.Scan.Id && !file.IsMissing)
        {
            return;
        }

        if (file.IsMissing)
        {
            Regroup(batch, file.RelativePath);
        }

        MarkSeen(file, batch.Scan, batch.Counters);
        var current = BookExtractor.IsCurrent(file.RelativePath, file.ExtractionVersion);
        if (current && file.Length == info.Length && file.LastModified == Modified(info) && file.ContentHash is not null && file.Publication is not null)
        {
            return;
        }

        var identity = await FileIdentity.ComputeAsync(info.FullName, cancellationToken);
        var changed = identity.ContentHash != file.ContentHash || file.Publication is null || !current;
        file.Length = identity.Length;
        file.Crc32 = identity.ContentHash == file.ContentHash ? file.Crc32 : null;
        file.ContentHash = identity.ContentHash;
        file.LastModified = Modified(info);
        if (changed)
        {
            await ExtractIntoAsync(batch, file, info, cancellationToken);
            batch.Counters.Updated++;
        }
    }

    private async Task ProcessNewAsync(Batch batch, LibraryRoot root, string path, FileInfo info, CancellationToken cancellationToken)
    {
        var identity = await FileIdentity.ComputeAsync(info.FullName, cancellationToken);
        var moved = await FindMovedAsync(batch.Db, identity, batch.Scan, cancellationToken);
        if (moved is not null)
        {
            Regroup(batch, moved.RelativePath);
            moved.LibraryId = root.Id;
            moved.RelativePath = path;
            moved.LastModified = Modified(info);
            MarkSeen(moved, batch.Scan, batch.Counters);
            QueueTrack(batch, path);
            batch.Counters.Moved++;
            return;
        }

        var file = new LibraryFile
        {
            LibraryId = root.Id,
            RelativePath = path,
            MediaType = "application/octet-stream",
            Length = identity.Length,
            ContentHash = identity.ContentHash,
            LastModified = Modified(info),
            LastSeenScanId = batch.Scan.Id,
        };
        batch.Db.LibraryFiles.Add(file);
        await ExtractIntoAsync(batch, file, info, cancellationToken);
        batch.Counters.Added++;
    }

    private static async Task<LibraryFile?> FindMovedAsync(OpdsyDbContext db, FileIdentity identity, LibraryScan scan, CancellationToken cancellationToken)
    {
        var candidates = await db.LibraryFiles.Include(f => f.Library).Include(f => f.Publication)
            .Where(f => f.ContentHash == identity.ContentHash && f.Length == identity.Length && f.LastSeenScanId != scan.Id)
            .ToListAsync(cancellationToken);
        return candidates.FirstOrDefault(f => f.IsMissing)
            ?? candidates.FirstOrDefault(f => f.Library is { IsOffline: false } && !File.Exists(Path.Combine(f.Library.RootPath, f.RelativePath)));
    }

    private async Task ExtractIntoAsync(Batch batch, LibraryFile file, FileInfo info, CancellationToken cancellationToken)
    {
        if (QueueTrack(batch, file.RelativePath))
        {
            return;
        }

        var extracted = await extractor.ExtractAsync(info.FullName, file.RelativePath, cancellationToken);
        if (extracted is null)
        {
            return;
        }

        PublicationWriter.RecordOutcome(file, extracted, batch.Scan, batch.Counters, countFailure: true);
        file.Position = 0;
        file.Publication = await writer.WriteAsync(batch.Db, file.Publication, extracted.Metadata, extracted.Cover, cancellationToken);
    }

    private static bool QueueTrack(Batch batch, string relativePath)
    {
        if (!Regroup(batch, relativePath))
        {
            return false;
        }

        batch.TriggeredTracks.Add(relativePath);
        return true;
    }

    private static bool Regroup(Batch batch, string relativePath)
    {
        var directories = AudiobookGrouper.IsGroupedTrack(relativePath) ? batch.AudiobookDirectories
            : AudiobookGrouper.IsPart(relativePath) ? batch.PartDirectories
            : null;
        directories?.Add(AudiobookGrouper.DirectoryOf(relativePath));
        return directories is not null;
    }

    private static void MarkSeen(LibraryFile file, LibraryScan scan, ScanCounters counters)
    {
        file.LastSeenScanId = scan.Id;
        if (file.IsMissing)
        {
            file.IsMissing = false;
            file.MissingSince = null;
            counters.Restored++;
        }

        if (file.Publication is not null)
        {
            file.Publication.UnavailableSince = null;
        }
    }

    private static DateTimeOffset Modified(FileInfo info) => new(info.LastWriteTimeUtc, TimeSpan.Zero);

    private sealed record Batch(OpdsyDbContext Db, LibraryScan Scan, ScanCounters Counters, HashSet<string> AudiobookDirectories, HashSet<string> PartDirectories, HashSet<string> TriggeredTracks);
}
