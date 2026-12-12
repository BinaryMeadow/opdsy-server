namespace Opdsy.Server.Opds.Web;

public sealed record WebPerson(int Id, string Name);

public sealed record WebNamed(int Id, string Name);

public sealed record WebProgress(double Progression, bool Finished, DateTimeOffset Modified);

public sealed record WebRating(double Value, int? Count, string? Source);

public sealed record WebCard(
    int Id,
    string Title,
    IReadOnlyList<WebPerson> Authors,
    WebNamed? Series,
    decimal? SeriesPosition,
    IReadOnlyList<string> Formats,
    string Kind,
    DateTimeOffset Added,
    DateOnly? Published,
    string? Language,
    string? Cover,
    WebProgress? Progress,
    bool Unavailable,
    bool Favourite = false,
    WebRating? Rating = null);

public sealed record WebPage<T>(int Total, int Skip, int Take, IReadOnlyList<T> Items);

public sealed record WebShelf(string Key, string Title, int? LibraryId, int Total, IReadOnlyList<WebCard> Items);

public sealed record WebFavouriteFolder(int LibraryId, string Path, string Name, int Count, string? Cover = null, bool Read = false);

public sealed record WebHome(IReadOnlyList<WebShelf> Shelves, IReadOnlyList<WebFavouriteFolder> Folders);

public sealed record WebLibrarySummary(
    int Id,
    string Name,
    int Count,
    [property: System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter<Opdsy.Server.Data.Entities.LibraryKind>))] Opdsy.Server.Data.Entities.LibraryKind Kind,
    [property: System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter<Opdsy.Server.Data.Entities.OrganisationMode>))] Opdsy.Server.Data.Entities.OrganisationMode Organisation = Opdsy.Server.Data.Entities.OrganisationMode.Filesystem);

public sealed record WebFolder(string Name, string Path, int Count, string? Cover = null, bool Favourite = false, bool Read = false);

public sealed record WebFolders(int LibraryId, string Path, IReadOnlyList<WebFolder> Folders, bool? Favourite = null);

public sealed record WebFacetValue(string Value, string Label, int Count);

public sealed record WebFacets(
    IReadOnlyList<WebFacetValue> Libraries,
    IReadOnlyList<WebFacetValue> Formats,
    IReadOnlyList<WebFacetValue> Authors,
    IReadOnlyList<WebFacetValue> Series,
    IReadOnlyList<WebFacetValue> Tags,
    IReadOnlyList<WebFacetValue> Languages);

public sealed record WebContributor(int Id, string Name, string Role);

public sealed record WebFile(int Id, string MediaType, string FileName, long Length, int LibraryId, string LibraryName, double? Duration, string? TrackTitle, string RelativePath);

public sealed record WebReaders(bool Epub, bool Pages, bool Pdf, bool Audio);

public sealed record WebPublicationDetail(
    WebCard Card,
    string? Subtitle,
    string? Description,
    string? Publisher,
    int? NumberOfPages,
    int? EstimatedPages,
    double? Duration,
    string? ReadingProgression,
    IReadOnlyList<WebContributor> Contributors,
    IReadOnlyList<WebNamed> Tags,
    IReadOnlyList<WebFile> Files,
    IReadOnlyList<WebNamed> Collections,
    IReadOnlyList<WebCard> SeriesItems,
    WebReaders Readers,
    string? Preview,
    bool Favourite,
    string Identifier,
    bool AudiobookPackage);

public sealed record WebSeries(int Id, string Name, int Total, IReadOnlyList<WebCard> Items);

public sealed record WebAuthor(int Id, string Name, string? SortAs, string? Biography, string? Photo, int Total, IReadOnlyList<WebCard> Items);

public sealed record WebCollectionSummary(int Id, string Name, string? Description, int Count, int? CoverPublicationId, string? Cover, DateTimeOffset UpdatedAt);

public sealed record WebCollectionDetail(int Id, string Name, string? Description, DateTimeOffset UpdatedAt, int Total, IReadOnlyList<WebCard> Items);

public sealed record WebPageItem(int Index, string MediaType, int? Width, int? Height);

public sealed record WebPages(int FileId, string MediaType, string? ReadingProgression, IReadOnlyList<WebPageItem> Pages);

public sealed record WebTrack(int Index, int FileId, string MediaType, string? Title, double Duration, double Start);

public sealed record WebChapter(string Title, double Start);

public sealed record WebAudiobook(double Duration, IReadOnlyList<WebTrack> Tracks, IReadOnlyList<WebChapter> Chapters);

public sealed record WebEpubSpineItem(int Index, string Href, string MediaType, bool Linear, long Size);

public sealed record WebEpubTocEntry(string Label, string Href, int Depth);

public sealed record WebEpub(int FileId, string? Title, string? Direction, IReadOnlyList<WebEpubSpineItem> Spine, IReadOnlyList<WebEpubTocEntry> Toc);
