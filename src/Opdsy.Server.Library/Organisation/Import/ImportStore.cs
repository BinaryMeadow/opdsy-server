using System.Text;
using System.Text.Json;

namespace Opdsy.Server.Library.Organisation.Import;

public sealed class ImportStore(string directory)
{
    public const string PlanFileName = "plan.json";
    public const string JournalFileName = "journal.jsonl";

    public string Directory { get; } = directory;

    public static bool IsValidBatchId(string? batchId) =>
        batchId is { Length: 32 } && batchId.All(c => c is (>= '0' and <= '9') or (>= 'a' and <= 'f'));

    public string BatchDirectory(string batchId) =>
        IsValidBatchId(batchId) ? Path.Combine(Directory, batchId) : throw new ArgumentException("The batch id is not valid.", nameof(batchId));

    public IReadOnlyList<string> BatchIds()
    {
        if (!System.IO.Directory.Exists(Directory))
        {
            return [];
        }

        return [.. System.IO.Directory.EnumerateDirectories(Directory).Select(Path.GetFileName).Where(IsValidBatchId).Order(StringComparer.Ordinal)!];
    }

    public void Delete(string batchId)
    {
        var path = BatchDirectory(batchId);
        if (System.IO.Directory.Exists(path))
        {
            System.IO.Directory.Delete(path, recursive: true);
        }
    }

    public void SavePlan(ImportPlan plan)
    {
        ArgumentNullException.ThrowIfNull(plan);
        var batch = BatchDirectory(plan.BatchId);
        System.IO.Directory.CreateDirectory(batch);
        var path = Path.Combine(batch, PlanFileName);
        var temporary = path + ".tmp";
        using (var stream = new FileStream(temporary, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            JsonSerializer.Serialize(stream, plan, ImportJsonContext.Default.ImportPlan);
            stream.Flush(flushToDisk: true);
        }

        File.Move(temporary, path, overwrite: true);
    }

    public ImportPlan? LoadPlan(string batchId)
    {
        if (!IsValidBatchId(batchId))
        {
            return null;
        }

        var path = Path.Combine(BatchDirectory(batchId), PlanFileName);
        if (!File.Exists(path))
        {
            return null;
        }

        using var stream = File.OpenRead(path);
        return JsonSerializer.Deserialize(stream, ImportJsonContext.Default.ImportPlan);
    }

    public void Append(string batchId, JournalRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);
        var line = JsonSerializer.Serialize(record, ImportJsonContext.Default.JournalRecord) + "\n";
        using var stream = new FileStream(Path.Combine(BatchDirectory(batchId), JournalFileName), FileMode.Append, FileAccess.Write, FileShare.Read);
        stream.Write(Encoding.UTF8.GetBytes(line));
        stream.Flush(flushToDisk: true);
    }

    public IReadOnlyList<JournalRecord> ReadJournal(string batchId)
    {
        var path = Path.Combine(BatchDirectory(batchId), JournalFileName);
        if (!File.Exists(path))
        {
            return [];
        }

        var records = new List<JournalRecord>();
        foreach (var line in File.ReadLines(path))
        {
            if (TryParse(line) is { } record)
            {
                records.Add(record);
            }
        }

        return records;
    }

    private static JournalRecord? TryParse(string line)
    {
        if (string.IsNullOrWhiteSpace(line))
        {
            return null;
        }

        try
        {
            return JsonSerializer.Deserialize(line, ImportJsonContext.Default.JournalRecord);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
