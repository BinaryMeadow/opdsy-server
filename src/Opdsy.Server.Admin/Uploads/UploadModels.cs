using System.Text.Json.Serialization;

namespace Opdsy.Server.Admin.Uploads;

[JsonConverter(typeof(JsonStringEnumConverter<UploadFileState>))]
public enum UploadFileState
{
    Accepted,
    Imported,
    Rejected,
}

public sealed record UploadFileResult(string FileName, UploadFileState State, string? StoredAs, string? Target, string? Error);

public sealed record UploadResult(int LibraryId, int Imported, int Rejected, IReadOnlyList<UploadFileResult> Files);
