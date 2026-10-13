namespace Opdsy.Server.Metadata;

internal static class ArchiveGuard
{
    public static void CheckEntry(long size, long compressedSize, FormatLimits limits)
    {
        if (size > limits.MaxEntryBytes)
        {
            throw new InvalidBookException("An archive entry exceeds the per-entry size limit.");
        }

        if (size > limits.CompressionRatioThresholdBytes && compressedSize > 0 && size / compressedSize > limits.MaxCompressionRatio)
        {
            throw new InvalidBookException("An archive entry exceeds the compression ratio limit.");
        }
    }

    public static long ReadLimit(long declaredSize, long compressedSize, long cap, FormatLimits limits)
    {
        var limit = declaredSize > 0 ? Math.Min(declaredSize, cap) : cap;
        if (compressedSize > 0)
        {
            var ratioLimit = Math.Max(limits.CompressionRatioThresholdBytes, compressedSize * limits.MaxCompressionRatio);
            limit = Math.Min(limit, ratioLimit);
        }

        return limit;
    }
}
