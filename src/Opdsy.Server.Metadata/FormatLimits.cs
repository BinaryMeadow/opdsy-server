namespace Opdsy.Server.Metadata;

public sealed record FormatLimits
{
    public const long Megabyte = 1024L * 1024;

    public static FormatLimits Default { get; } = new();

    public int MaxArchiveEntries { get; init; } = 10_000;
    public long MaxArchiveUncompressedBytes { get; init; } = 8192 * Megabyte;
    public long MaxEntryBytes { get; init; } = 256 * Megabyte;
    public int MaxCompressionRatio { get; init; } = 100;
    public long CompressionRatioThresholdBytes { get; init; } = Megabyte;
    public long MaxMetadataBytes { get; init; } = 32 * Megabyte;
    public long MaxCoverBytes { get; init; } = 32 * Megabyte;
    public long MaxPdfRenderBytes { get; init; } = 512 * Megabyte;
    public long MaxPageBytes { get; init; } = 64 * Megabyte;
    public int MaxAudiobookTracks { get; init; } = 2000;
}
