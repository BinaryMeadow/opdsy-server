using Opdsy.Server.Auth.Transfer;
using Opdsy.Server.Library.Publications;
using Opdsy.Server.Metadata;

namespace Opdsy.Server.Admin.Transfer;

public static class TransferValidator
{
    public const string SettingPrefix = "admin.";
    public const int MaxLibraries = 1000;
    public const int MaxSettings = 1000;
    public const int MaxMetadata = 500_000;
    public const int MaxProgress = 2_000_000;
    public const int MaxText = 20_000;
    public const int MaxListItems = 500;
    private const int MaxErrors = 50;
    private const int MaxName = 200;
    private const int MaxPath = 4096;

    public static IReadOnlyList<string> Validate(TransferContents contents)
    {
        ArgumentNullException.ThrowIfNull(contents);
        var errors = new List<string>();
        errors.AddRange(ValidateConfiguration(contents.Configuration));
        errors.AddRange(UserTransfer.Validate(contents.Users));
        errors.AddRange(ValidateMetadata(contents.Metadata));
        errors.AddRange(ValidateProgress(contents.Progress));
        errors.AddRange(ValidateFavourites(contents.Favourites));
        errors.AddRange(ValidateAnnotations(contents.Annotations));
        errors.AddRange(ValidateFolderFavourites(contents.FolderFavourites));
        return [.. errors.Take(MaxErrors)];
    }

    private static IEnumerable<string> ValidateConfiguration(TransferConfiguration configuration)
    {
        if (configuration.Libraries.Count > MaxLibraries || configuration.Settings.Count > MaxSettings)
        {
            yield return "The configuration has too many entries.";
            yield break;
        }

        if (configuration.Libraries.Any(l => l is null || !IsName(l.Name)))
        {
            yield return "A library name is missing or too long.";
        }

        if (configuration.Settings.Any(s => s is null || !s.Key.StartsWith(SettingPrefix, StringComparison.Ordinal) || s.Key.Length > MaxName || s.Value.Length > MaxText))
        {
            yield return "Only administration settings can be imported.";
        }
    }

    private static IEnumerable<string> ValidateMetadata(IReadOnlyList<TransferMetadata> metadata)
    {
        if (metadata.Count > MaxMetadata)
        {
            yield return "The archive has too many metadata edits.";
            yield break;
        }

        for (var index = 0; index < metadata.Count; index++)
        {
            var item = metadata[index];
            if (item is null || !IsName(item.Library) || !IsRelativePath(item.Path))
            {
                yield return $"Metadata {index}: the library or path is not valid.";
                continue;
            }

            if (!IsOverride(item.Override) || item.History.Count > MetadataOverrideService.MaxHistory || !item.History.All(IsEdit))
            {
                yield return $"Metadata {index}: the edit or its history is not valid.";
            }
        }
    }

    private static IEnumerable<string> ValidateProgress(IReadOnlyList<TransferProgress> progress)
    {
        if (progress.Count > MaxProgress)
        {
            yield return "The archive has too many reading positions.";
            yield break;
        }

        for (var index = 0; index < progress.Count; index++)
        {
            var item = progress[index];
            if (item is null || !IsName(item.UserName) || !IsName(item.Library) || !IsRelativePath(item.Path)
                || item.Progression is < 0 or > 1 or double.NaN || item.Page is < 0 || item.Document is { Length: > MaxPath })
            {
                yield return $"Reading position {index} is not valid.";
            }
        }
    }

    private static IEnumerable<string> ValidateFavourites(IReadOnlyList<TransferFavourite> favourites)
    {
        if (favourites.Count > MaxProgress)
        {
            yield return "The archive has too many favourites.";
            yield break;
        }

        for (var index = 0; index < favourites.Count; index++)
        {
            var item = favourites[index];
            if (item is null || !IsName(item.UserName) || !IsName(item.Library) || !IsRelativePath(item.Path))
            {
                yield return $"Favourite {index} is not valid.";
            }
        }
    }

    private static IEnumerable<string> ValidateFolderFavourites(IReadOnlyList<TransferFolderFavourite> favourites)
    {
        if (favourites.Count > MaxProgress)
        {
            yield return "The archive has too many folder favourites.";
            yield break;
        }

        for (var index = 0; index < favourites.Count; index++)
        {
            var item = favourites[index];
            if (item is null || !IsName(item.UserName) || !IsName(item.Library) || item.Path is null || (item.Path.Length > 0 && !IsRelativePath(item.Path)))
            {
                yield return $"Folder favourite {index} is not valid.";
            }
        }
    }

    private static IEnumerable<string> ValidateAnnotations(IReadOnlyList<TransferAnnotation> annotations)
    {
        if (annotations.Count > MaxProgress)
        {
            yield return "The archive has too many annotations.";
            yield break;
        }

        for (var index = 0; index < annotations.Count; index++)
        {
            var item = annotations[index];
            if (item is null || !IsName(item.UserName) || !IsName(item.Library) || !IsRelativePath(item.Path) || !TransferAnnotations.IsValid(item))
            {
                yield return $"Annotation {index} is not valid.";
            }
        }
    }

    private static bool IsEdit(TransferMetadataEdit? edit) =>
        edit is not null && MetadataEditKinds.IsKnown(edit.Kind) && IsOverride(edit.Override) && edit.EditedBy is not { Length: > 64 };

    private static bool IsOverride(MetadataOverride? value) =>
        value is null || (Texts(value).All(t => t is not { Length: > MaxText })
            && (value.Authors?.Count ?? 0) <= MaxListItems
            && (value.Tags?.Count ?? 0) <= MaxListItems
            && BookRating.IsValid(value.Rating));

    private static IEnumerable<string?> Texts(MetadataOverride value) =>
        [value.Title, value.SortTitle, value.Subtitle, value.Language, value.Publisher, value.Description, value.Series, .. value.Authors ?? [], .. value.Tags ?? []];

    private static bool IsName(string? value) => !string.IsNullOrWhiteSpace(value) && value.Length <= MaxName && !value.Any(char.IsControl);

    private static bool IsRelativePath(string? value) =>
        !string.IsNullOrWhiteSpace(value) && value.Length <= MaxPath && !value.Any(char.IsControl)
        && !Path.IsPathRooted(value) && !value.Split('/', '\\').Any(segment => segment == "..");
}
