using Microsoft.Extensions.Logging;
using Opdsy.Server.Library.Paths;

namespace Opdsy.Server.Library.Organisation.Import;

public sealed partial class ImportExecutor(ImportStore store, IFileMover mover, TimeProvider timeProvider, ILogger<ImportExecutor> logger)
{
    private const string OutsideRoots = "The path is outside the incoming directory or the library.";

    public ImportReplay Run(ImportPlan plan, ImportReplay replay, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(replay);
        var incoming = new PathGuard(plan.IncomingPath);
        var root = new PathGuard(plan.LibraryRoot);
        Write(plan, JournalOps.Begin);
        foreach (var item in plan.Items.Where(i => replay.States[i.Index] == ImportItemState.Pending))
        {
            cancellationToken.ThrowIfCancellationRequested();
            MoveOne(plan, item, incoming, root);
        }

        Write(plan, JournalOps.Commit);
        return Replay(plan);
    }

    public ImportReplay Undo(ImportPlan plan, ImportReplay replay, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(replay);
        var incoming = new PathGuard(plan.IncomingPath);
        var root = new PathGuard(plan.LibraryRoot);
        Write(plan, JournalOps.UndoBegin);
        foreach (var item in plan.Items.Reverse().Where(i => replay.States[i.Index] is ImportItemState.Moved or ImportItemState.RestoreFailed))
        {
            cancellationToken.ThrowIfCancellationRequested();
            RestoreOne(plan, item, incoming, root);
        }

        Write(plan, JournalOps.UndoCommit);
        return Replay(plan);
    }

    public bool Recover(ImportPlan plan)
    {
        ArgumentNullException.ThrowIfNull(plan);
        var replay = Replay(plan);
        if (replay.State is not (ImportBatchState.Running or ImportBatchState.Undoing))
        {
            return false;
        }

        var incoming = new PathGuard(plan.IncomingPath);
        var root = new PathGuard(plan.LibraryRoot);
        foreach (var (index, op) in replay.OpenIntents.ToList())
        {
            var item = plan.Items.First(i => i.Index == index);
            ResolveIntent(plan, item, op == JournalOps.Restore, ImportPaths.Resolve(incoming, item.Source), item.Target is null ? null : ImportPaths.Resolve(root, item.Target));
        }

        Write(plan, JournalOps.Interrupted);
        LogRecovered(plan.BatchId, replay.OpenIntents.Count);
        return true;
    }

    public ImportReplay Replay(ImportPlan plan)
    {
        ArgumentNullException.ThrowIfNull(plan);
        return ImportReplay.From(plan, store.ReadJournal(plan.BatchId));
    }

    private void MoveOne(ImportPlan plan, ImportPlanItem item, PathGuard incoming, PathGuard root)
    {
        var source = ImportPaths.Resolve(incoming, item.Source);
        var target = item.Target is null ? null : ImportPaths.Resolve(root, item.Target);
        if (CheckMove(item, source, target) is { } reason)
        {
            Write(plan, JournalOps.Skipped, item.Index, reason);
            return;
        }

        var parent = Path.GetDirectoryName(target!)!;
        if (!TryCreateDirectory(parent, root, out var error))
        {
            Write(plan, JournalOps.Failed, item.Index, error);
            return;
        }

        Write(plan, JournalOps.Move, item.Index);
        try
        {
            mover.Move(source!, target!);
            Write(plan, JournalOps.Moved, item.Index);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            LogMoveFailed(plan.BatchId, item.Source, ex.Message);
            Write(plan, JournalOps.Failed, item.Index, ex.Message);
        }
    }

    private static string? CheckMove(ImportPlanItem item, string? source, string? target)
    {
        if (source is null || target is null)
        {
            return OutsideRoots;
        }

        var info = new FileInfo(source);
        if (!info.Exists || info.LinkTarget is not null || info.Length != item.Length || info.LastWriteTimeUtc.Ticks != item.LastWriteTicks)
        {
            return "The file changed or disappeared after the preview.";
        }

        return File.Exists(target) || Directory.Exists(target) ? "A file already exists at the target path, so nothing was overwritten." : null;
    }

