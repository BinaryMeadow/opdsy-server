namespace Opdsy.Server.Library.Organisation.Import;

public static class JournalOps
{
    public const string Begin = "begin";
    public const string Move = "move";
    public const string Moved = "moved";
    public const string Failed = "failed";
    public const string Skipped = "skipped";
    public const string Reset = "reset";
    public const string Commit = "commit";
    public const string Interrupted = "interrupted";
    public const string UndoBegin = "undo-begin";
    public const string Restore = "restore";
    public const string Restored = "restored";
    public const string RestoreFailed = "restore-failed";
    public const string Kept = "kept";
    public const string UndoCommit = "undo-commit";
}

public sealed class ImportReplay
{
    private readonly Dictionary<int, string> intents = [];

    private ImportReplay(ImportPlan plan)
    {
        Plan = plan;
        States = plan.Items.ToDictionary(i => i.Index, i => i.SkipReason is null ? ImportItemState.Pending : ImportItemState.Skipped);
        Details = plan.Items.Where(i => i.SkipReason is not null).ToDictionary(i => i.Index, i => i.SkipReason);
    }

    public ImportPlan Plan { get; }

    public ImportBatchState State { get; private set; } = ImportBatchState.Previewed;

    public Dictionary<int, ImportItemState> States { get; }

    public Dictionary<int, string?> Details { get; }

    public IReadOnlyDictionary<int, string> OpenIntents => intents;

    public static ImportReplay From(ImportPlan plan, IEnumerable<JournalRecord> records)
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(records);
        var replay = new ImportReplay(plan);
        foreach (var record in records)
        {
            replay.Apply(record);
        }

        return replay;
    }

    public void Apply(JournalRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);
        if (record.Item is { } item)
        {
            if (States.ContainsKey(item))
            {
                ApplyItem(item, record);
            }

            return;
        }

        State = record.Op switch
        {
            JournalOps.Begin => ImportBatchState.Running,
            JournalOps.Commit => ImportBatchState.Completed,
            JournalOps.UndoBegin => ImportBatchState.Undoing,
            JournalOps.UndoCommit => ImportBatchState.Undone,
            JournalOps.Interrupted => State is ImportBatchState.Undoing ? ImportBatchState.UndoInterrupted : ImportBatchState.Interrupted,
            _ => State,
        };
    }

    public ImportBatchView ToView()
    {
        var items = Plan.Items
            .Select(i => new ImportItemView(i.Index, i.Source, i.Target, i.Title, States[i.Index], Details.GetValueOrDefault(i.Index)) { Authors = i.Authors, Isbn = i.Isbn, Asin = i.Asin })
            .ToList();
        return new ImportBatchView(
            Plan.BatchId,
            Plan.LibraryId,
            Plan.CreatedAt,
            State,
            Plan.Fingerprint,
            Plan.Truncated,
            items.Count(i => i.State != ImportItemState.Skipped),
            Count(ImportItemState.Moved),
            Count(ImportItemState.Skipped),
            Count(ImportItemState.Failed) + Count(ImportItemState.RestoreFailed),
            Count(ImportItemState.Restored),
            items);
    }

    private int Count(ImportItemState state) => States.Values.Count(s => s == state);

    private void ApplyItem(int item, JournalRecord record)
    {
        if (record.Op is JournalOps.Move or JournalOps.Restore)
        {
            intents[item] = record.Op;
            return;
        }

        intents.Remove(item);
        var state = record.Op switch
        {
            JournalOps.Moved or JournalOps.Kept => ImportItemState.Moved,
            JournalOps.Failed => ImportItemState.Failed,
            JournalOps.Skipped => ImportItemState.Skipped,
            JournalOps.Reset => ImportItemState.Pending,
            JournalOps.Restored => ImportItemState.Restored,
            JournalOps.RestoreFailed => ImportItemState.RestoreFailed,
            _ => States[item],
        };
        States[item] = state;
        Details[item] = record.Detail;
    }
}
