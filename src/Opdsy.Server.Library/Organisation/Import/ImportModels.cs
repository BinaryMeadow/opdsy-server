using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Serialization;

namespace Opdsy.Server.Library.Organisation.Import;

[JsonConverter(typeof(JsonStringEnumConverter<ImportBatchState>))]
public enum ImportBatchState
{
    Previewed,
    Running,
    Completed,
    Interrupted,
    Undoing,
    Undone,
    UndoInterrupted,
}

[JsonConverter(typeof(JsonStringEnumConverter<ImportItemState>))]
public enum ImportItemState
{
    Pending,
    Moved,
    Skipped,
    Failed,
    Restored,
    RestoreFailed,
}

public sealed record ImportPlanItem(int Index, string Source, string? Target, long Length, long LastWriteTicks, string? Title, string? SkipReason)
{
    public IReadOnlyList<string>? Authors { get; init; }
    public string? Isbn { get; init; }
    public string? Asin { get; init; }
}

public sealed record ImportPlan(
    string BatchId,
    int LibraryId,
    string IncomingPath,
    string LibraryRoot,
    string Template,
    DateTimeOffset CreatedAt,
    bool Truncated,
    IReadOnlyList<ImportPlanItem> Items)
{
    [JsonIgnore]
    public string Fingerprint => ComputeFingerprint(this);

    public static string ComputeFingerprint(ImportPlan plan)
    {
        ArgumentNullException.ThrowIfNull(plan);
        var builder = new StringBuilder();
        builder.Append(plan.BatchId).Append('\n').Append(plan.LibraryRoot).Append('\n').Append(plan.IncomingPath).Append('\n');
        foreach (var item in plan.Items)
        {
            builder.Append(item.Index).Append('\t').Append(item.Source).Append('\t').Append(item.Target).Append('\t')
                .Append(item.Length).Append('\t').Append(item.LastWriteTicks).Append('\t').Append(item.SkipReason).Append('\n');
        }

        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(builder.ToString())));
    }
}

public sealed record JournalRecord(string Op, DateTimeOffset At, int? Item = null, string? Detail = null);

public sealed record ImportItemView(int Index, string Source, string? Target, string? Title, ImportItemState State, string? Detail)
{
    public IReadOnlyList<string>? Authors { get; init; }
    public string? Isbn { get; init; }
    public string? Asin { get; init; }
}

public sealed record ImportBatchView(
    string BatchId,
    int LibraryId,
    DateTimeOffset CreatedAt,
    ImportBatchState State,
    string Fingerprint,
    bool Truncated,
    int Planned,
    int Moved,
    int Skipped,
    int Failed,
    int Restored,
    IReadOnlyList<ImportItemView> Items);

public sealed record ConfirmImportRequest(string? Fingerprint);

[JsonSourceGenerationOptions(WriteIndented = false, UseStringEnumConverter = true)]
[JsonSerializable(typeof(ImportPlan))]
[JsonSerializable(typeof(JournalRecord))]
internal sealed partial class ImportJsonContext : JsonSerializerContext;
