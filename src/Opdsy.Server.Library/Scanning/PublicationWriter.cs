using Opdsy.Server.Data;
using Opdsy.Server.Data.Entities;
using Opdsy.Server.Library.Covers;
using Opdsy.Server.Library.Publications;
using Opdsy.Server.Metadata;

namespace Opdsy.Server.Library.Scanning;

public sealed class PublicationWriter(CoverStore covers, TimeProvider timeProvider)
{
    public const int MaxTrackTitleLength = 500;

    public async Task<Publication> WriteAsync(OpdsyDbContext db, Publication? publication, BookMetadata metadata, byte[]? cover, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(metadata);
        var now = timeProvider.GetUtcNow();
        if (publication is null)
        {
            publication = new Publication { Identifier = $"urn:uuid:{Guid.NewGuid()}", Title = PublicationMetadataApplier.UntitledTitle, Added = now };
            db.Publications.Add(publication);
        }
        else
        {
            await db.Entry(publication).Reference(p => p.MetadataOverride).LoadAsync(cancellationToken);
        }

        publication.ExtractedMetadata = LibraryJsonContext.Write(metadata);
        publication.Modified = now;
        publication.UnavailableSince = null;
        var metadataOverride = LibraryJsonContext.ReadOverride(publication.MetadataOverride?.Metadata);
        await PublicationMetadataApplier.ApplyAsync(db, publication, EffectiveMetadata.Merge(metadata, metadataOverride), cancellationToken);
        await covers.StoreAsync(db, publication, cover, cancellationToken);
        return publication;
    }

    public static void RecordOutcome(LibraryFile file, ExtractedBook extracted, LibraryScan scan, ScanCounters counters, bool countFailure)
    {
        ArgumentNullException.ThrowIfNull(file);
        ArgumentNullException.ThrowIfNull(extracted);
        ArgumentNullException.ThrowIfNull(scan);
        ArgumentNullException.ThrowIfNull(counters);
        file.MediaType = extracted.MediaType;
        file.ExtractionVersion = BookExtractor.CurrentExtractionVersion;
        file.ScanError = extracted.Error;
        file.Duration = extracted.Metadata.Duration is > 0 ? extracted.Metadata.Duration : null;
        file.Bitrate = extracted.Metadata.Track?.Bitrate;
        file.TrackTitle = Truncate(extracted.Metadata.Track?.Title);
        file.HasUndecodablePages = extracted.Metadata.HasUndecodablePages;
        if (extracted.Failed && countFailure)
        {
            counters.Failed++;
            scan.FilesFailed++;
        }
    }

    private static string? Truncate(string? value) => value is { Length: > MaxTrackTitleLength } ? value[..MaxTrackTitleLength] : value;
}
