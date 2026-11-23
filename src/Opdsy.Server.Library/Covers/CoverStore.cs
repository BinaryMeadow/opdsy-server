using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Opdsy.Server.Data;
using Opdsy.Server.Data.Entities;
using Opdsy.Server.Library.Paths;
using Opdsy.Server.Metadata;
using Opdsy.Server.Metadata.Covers;

namespace Opdsy.Server.Library.Covers;

public sealed record CoverImage(string FilePath, string MediaType, int Width, int Height);

public enum CoverUpdateResult
{
    Updated,
    NotFound,
    Invalid,
}

public sealed partial class CoverStore(ImageCache cache, BookReaderRegistry readers, CustomCoverStore custom, IServiceScopeFactory scopes, TimeProvider time, ILogger<CoverStore> logger)
{
    public const string FullRel = "cover";

    private const int RecompressBatch = 100;

    public static IReadOnlyList<int> ThumbnailWidths { get; } = [256, 512];

    public static string ThumbnailRel(int width) => $"thumbnail-{width}";

    public async Task StoreAsync(OpdsyDbContext db, Publication publication, byte[]? cover, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(publication);
        if (db.Entry(publication).State != EntityState.Added)
        {
            await db.Entry(publication).Collection(p => p.Images).LoadAsync(cancellationToken);
        }

        var rendered = Render(await custom.ReadAsync(publication.Identifier, cancellationToken) ?? cover);
        foreach (var stale in publication.Images.Where(i => rendered.All(r => r.Rel != i.Rel)).ToList())
        {
            publication.Images.Remove(stale);
            db.Images.Remove(stale);
        }

        if (rendered.Count == 0)
        {
            cache.RemovePrefix(Prefix(publication.Identifier));
            return;
        }

        foreach (var (rel, image) in rendered)
        {
            var key = Prefix(publication.Identifier) + rel + Extension(image.MediaType);
            await cache.WriteAsync(key, image.Data, cancellationToken);
            Upsert(publication, rel, key, image);
        }
    }

    public async Task<CoverImage?> OpenAsync(int publicationId, string rel, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<OpdsyDbContext>();
        var image = await db.Images.AsNoTracking().FirstOrDefaultAsync(i => i.PublicationId == publicationId && i.Rel == rel, cancellationToken);
        if (image is null)
        {
            return null;
        }

        if (!cache.Contains(image.CachePath))
        {
            if (!await RegenerateAsync(db, publicationId, cancellationToken))
            {
                return null;
            }

            image = await db.Images.AsNoTracking().FirstOrDefaultAsync(i => i.PublicationId == publicationId && i.Rel == rel, cancellationToken);
            if (image is null)
            {
                return null;
            }
        }

        return cache.TryGetPath(image.CachePath, out var path) ? new CoverImage(path, image.MediaType, image.Width, image.Height) : null;
    }

    public async Task<CoverUpdateResult> SetCustomAsync(OpdsyDbContext db, int publicationId, byte[] image, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(image);
        var publication = await db.Publications.FirstOrDefaultAsync(p => p.Id == publicationId, cancellationToken);
        if (publication is null)
        {
            return CoverUpdateResult.NotFound;
        }

        if (Render(image).Count == 0)
        {
            return CoverUpdateResult.Invalid;
        }

        await custom.WriteAsync(publication.Identifier, image, cancellationToken);
        cache.RemovePrefix(Prefix(publication.Identifier));
        await StoreAsync(db, publication, image, cancellationToken);
        publication.Modified = time.GetUtcNow();
        await db.SaveChangesAsync(cancellationToken);
        return CoverUpdateResult.Updated;
    }

    public async Task<CoverUpdateResult> ResetAsync(OpdsyDbContext db, int publicationId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(db);
        var publication = await db.Publications.FirstOrDefaultAsync(p => p.Id == publicationId, cancellationToken);
        if (publication is null)
        {
            return CoverUpdateResult.NotFound;
        }

        custom.Delete(publication.Identifier);
        cache.RemovePrefix(Prefix(publication.Identifier));
        await StoreAsync(db, publication, await ReadExtractedAsync(db, publicationId, cancellationToken), cancellationToken);
        publication.Modified = time.GetUtcNow();
        await db.SaveChangesAsync(cancellationToken);
        return CoverUpdateResult.Updated;
    }

    public bool HasCustom(string publicationIdentifier) => custom.Exists(publicationIdentifier);

    public void Remove(string publicationIdentifier)
    {
        ArgumentNullException.ThrowIfNull(publicationIdentifier);
        cache.RemovePrefix(Prefix(publicationIdentifier));
        custom.Delete(publicationIdentifier);
    }

    internal static string Prefix(string identifier)
    {
        var key = identifier.StartsWith("urn:uuid:", StringComparison.OrdinalIgnoreCase) ? identifier[9..] : identifier;
        var safe = new StringBuilder();
        foreach (var c in key)
        {
            safe.Append(char.IsAsciiLetterOrDigit(c) || c == '-' ? c : '_');
        }

        return $"covers/{safe}/";
    }

