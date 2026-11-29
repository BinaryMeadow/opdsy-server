namespace Opdsy.Server.Admin.Publications;

public sealed record PublicationListItem(int Id, string Title, string? Authors, string? Language, DateTimeOffset Modified, bool Unavailable, bool HasOverride, int Files, bool HasSuggestion = false);

public sealed record PagedResult<T>(int Total, int Skip, int Take, IReadOnlyList<T> Items);

public sealed record FileListItem(int Id, int LibraryId, string LibraryName, string RelativePath, string MediaType, long Length, bool IsMissing, DateTimeOffset? MissingSince, string? ScanError, int? PublicationId, string? PublicationTitle, string State);

public sealed record PublicationFile(int Id, int LibraryId, string RelativePath, string MediaType, long Length, bool IsMissing, string? ScanError);

public sealed record PublicationDetail(
    int Id,
    string Identifier,
    string Title,
    DateTimeOffset Added,
    DateTimeOffset Modified,
    DateTimeOffset? UnavailableSince,
    bool HasCover,
    bool CustomCover,
    IReadOnlyList<PublicationFile> Files,
    Library.Publications.PublicationMetadataView Metadata,
    bool CanDelete,
    PublicationMatchView? Match = null);

public sealed record PublicationMatchView(string Provider, string ProviderName, DateTimeOffset? MatchedAt);

public static class FileStates
{
    public const string Missing = "missing";
    public const string Unindexed = "unindexed";
    public const string Stale = "stale";

    public static bool IsKnown(string? state) => state is Missing or Unindexed or Stale;
}

public sealed record PublicationListQuery(string? Query, int? LibraryId, string? Status, string? Sort, int Skip, int Take, string? Author = null, string? Series = null);

public static class PublicationListStatus
{
    public const string Suggested = "suggested";
    public const string Edited = "edited";
    public const string NotEdited = "not-edited";
    public const string Unavailable = "unavailable";

    public static bool IsKnown(string? value) => value is null or "" or Suggested or Edited or NotEdited or Unavailable;
}

public static class PublicationListSort
{
    public const string Title = "title";
    public const string TitleDescending = "title-desc";
    public const string Author = "author";
    public const string Added = "added";
    public const string Modified = "modified";

    public static bool IsKnown(string? value) => value is null or "" or Title or TitleDescending or Author or Added or Modified;
}
