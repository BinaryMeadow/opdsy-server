using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Opdsy.Server.Admin.Libraries;
using Opdsy.Server.Auth;
using Opdsy.Server.Auth.Audit;
using Opdsy.Server.Auth.Users;
using Opdsy.Server.Data;
using Opdsy.Server.Library.Configuration;
using Opdsy.Server.Metadata;
using Opdsy.Server.Metadata.Covers;

namespace Opdsy.Server.Admin.OnlineMetadata;

public sealed record ContributorView(
    int Id,
    string Name,
    string? SortAs,
    string? Biography,
    bool HasPhoto,
    string? PhotoUrl,
    string? MetadataSource,
    DateTimeOffset? MetadataUpdatedAt,
    int PublicationCount);

public sealed record ContributorRefreshView(ContributorView Contributor, bool Updated, IReadOnlyList<ProviderOutcome> Providers);

public sealed class ContributorMetadataService(
    OpdsyDbContext db,
    OnlineMetadataClient client,
    OnlineMetadataSettingsService settings,
    IOptions<LibraryOptions> options,
    TimeProvider time,
    IAuditLog audit) : IContributorPhotos
{
    public const string DirectoryName = "authors";
    public const int PhotoWidth = 512;
    public const int MaxBiography = 20_000;
    public const int MaxListLimit = 200;

    public async Task<IReadOnlyList<ContributorView>> ListAsync(string? query, int? limit, CancellationToken cancellationToken)
    {
        var contributors = db.Contributors.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(query))
        {
            var pattern = "%" + query.Trim().Replace("\\", "\\\\", StringComparison.Ordinal).Replace("%", "\\%", StringComparison.Ordinal).Replace("_", "\\_", StringComparison.Ordinal) + "%";
            contributors = contributors.Where(c => EF.Functions.Like(c.Name, pattern, "\\"));
        }

        var rows = await contributors.OrderBy(c => c.Name).Take(Math.Clamp(limit ?? 50, 1, MaxListLimit))
            .Select(c => new { Contributor = c, Count = c.Publications.Select(p => p.PublicationId).Distinct().Count() })
            .ToListAsync(cancellationToken);
        return [.. rows.Select(r => View(r.Contributor, r.Count))];
    }

    public async Task<ContributorView?> GetAsync(int id, CancellationToken cancellationToken)
    {
        var row = await db.Contributors.AsNoTracking().Where(c => c.Id == id)
            .Select(c => new { Contributor = c, Count = c.Publications.Select(p => p.PublicationId).Distinct().Count() })
            .FirstOrDefaultAsync(cancellationToken);
        return row is null ? null : View(row.Contributor, row.Count);
    }

    public async Task<ContributorPhoto?> PhotoAsync(int id, CancellationToken cancellationToken)
    {
        var mediaType = await db.Contributors.AsNoTracking().Where(c => c.Id == id).Select(c => c.PhotoMediaType).FirstOrDefaultAsync(cancellationToken);
        if (mediaType is null)
        {
            return null;
        }

        var path = PhotoPath(id, mediaType);
        return File.Exists(path) ? new ContributorPhoto(path, mediaType) : null;
    }

    public async Task<int> DeleteUnusedPhotosAsync(DateTimeOffset writtenBefore, CancellationToken cancellationToken)
    {
        var directory = Path.Combine(options.Value.ConfigDirectory, DirectoryName);
        if (!Directory.Exists(directory))
        {
            return 0;
        }

        var photos = await db.Contributors.AsNoTracking().Where(c => c.PhotoMediaType != null)
            .Select(c => new { c.Id, c.PhotoMediaType })
            .ToListAsync(cancellationToken);
        var keep = photos.Select(p => Path.GetFullPath(PhotoPath(p.Id, p.PhotoMediaType!))).ToHashSet(StringComparer.Ordinal);
        var removed = 0;
        foreach (var file in new DirectoryInfo(directory).EnumerateFiles())
        {
            if (!keep.Contains(file.FullName) && file.LastWriteTimeUtc < writtenBefore.UtcDateTime)
            {
                file.Delete();
                removed++;
            }
        }

        return removed;
    }

    public async Task<AdminResult<ContributorRefreshView>> RefreshAsync(int id, AuditActor actor, CancellationToken cancellationToken)
    {
        if (!(await settings.GetAsync(cancellationToken)).IsActive)
        {
            return AdminResult.Fail<ContributorRefreshView>(StatusCodes.Status409Conflict, "Online metadata is turned off. Enable it in the metadata settings first.");
        }

        var contributor = await db.Contributors.FirstOrDefaultAsync(c => c.Id == id, cancellationToken);
        if (contributor is null)
        {
            return AdminResult.Fail<ContributorRefreshView>(StatusCodes.Status404NotFound, "The contributor does not exist.");
        }

        var (found, outcomes) = await client.FindAuthorAsync(contributor.Name, cancellationToken);
        var updated = false;
        if (found is not null)
        {
            var biography = Biography(found.Biography);
            if (biography is not null)
            {
                contributor.Biography = biography;
                updated = true;
            }

            if (found.PhotoUrl is not null && await StorePhotoAsync(contributor.Id, contributor.PhotoMediaType, found.Provider, found.PhotoUrl, cancellationToken) is { } photoType)
            {
                contributor.PhotoMediaType = photoType;
                updated = true;
            }

            if (updated)
            {
                contributor.MetadataSource = found.Provider;
                contributor.MetadataUpdatedAt = time.GetUtcNow();
                await db.SaveChangesAsync(cancellationToken);
                await audit.WriteAsync(new AuditEntry(AuditEventTypes.ContributorMetadataRefreshed, actor, $"Refreshed contributor {contributor.Id} '{contributor.Name}' from {found.Provider}."), cancellationToken);
            }
        }

        var view = await GetAsync(id, cancellationToken);
        return AdminResult.Ok(new ContributorRefreshView(view!, updated, outcomes));
    }

    internal static string? Biography(string? value)
    {
        var sanitised = DescriptionSanitiser.Sanitise(value);
        if (string.IsNullOrWhiteSpace(sanitised))
        {
            return null;
        }

        return sanitised.Length > MaxBiography ? sanitised[..MaxBiography] : sanitised;
    }

    private async Task<string?> StorePhotoAsync(int id, string? previousType, string provider, Uri url, CancellationToken cancellationToken)
    {
        var image = await client.FetchImageAsync(provider, url, cancellationToken);
        if (image is null)
        {
            return null;
        }

        var processed = CoverImageProcessor.Process(image.Data, [PhotoWidth]);
        if (processed is null || processed.Thumbnails.Count == 0)
        {
            return null;
        }

        var photo = processed.Thumbnails[0];
        var directory = Path.Combine(options.Value.ConfigDirectory, DirectoryName);
        Directory.CreateDirectory(directory);
        var path = PhotoPath(id, photo.MediaType);
        var temporary = path + ".tmp";
        await File.WriteAllBytesAsync(temporary, photo.Data, cancellationToken);
        File.Move(temporary, path, overwrite: true);
        if (previousType is not null && previousType != photo.MediaType)
        {
            File.Delete(PhotoPath(id, previousType));
        }

        return photo.MediaType;
    }

    private string PhotoPath(int id, string mediaType) =>
        Path.Combine(options.Value.ConfigDirectory, DirectoryName, $"{id}{Extension(mediaType)}");

    private static string Extension(string mediaType) => mediaType switch
    {
        "image/png" => ".png",
        "image/webp" => ".webp",
        "image/gif" => ".gif",
        _ => ".jpg",
    };

    private static ContributorView View(Data.Entities.Contributor c, int count) => new(
        c.Id,
        c.Name,
        c.SortAs,
        c.Biography,
        c.PhotoMediaType is not null,
        c.PhotoMediaType is null ? null : $"/api/admin/contributors/{c.Id}/photo",
        c.MetadataSource,
        c.MetadataUpdatedAt,
        count);
}
