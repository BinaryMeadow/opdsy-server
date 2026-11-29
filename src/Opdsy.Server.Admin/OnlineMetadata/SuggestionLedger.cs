using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Opdsy.Server.Data;
using Opdsy.Server.Data.Entities;
using Opdsy.Server.Metadata.Online;

namespace Opdsy.Server.Admin.OnlineMetadata;

public sealed class SuggestionLedger(OpdsyDbContext db, TimeProvider time)
{
    public async Task SettleAsync(int publicationId, MetadataCandidate candidate, double score, IReadOnlyList<string> applied, string resolvedBy, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(candidate);
        ArgumentNullException.ThrowIfNull(applied);
        ArgumentNullException.ThrowIfNull(resolvedBy);
        var row = await db.MetadataSuggestions.FirstOrDefaultAsync(s => s.PublicationId == publicationId, cancellationToken);
        if (row is null)
        {
            row = new MetadataSuggestion { PublicationId = publicationId, Provider = "", CandidateId = "", Fields = "", Candidate = "", Status = SuggestionStatus.Applied };
            db.MetadataSuggestions.Add(row);
        }

        var now = time.GetUtcNow();
        row.Provider = candidate.Provider;
        row.CandidateId = candidate.CandidateId;
        row.Score = Math.Round(score, 4);
        row.Fields = string.Join(',', applied);
        row.Candidate = JsonSerializer.Serialize(candidate, OnlineMetadataJsonContext.Default.MetadataCandidate);
        row.Status = SuggestionStatus.Applied;
        row.CreatedAt = now;
        row.ResolvedAt = now;
        row.ResolvedBy = resolvedBy is { Length: > 64 } name ? name[..64] : resolvedBy;
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task PinAsync(int publicationId, MetadataCandidate candidate, IReadOnlyList<string> applied, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(candidate);
        ArgumentNullException.ThrowIfNull(applied);
        if (applied.All(f => f == MetadataFields.Rating))
        {
            return;
        }

        var now = time.GetUtcNow();
        await db.Publications.Where(p => p.Id == publicationId).ExecuteUpdateAsync(
            u => u.SetProperty(p => p.MetadataProvider, candidate.Provider)
                .SetProperty(p => p.MetadataCandidateId, candidate.CandidateId)
                .SetProperty(p => p.MetadataMatchedAt, now),
            cancellationToken);
    }
}
