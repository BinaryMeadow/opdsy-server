using Microsoft.EntityFrameworkCore;
using Opdsy.Server.Data;
using Opdsy.Server.Library.Paths;
using Opdsy.Server.Opds;

namespace Opdsy.Server.Host.Opds;

internal sealed class LibraryFileResolver(OpdsyDbContext db) : IPublicationFileResolver
{
    public async Task<ResolvedPublicationFile?> ResolveAsync(int publicationId, int fileId, CancellationToken cancellationToken)
    {
        var file = await db.LibraryFiles.AsNoTracking().Include(f => f.Library)
            .FirstOrDefaultAsync(f => f.Id == fileId && f.PublicationId == publicationId, cancellationToken);
        if (file?.Library is null || file.IsMissing || file.Library.IsOffline || !Directory.Exists(file.Library.RootPath)
            || !new PathGuard(file.Library.RootPath).TryResolve(file.RelativePath, out var fullPath))
        {
            return null;
        }

        return new ResolvedPublicationFile(file.LibraryId, fullPath, file.MediaType, Path.GetFileName(fullPath), file.Length, file.LastModified, file.ContentHash);
    }

    public async Task<ResolvedPublicationFileId?> FindReplacementAsync(int publicationId, int fileId, CancellationToken cancellationToken)
    {
        if (await db.LibraryFiles.AnyAsync(f => f.Id == fileId, cancellationToken))
        {
            return null;
        }

        var live = await db.LibraryFiles.AsNoTracking()
            .Where(f => f.PublicationId == publicationId && !f.IsMissing && !f.Library!.IsOffline)
            .Select(f => new { f.Id, f.LibraryId })
            .Take(2)
            .ToListAsync(cancellationToken);
        return live is [var only] && only.Id > fileId ? new ResolvedPublicationFileId(only.LibraryId, only.Id) : null;
    }
}