    private void RestoreOne(ImportPlan plan, ImportPlanItem item, PathGuard incoming, PathGuard root)
    {
        var source = ImportPaths.Resolve(incoming, item.Source);
        var target = item.Target is null ? null : ImportPaths.Resolve(root, item.Target);
        if (CheckRestore(item, source, target) is { } reason)
        {
            Write(plan, JournalOps.RestoreFailed, item.Index, reason);
            return;
        }

        if (!TryCreateDirectory(Path.GetDirectoryName(source!)!, incoming, out var error))
        {
            Write(plan, JournalOps.RestoreFailed, item.Index, error);
            return;
        }

        Write(plan, JournalOps.Restore, item.Index);
        try
        {
            mover.Move(target!, source!);
            Write(plan, JournalOps.Restored, item.Index);
            PruneEmptyDirectories(Path.GetDirectoryName(target!)!, root);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            LogMoveFailed(plan.BatchId, item.Source, ex.Message);
            Write(plan, JournalOps.RestoreFailed, item.Index, ex.Message);
        }
    }

    private static string? CheckRestore(ImportPlanItem item, string? source, string? target)
    {
        if (source is null || target is null)
        {
            return OutsideRoots;
        }

        var info = new FileInfo(target);
        if (!info.Exists)
        {
            return "The file is no longer where it was imported to.";
        }

        if (info.Length != item.Length)
        {
            return "The file has changed since it was imported.";
        }

        return File.Exists(source) || Directory.Exists(source) ? "Another file now exists at the original path, so nothing was overwritten." : null;
    }

    private void ResolveIntent(ImportPlan plan, ImportPlanItem item, bool restoring, string? source, string? target)
    {
        var from = restoring ? target : source;
        var to = restoring ? source : target;
        var fromExists = from is not null && File.Exists(from);
        var toExists = to is not null && File.Exists(to);
        if (!fromExists && !toExists)
        {
            Write(plan, restoring ? JournalOps.RestoreFailed : JournalOps.Failed, item.Index, "The file was at neither path after the interruption.");
            return;
        }

        var done = toExists && (!fromExists || CompleteCopy(from!, to!));
        Write(plan, (restoring, done) switch
        {
            (false, true) => JournalOps.Moved,
            (false, false) => JournalOps.Reset,
            (true, true) => JournalOps.Restored,
            (true, false) => JournalOps.Kept,
        }, item.Index, "Recovered after an interruption.");
    }

    private static bool CompleteCopy(string from, string to)
    {
        if (SameContent(from, to))
        {
            File.Delete(from);
            return true;
        }

        File.Delete(to);
        return false;
    }

    private static bool SameContent(string first, string second)
    {
        using var a = File.OpenRead(first);
        using var b = File.OpenRead(second);
        if (a.Length != b.Length)
        {
            return false;
        }

        var left = new byte[81920];
        var right = new byte[81920];
        int read;
        while ((read = a.Read(left)) > 0)
        {
            b.ReadExactly(right, 0, read);
            if (!left.AsSpan(0, read).SequenceEqual(right.AsSpan(0, read)))
            {
                return false;
            }
        }

        return true;
    }

    private static bool TryCreateDirectory(string directory, PathGuard guard, out string? error)
    {
        error = null;
        try
        {
            if (!guard.Contains(directory))
            {
                error = OutsideRoots;
                return false;
            }

            Directory.CreateDirectory(directory);
            if (guard.Contains(directory))
            {
                return true;
            }

            error = OutsideRoots;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            error = ex.Message;
        }

        return false;
    }

    private static void PruneEmptyDirectories(string directory, PathGuard root)
    {
        var current = directory;
        while (!string.Equals(Path.TrimEndingDirectorySeparator(current), root.Root, StringComparison.Ordinal) && root.Contains(current))
        {
            try
            {
                if (Directory.EnumerateFileSystemEntries(current).Any())
                {
                    return;
                }

                Directory.Delete(current);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                return;
            }

            current = Path.GetDirectoryName(current)!;
        }
    }

    private void Write(ImportPlan plan, string op, int? item = null, string? detail = null) =>
        store.Append(plan.BatchId, new JournalRecord(op, timeProvider.GetUtcNow(), item, detail));

    [LoggerMessage(Level = LogLevel.Warning, Message = "Import batch {BatchId} could not move {Source}: {Reason}")]
    private partial void LogMoveFailed(string batchId, string source, string reason);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Import batch {BatchId} was interrupted; {Count} unfinished moves were resolved from the journal")]
    private partial void LogRecovered(string batchId, int count);
}