    private async Task<bool> RegenerateAsync(OpdsyDbContext db, int publicationId, CancellationToken cancellationToken)
    {
        var file = await db.LibraryFiles.AsNoTracking().Include(f => f.Library)
            .Where(f => f.PublicationId == publicationId && !f.IsMissing)
            .OrderBy(f => f.Position).ThenBy(f => f.Id)
            .FirstOrDefaultAsync(cancellationToken);
        var publication = await db.Publications.Include(p => p.Images).FirstOrDefaultAsync(p => p.Id == publicationId, cancellationToken);
        if (file?.Library is null || publication is null || !readers.TryGet(file.RelativePath, out var reader)
            || !new PathGuard(file.Library.RootPath).TryResolve(file.RelativePath, out var fullPath))
        {
            return false;
        }

        try
        {
            var rendered = Render(await custom.ReadAsync(publication.Identifier, cancellationToken) ?? await reader.ReadCoverAsync(fullPath, cancellationToken))
                .Where(r => publication.Images.Any(i => i.Rel == r.Rel)).ToList();
            await WriteAsync(db, publication, rendered, cancellationToken);
            return rendered.Count > 0;
        }
        catch (Exception ex) when (ex is InvalidBookException or IOException or UnauthorizedAccessException)
        {
            LogRegenerationFailed(publicationId, ex.Message);
            return false;
        }
    }

    public async Task<int> RecompressThumbnailsAsync(CancellationToken cancellationToken)
    {
        var recompressed = 0;
        var after = 0;
        while (true)
        {
            await using var scope = scopes.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<OpdsyDbContext>();
            var ids = await db.Images.AsNoTracking()
                .Where(i => i.PublicationId > after && i.Rel.StartsWith("thumbnail-") && i.MediaType == "image/png")
                .Select(i => i.PublicationId).Distinct().OrderBy(id => id).Take(RecompressBatch)
                .ToListAsync(cancellationToken);
            if (ids.Count == 0)
            {
                return recompressed;
            }

            after = ids[^1];
            var publications = await db.Publications.Include(p => p.Images).Where(p => ids.Contains(p.Id)).ToListAsync(cancellationToken);
            foreach (var publication in publications)
            {
                if (publication.Images.FirstOrDefault(i => i.Rel == FullRel) is not { } full
                    || await cache.ReadAsync(full.CachePath, cancellationToken) is not { } source)
                {
                    continue;
                }

                var rendered = Render(source).Where(r => r.Rel != FullRel && r.Image.MediaType != "image/png").ToList();
                if (rendered.Count > 0)
                {
                    await WriteAsync(db, publication, rendered, cancellationToken);
                    recompressed++;
                }
            }
        }
    }

    private async Task WriteAsync(OpdsyDbContext db, Publication publication, List<(string Rel, EncodedImage Image)> rendered, CancellationToken cancellationToken)
    {
        var replaced = new List<string>();
        foreach (var (rel, image) in rendered)
        {
            var key = Prefix(publication.Identifier) + rel + Extension(image.MediaType);
            await cache.WriteAsync(key, image.Data, cancellationToken);
            if (publication.Images.FirstOrDefault(i => i.Rel == rel) is { } row && row.CachePath != key)
            {
                replaced.Add(row.CachePath);
            }

            Upsert(publication, rel, key, image);
        }

        await db.SaveChangesAsync(cancellationToken);
        foreach (var old in replaced)
        {
            cache.RemovePrefix(old);
        }
    }

    private async Task<byte[]?> ReadExtractedAsync(OpdsyDbContext db, int publicationId, CancellationToken cancellationToken)
    {
        var file = await db.LibraryFiles.AsNoTracking().Include(f => f.Library)
            .Where(f => f.PublicationId == publicationId && !f.IsMissing)
            .OrderBy(f => f.Position).ThenBy(f => f.Id)
            .FirstOrDefaultAsync(cancellationToken);
        if (file?.Library is null || !readers.TryGet(file.RelativePath, out var reader)
            || !new PathGuard(file.Library.RootPath).TryResolve(file.RelativePath, out var fullPath))
        {
            return null;
        }

        try
        {
            return await reader.ReadCoverAsync(fullPath, cancellationToken);
        }
        catch (Exception ex) when (ex is InvalidBookException or IOException or UnauthorizedAccessException)
        {
            LogRegenerationFailed(publicationId, ex.Message);
            return null;
        }
    }

    private List<(string Rel, EncodedImage Image)> Render(byte[]? cover)
    {
        if (cover is null)
        {
            return [];
        }

        try
        {
            var processed = CoverImageProcessor.Process(cover, ThumbnailWidths);
            return processed is null
                ? []
                : [(FullRel, processed.Full), .. processed.Thumbnails.Select((t, i) => (ThumbnailRel(ThumbnailWidths[i]), t))];
        }
        catch (InvalidOperationException ex)
        {
            LogRenderFailed(ex.Message);
            return [];
        }
    }

    private static void Upsert(Publication publication, string rel, string key, EncodedImage image)
    {
        var row = publication.Images.FirstOrDefault(i => i.Rel == rel);
        if (row is null)
        {
            publication.Images.Add(new Image { Rel = rel, MediaType = image.MediaType, Width = image.Width, Height = image.Height, CachePath = key });
            return;
        }

        row.MediaType = image.MediaType;
        row.Width = image.Width;
        row.Height = image.Height;
        row.CachePath = key;
    }

    private static string Extension(string mediaType) => mediaType switch
    {
        "image/png" => ".png",
        "image/gif" => ".gif",
        "image/webp" => ".webp",
        _ => ".jpg",
    };

    [LoggerMessage(Level = LogLevel.Warning, Message = "Cover for publication {PublicationId} could not be regenerated: {Reason}")]
    private partial void LogRegenerationFailed(int publicationId, string reason);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Cover image could not be rendered: {Reason}")]
    private partial void LogRenderFailed(string reason);
}
