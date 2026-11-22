namespace Opdsy.Server.Metadata;

public sealed record BookMetadataUpdate
{
    public string? Title { get; init; }
    public string? Subtitle { get; init; }
    public IReadOnlyList<string>? Authors { get; init; }
    public string? Description { get; init; }
    public string? Publisher { get; init; }
    public DateOnly? Published { get; init; }
    public string? Language { get; init; }
    public string? Series { get; init; }
    public decimal? SeriesPosition { get; init; }
    public IReadOnlyList<string>? Tags { get; init; }
}
