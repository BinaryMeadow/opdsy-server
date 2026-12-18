using System.Diagnostics.CodeAnalysis;

namespace Opdsy.Server.Data.Entities;

public sealed class Library
{
    public int Id { get; set; }
    public required string Name { get; set; }
    public required string RootPath { get; set; }
    public OrganisationMode OrganisationMode { get; set; } = OrganisationMode.Filesystem;
    public LibraryKind Kind { get; set; } = LibraryKind.Mixed;
    public int Position { get; set; }
    public List<string> IncludePatterns { get; set; } = [];
    public List<string> ExcludePatterns { get; set; } = [];
    public bool IsOffline { get; set; }
    public bool IsRestricted { get; set; }
    public bool AllowAnonymous { get; set; }
    public bool ExcludeFromAuthors { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public ICollection<LibraryFile> Files { get; } = [];
    public ICollection<LibraryScan> Scans { get; } = [];
    public ICollection<LibraryUserAccess> UserAccess { get; } = [];
}

public sealed class LibraryUserAccess
{
    public int LibraryId { get; set; }
    public Library? Library { get; set; }
    public int UserId { get; set; }
    public User? User { get; set; }
}

public sealed class LibraryScan
{
    public int Id { get; set; }
    public int LibraryId { get; set; }
    public Library? Library { get; set; }
    public DateTimeOffset StartedAt { get; set; }
    public DateTimeOffset? CompletedAt { get; set; }
    public int FilesProcessed { get; set; }
    public int FilesFailed { get; set; }
}

public enum LibraryKind
{
    Mixed = 0,
    Books = 1,
    Comics = 2,
    Audiobooks = 3,
    Pdfs = 4,
}

public enum OrganisationMode
{
    Filesystem = 0,
    Managed = 1,
    Hybrid = 2,
}

public sealed class LibraryFile
{
    public int Id { get; set; }
    public int LibraryId { get; set; }
    public Library? Library { get; set; }
    public required string RelativePath { get; set; }
    public required string MediaType { get; set; }
    public long Length { get; set; }
    public DateTimeOffset LastModified { get; set; }
    public string? ContentHash { get; set; }
    public bool IsMissing { get; set; }
    public DateTimeOffset? MissingSince { get; set; }
    public int? LastSeenScanId { get; set; }
    public int ExtractionVersion { get; set; }
    public string? ScanError { get; set; }
    public int Position { get; set; }
    public double? Duration { get; set; }
    public int? Bitrate { get; set; }
    public string? TrackTitle { get; set; }
    public long? Crc32 { get; set; }
    public bool HasUndecodablePages { get; set; }
    public string? FolderPath { get; set; }
    public int? PublicationId { get; set; }
    public Publication? Publication { get; set; }
}

public sealed class Publication
{
    public int Id { get; set; }
    public required string Identifier { get; set; }
    public required string Title { get; set; }
    public string? SortTitle { get; set; }
    public string? Subtitle { get; set; }
    public string? Description { get; set; }
    public string? Language { get; set; }
    public string? Publisher { get; set; }
    public DateOnly? Published { get; set; }
    public DateTimeOffset Modified { get; set; }
    public DateTimeOffset Added { get; set; }
    public DateTimeOffset? UnavailableSince { get; set; }
    public string? ExtractedMetadata { get; set; }
    public PublicationMetadataOverride? MetadataOverride { get; set; }
    public int? SeriesId { get; set; }
    public Series? Series { get; set; }
    public decimal? SeriesPosition { get; set; }
    public int? NumberOfPages { get; set; }
    public int? WordCount { get; set; }
    public double? Duration { get; set; }
    public string? ReadingProgression { get; set; }
    public double? Rating { get; set; }
    public int? RatingCount { get; set; }
    public string? RatingSource { get; set; }
    public string? MetadataProvider { get; set; }
    public string? MetadataCandidateId { get; set; }
    public DateTimeOffset? MetadataMatchedAt { get; set; }
    public PublicationAccessibility? Accessibility { get; set; }
    public List<PublicationGroup> Groups { get; set; } = [];
    public ICollection<LibraryFile> Files { get; } = [];
    public ICollection<PublicationContributor> Contributors { get; } = [];
    public ICollection<Tag> Tags { get; } = [];
    public ICollection<Image> Images { get; } = [];
    public ICollection<CollectionItem> CollectionItems { get; } = [];
}

[SuppressMessage("Naming", "CA1711:Identifiers should not have incorrect suffix", Justification = "Collection is the OPDS domain term exposed in belongsTo.collection.")]
public sealed class Collection
{
    public int Id { get; set; }
    public Guid Uid { get; set; }
    public int OwnerUserId { get; set; }
    public User? Owner { get; set; }
    public required string Name { get; set; }
    public string? Description { get; set; }
    public bool ShowOnHome { get; set; }
    public int? HomeOrder { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public DateTimeOffset? DeletedAt { get; set; }
    public ICollection<CollectionItem> Items { get; } = [];
}

public sealed class CollectionItem
{
    public int CollectionId { get; set; }
    public Collection? Collection { get; set; }
    public int PublicationId { get; set; }
    public Publication? Publication { get; set; }
    public int Position { get; set; }
    public DateTimeOffset AddedAt { get; set; }
}

public sealed class PublicationAccessibility
{
    public List<string> ConformsTo { get; set; } = [];
    public List<string> AccessModes { get; set; } = [];
    public List<string> AccessModesSufficient { get; set; } = [];
    public List<string> Features { get; set; } = [];
    public List<string> Hazards { get; set; } = [];
    public string? Summary { get; set; }
    public string? CertifiedBy { get; set; }
    public string? Credential { get; set; }
    public string? Report { get; set; }
}

public sealed class PublicationGroup
{
    public required string Name { get; set; }
    public required string Kind { get; set; }
    public decimal? Position { get; set; }
}

public sealed class PublicationMetadataOverride
{
    public int PublicationId { get; set; }
    public Publication? Publication { get; set; }
    public required string Metadata { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}

public sealed class Contributor
{
    public int Id { get; set; }
    public required string Name { get; set; }
    public string? SortAs { get; set; }
    public string? Biography { get; set; }
    public string? PhotoMediaType { get; set; }
    public string? MetadataSource { get; set; }
    public DateTimeOffset? MetadataUpdatedAt { get; set; }
    public ICollection<PublicationContributor> Publications { get; } = [];
}

public sealed class PublicationContributor
{
    public int PublicationId { get; set; }
    public Publication? Publication { get; set; }
    public int ContributorId { get; set; }
    public Contributor? Contributor { get; set; }
    public required string Role { get; set; }
    public int Position { get; set; }
}

public sealed class Series
{
    public int Id { get; set; }
    public required string Name { get; set; }
    public string? SortAs { get; set; }
    public ICollection<Publication> Publications { get; } = [];
}

public sealed class Tag
{
    public int Id { get; set; }
    public required string Name { get; set; }
    public string? Code { get; set; }
    public string? Scheme { get; set; }
    public ICollection<Publication> Publications { get; } = [];
}

public sealed class Image
{
    public int Id { get; set; }
    public int PublicationId { get; set; }
    public Publication? Publication { get; set; }
    public required string Rel { get; set; }
    public required string MediaType { get; set; }
    public int Width { get; set; }
    public int Height { get; set; }
    public required string CachePath { get; set; }
}

public sealed class User
{
    public int Id { get; set; }
    public required string UserName { get; set; }
    public string? DisplayName { get; set; }
    public string? Avatar { get; set; }
    public required string PasswordHash { get; set; }
    public bool IsAdmin { get; set; }
    public bool IsDisabled { get; set; }
    public bool LimitedLibraryAccess { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public ICollection<AppPassword> AppPasswords { get; } = [];
    public ICollection<LibraryUserAccess> LibraryAccess { get; } = [];
}

public sealed class AppPassword
{
    public int Id { get; set; }
    public int UserId { get; set; }
    public User? User { get; set; }
    public required string Name { get; set; }
    public required string Prefix { get; set; }
    public required string PasswordHash { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? LastUsedAt { get; set; }
    public DateTimeOffset? RevokedAt { get; set; }
}

public sealed class AuditEvent
{
    public long Id { get; set; }
    public DateTimeOffset OccurredAt { get; set; }
    public required string Type { get; set; }
    public int? UserId { get; set; }
    public string? UserName { get; set; }
    public string? RemoteAddress { get; set; }
    public string? Detail { get; set; }
}

public sealed class MetadataFieldLock
{
    public int PublicationId { get; set; }
    public Publication? Publication { get; set; }
    public required string Field { get; set; }
    public string? LockedBy { get; set; }
    public DateTimeOffset LockedAt { get; set; }
}

public sealed class MetadataSuggestion
{
    public int Id { get; set; }
    public int PublicationId { get; set; }
    public Publication? Publication { get; set; }
    public required string Provider { get; set; }
    public required string CandidateId { get; set; }
    public double Score { get; set; }
    public required string Fields { get; set; }
    public required string Candidate { get; set; }
    public required string Status { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? ResolvedAt { get; set; }
    public string? ResolvedBy { get; set; }
}

public sealed class MetadataCacheEntry
{
    public required string Key { get; set; }
    public required string Provider { get; set; }
    public string? Body { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset ExpiresAt { get; set; }
}

public sealed class Setting
{
    public required string Key { get; set; }
    public required string Value { get; set; }
}

public sealed class ReadingProgress
{
    public int UserId { get; set; }
    public User? User { get; set; }
    public int PublicationId { get; set; }
    public Publication? Publication { get; set; }
    public string? Document { get; set; }
    public double? Progression { get; set; }
    public int? Page { get; set; }
    public bool IsFinished { get; set; }
    public DateTimeOffset Modified { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}

public sealed class Favourite
{
    public int UserId { get; set; }
    public User? User { get; set; }
    public int PublicationId { get; set; }
    public Publication? Publication { get; set; }
    public DateTimeOffset AddedAt { get; set; }
}

public sealed class FolderFavourite
{
    public int UserId { get; set; }
    public User? User { get; set; }
    public int LibraryId { get; set; }
    public Library? Library { get; set; }
    public required string Path { get; set; }
    public DateTimeOffset AddedAt { get; set; }
}

public sealed class Annotation
{
    public int UserId { get; set; }
    public User? User { get; set; }
    public required string Id { get; set; }
    public int PublicationId { get; set; }
    public Publication? Publication { get; set; }
    public required string Motivation { get; set; }
    public DateTimeOffset Created { get; set; }
    public DateTimeOffset Modified { get; set; }
    public required string Document { get; set; }
}

public sealed class PageIndex
{
    public int LibraryFileId { get; set; }
    public LibraryFile? LibraryFile { get; set; }
    public required string Signature { get; set; }
    public bool IsSolid { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public List<PageEntry> Pages { get; set; } = [];
}

public sealed class PageEntry
{
    public int LibraryFileId { get; set; }
    public int Index { get; set; }
    public required string EntryName { get; set; }
    public required string MediaType { get; set; }
    public int? Width { get; set; }
    public int? Height { get; set; }
    public long Length { get; set; }
}

public sealed class PublicationMetadataEdit
{
    public long Id { get; set; }
    public int PublicationId { get; set; }
    public Publication? Publication { get; set; }
    public required string Kind { get; set; }
    public string? Metadata { get; set; }
    public long? RestoredFromId { get; set; }
    public string? EditedBy { get; set; }
    public DateTimeOffset EditedAt { get; set; }
}
