using System.Text.Json.Serialization;

namespace Opdsy.Server.Admin.Duplicates;

[JsonConverter(typeof(JsonStringEnumConverter<DuplicateKind>))]
public enum DuplicateKind
{
    Exact,
    Likely,
}

public sealed record DuplicateFile(
    int Id,
    int LibraryId,
    string LibraryName,
    string RelativePath,
    string MediaType,
    long Length,
    string? ContentHash,
    int? PublicationId,
    string? PublicationTitle,
    bool CanDelete);

public sealed record DuplicateGroup(DuplicateKind Kind, string Key, string? Title, string? Author, long TotalBytes, IReadOnlyList<DuplicateFile> Files);
