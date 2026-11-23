using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Opdsy.Server.Data;
using Opdsy.Server.Data.Entities;

namespace Opdsy.Server.Opds.Progress;

internal enum ProgressionWrite
{
    Created,
    Updated,
    Stale,
}

internal sealed partial class ProgressionStore(OpdsyDbContext db, TimeProvider time, ILogger<ProgressionStore> logger)
{
    public Task<ReadingProgress?> GetAsync(int userId, int publicationId, CancellationToken cancellationToken) =>
        db.ReadingProgress.AsNoTracking().FirstOrDefaultAsync(r => r.UserId == userId && r.PublicationId == publicationId, cancellationToken);

    public Task<int> DeleteAsync(int userId, int publicationId, CancellationToken cancellationToken) =>
        db.ReadingProgress.Where(r => r.UserId == userId && r.PublicationId == publicationId).ExecuteDeleteAsync(cancellationToken);

    public async Task<int?> PageCountAsync(int publicationId, int? declared, CancellationToken cancellationToken)
    {
        if (declared is > 0)
        {
            return declared;
        }

        var counts = await db.PageEntries
            .Where(e => db.LibraryFiles.Any(f => f.Id == e.LibraryFileId && f.PublicationId == publicationId))
            .GroupBy(e => e.LibraryFileId)
            .Select(g => g.Count())
            .ToListAsync(cancellationToken);
        return counts.Count > 0 ? counts.Max() : null;
    }

    public async Task<ProgressionWrite> SaveAsync(int userId, int publicationId, ProgressionDocument document, int? page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(document);
        var json = System.Text.Encoding.UTF8.GetString(document.Json);
        var finished = ProgressPosition.IsFinished(document.Progression);
        var progression = document.Progression;
        var modified = document.Modified.ToUniversalTime();
        var now = time.GetUtcNow();
        var inserted = await db.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO ReadingProgress (UserId, PublicationId, Document, Progression, Page, IsFinished, Modified, UpdatedAt)
            VALUES ({userId}, {publicationId}, {json}, {progression}, {page}, {finished}, {modified.UtcTicks}, {now})
            ON CONFLICT (UserId, PublicationId) DO NOTHING
            """,
            cancellationToken);
        var outcome = ProgressionWrite.Created;
        if (inserted == 0)
        {
            var updated = await db.ReadingProgress
                .Where(r => r.UserId == userId && r.PublicationId == publicationId && r.Modified <= modified)
                .ExecuteUpdateAsync(
                    s => s.SetProperty(r => r.Document, json)
                        .SetProperty(r => r.Progression, progression)
                        .SetProperty(r => r.Page, page)
                        .SetProperty(r => r.IsFinished, finished)
                        .SetProperty(r => r.Modified, modified)
                        .SetProperty(r => r.UpdatedAt, now),
                    cancellationToken);
            outcome = updated == 0 ? ProgressionWrite.Stale : ProgressionWrite.Updated;
        }

        LogSaved(publicationId, userId, outcome);
        return outcome;
    }

    [LoggerMessage(Level = LogLevel.Debug, Message = "Progression for publication {PublicationId} and user {UserId}: {Outcome}")]
    private partial void LogSaved(int publicationId, int userId, ProgressionWrite outcome);
}
