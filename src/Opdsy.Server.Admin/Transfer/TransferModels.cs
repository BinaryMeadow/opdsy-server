using System.Text.Json;
using System.Text.Json.Serialization;
using Opdsy.Server.Auth.Transfer;
using Opdsy.Server.Library.Configuration;
using Opdsy.Server.Library.Publications;

namespace Opdsy.Server.Admin.Transfer;

public sealed record TransferManifest(string Format, int Version, DateTimeOffset CreatedAt, string? ServerVersion);

public sealed record TransferSetting(string Key, string Value);

public sealed record TransferLibrary(string Name, bool Restricted, bool AllowAnonymous, LibraryDefinition? Definition);

public sealed record TransferConfiguration(IReadOnlyList<TransferLibrary> Libraries, IReadOnlyList<TransferSetting> Settings);

public sealed record TransferMetadataEdit(string Kind, MetadataOverride? Override, string? EditedBy, DateTimeOffset EditedAt);

public sealed record TransferMetadata(string Library, string Path, MetadataOverride? Override, IReadOnlyList<TransferMetadataEdit> History);

public sealed record TransferProgress(
    string UserName,
    string Library,
    string Path,
    string? Document,
    double? Progression,
    int? Page,
    bool IsFinished,
    DateTimeOffset Modified);

public sealed record TransferFavourite(string UserName, string Library, string Path, DateTimeOffset AddedAt);

public sealed record TransferFolderFavourite(string UserName, string Library, string Path, DateTimeOffset AddedAt);

public sealed record TransferAnnotation(string UserName, string Library, string Path, string Id, DateTimeOffset Modified, string Document);

public sealed record TransferContents(
    TransferManifest Manifest,
    TransferConfiguration Configuration,
    IReadOnlyList<UserRecord> Users,
    IReadOnlyList<TransferMetadata> Metadata,
    IReadOnlyList<TransferProgress> Progress)
{
    public IReadOnlyList<TransferFavourite> Favourites { get; init; } = [];

    public IReadOnlyList<TransferAnnotation> Annotations { get; init; } = [];

    public IReadOnlyList<TransferFolderFavourite> FolderFavourites { get; init; } = [];
}

public sealed record PendingTransfer(IReadOnlyList<TransferMetadata> Metadata, IReadOnlyList<TransferProgress> Progress)
{
    public static PendingTransfer Empty { get; } = new([], []);

    public IReadOnlyList<TransferFavourite> Favourites { get; init; } = [];

    public IReadOnlyList<TransferAnnotation> Annotations { get; init; } = [];

    [JsonIgnore]
    public int Count => Metadata.Count + Progress.Count + Favourites.Count + Annotations.Count;

    [JsonIgnore]
    public bool IsEmpty => Count == 0;
}

public sealed record ImportSummary(
    int UsersImported,
    IReadOnlyList<string> UsersSkipped,
    int LibrariesImported,
    int SettingsImported,
    int MetadataImported,
    int ProgressImported,
    int FavouritesImported,
    int AnnotationsImported,
    int Pending,
    IReadOnlyList<string> Warnings);

public sealed record UserProgressEntry(
    string Title,
    string Library,
    string Path,
    string? Document,
    double? Progression,
    int? Page,
    bool IsFinished,
    DateTimeOffset Modified);

public sealed record UserProgressExport(string UserName, DateTimeOffset ExportedAt, IReadOnlyList<UserProgressEntry> Progress);

[JsonSourceGenerationOptions(
    JsonSerializerDefaults.Web,
    WriteIndented = true,
    UseStringEnumConverter = true,
    UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
    RespectNullableAnnotations = true,
    RespectRequiredConstructorParameters = true)]
[JsonSerializable(typeof(TransferManifest))]
[JsonSerializable(typeof(TransferConfiguration))]
[JsonSerializable(typeof(IReadOnlyList<UserRecord>))]
[JsonSerializable(typeof(IReadOnlyList<TransferMetadata>))]
[JsonSerializable(typeof(IReadOnlyList<TransferProgress>))]
[JsonSerializable(typeof(IReadOnlyList<TransferFavourite>))]
[JsonSerializable(typeof(IReadOnlyList<TransferAnnotation>))]
[JsonSerializable(typeof(IReadOnlyList<TransferFolderFavourite>))]
[JsonSerializable(typeof(PendingTransfer))]
[JsonSerializable(typeof(UserProgressExport))]
internal sealed partial class TransferJsonContext : JsonSerializerContext;
