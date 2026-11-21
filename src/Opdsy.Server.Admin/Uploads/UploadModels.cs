using System.Text.Json.Serialization;

namespace Opdsy.Server.Admin.Uploads;

[JsonConverter(typeof(JsonStringEnumConverter<UploadFileState>))]
public enum UploadFileState
{
    Imported,
    Pending,
    Rejected,
}

public sealed record UploadFileResult(string FileName, UploadFileState State, string? StoredAs, string? Target, string? Error);

public sealed record UploadResult(int LibraryId, string? BatchId, int Imported, int Pending, int Rejected, IReadOnlyList<UploadFileResult> Files);
