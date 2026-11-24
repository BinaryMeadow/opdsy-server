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

public sealed record AuthorDuplicateVariant(int Id, string Name, int Publications);

public sealed record AuthorDuplicateGroup(string Key, string Suggested, int TotalPublications, IReadOnlyList<AuthorDuplicateVariant> Variants);

public sealed record AuthorMergeRequest(IReadOnlyList<int>? ContributorIds, string? Name);

public sealed record AuthorMergeResult(int Publications);
