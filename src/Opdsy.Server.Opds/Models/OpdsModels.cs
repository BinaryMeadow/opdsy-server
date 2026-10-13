using System.Text.Json.Serialization;

namespace Opdsy.Server.Opds.Models;

public sealed record OpdsFeed
{
    public required FeedMetadata Metadata { get; init; }
    public required IReadOnlyList<OpdsLink> Links { get; init; }
    public IReadOnlyList<OpdsLink>? Navigation { get; init; }
    public IReadOnlyList<OpdsPublication>? Publications { get; init; }
    public IReadOnlyList<OpdsFacet>? Facets { get; init; }
    public IReadOnlyList<OpdsGroup>? Groups { get; init; }
}

public sealed record OpdsFacet
{
    public required FeedMetadata Metadata { get; init; }
    public required IReadOnlyList<OpdsLink> Links { get; init; }
}

public sealed record OpdsGroup
{
    public required FeedMetadata Metadata { get; init; }
    public IReadOnlyList<OpdsLink>? Links { get; init; }
    public IReadOnlyList<OpdsLink>? Navigation { get; init; }
    public IReadOnlyList<OpdsPublication>? Publications { get; init; }
}

public sealed record FeedMetadata
{
    public required string Title { get; init; }
    public DateTimeOffset? Modified { get; init; }
    public int? NumberOfItems { get; init; }
    public int? ItemsPerPage { get; init; }
    public int? CurrentPage { get; init; }
}

public sealed record OpdsLink
{
    public required string Href { get; init; }
    public string? Type { get; init; }
    public string? Rel { get; init; }
    public string? Title { get; init; }
    public bool? Templated { get; init; }
    public int? Width { get; init; }
    public int? Height { get; init; }
    public long? Size { get; init; }
    public double? Duration { get; init; }
    public int? Bitrate { get; init; }
    public LinkProperties? Properties { get; init; }
}

public sealed record LinkProperties
{
    public int? NumberOfItems { get; init; }
    public Availability? Availability { get; init; }
    public IReadOnlyList<IndirectAcquisition>? IndirectAcquisition { get; init; }
    public AuthenticateObject? Authenticate { get; init; }
}

public sealed record AuthenticateObject
{
    public required string Href { get; init; }
    public required string Type { get; init; }
}

public sealed record IndirectAcquisition
{
    public required string Type { get; init; }
    public IReadOnlyList<IndirectAcquisition>? Child { get; init; }
}

public sealed record Availability
{
    public required string State { get; init; }
    public DateTimeOffset? Since { get; init; }
}

public sealed record OpdsPublication
{
    internal int CatalogueId { get; init; }

    public required PublicationMetadata Metadata { get; init; }
    public required IReadOnlyList<OpdsLink> Links { get; init; }
    public IReadOnlyList<OpdsLink>? Images { get; init; }
}

public sealed record PublicationMetadata
{
    [JsonPropertyName("@type")]
    public string? Type { get; init; }

    public required string Identifier { get; init; }
    public required string Title { get; init; }
    public string? SortAs { get; init; }
    public string? Subtitle { get; init; }
    public IReadOnlyList<ContributorObject>? Author { get; init; }
    public IReadOnlyList<ContributorObject>? Translator { get; init; }
    public IReadOnlyList<ContributorObject>? Editor { get; init; }
    public IReadOnlyList<ContributorObject>? Artist { get; init; }
    public IReadOnlyList<ContributorObject>? Illustrator { get; init; }
    public IReadOnlyList<ContributorObject>? Letterer { get; init; }
    public IReadOnlyList<ContributorObject>? Penciler { get; init; }
    public IReadOnlyList<ContributorObject>? Colorist { get; init; }
    public IReadOnlyList<ContributorObject>? Inker { get; init; }
    public IReadOnlyList<ContributorObject>? Narrator { get; init; }
    public IReadOnlyList<ContributorObject>? Contributor { get; init; }
    public string? Language { get; init; }
    public string? Publisher { get; init; }
    public DateOnly? Published { get; init; }
    public required DateTimeOffset Modified { get; init; }
    public string? Description { get; init; }
    public IReadOnlyList<SubjectObject>? Subject { get; init; }
    public BelongsTo? BelongsTo { get; init; }
    public string? ReadingProgression { get; init; }
    public double? Duration { get; init; }
    public int? NumberOfPages { get; init; }
    public AccessibilityObject? Accessibility { get; init; }
}

public sealed record ContributorObject
{
    public required string Name { get; init; }
    public string? SortAs { get; init; }
    public string? Role { get; init; }
    public IReadOnlyList<OpdsLink>? Links { get; init; }
}

public sealed record SubjectObject
{
    public required string Name { get; init; }
    public string? Code { get; init; }
    public string? Scheme { get; init; }
    public IReadOnlyList<OpdsLink>? Links { get; init; }
}

public sealed record BelongsTo
{
    public IReadOnlyList<CollectionObject>? Series { get; init; }
    public IReadOnlyList<CollectionObject>? Collection { get; init; }
    public IReadOnlyList<CollectionObject>? StoryArc { get; init; }
}

public sealed record CollectionObject
{
    public required string Name { get; init; }
    public string? SortAs { get; init; }
    public double? Position { get; init; }
    public IReadOnlyList<OpdsLink>? Links { get; init; }
}

public sealed record AccessibilityObject
{
    public IReadOnlyList<string>? ConformsTo { get; init; }
    public IReadOnlyList<string>? AccessMode { get; init; }
    public IReadOnlyList<IReadOnlyList<string>>? AccessModeSufficient { get; init; }
    public IReadOnlyList<string>? Feature { get; init; }
    public IReadOnlyList<string>? Hazard { get; init; }
    public CertificationObject? Certification { get; init; }
    public string? Summary { get; init; }
}

public sealed record CertificationObject
{
    public string? CertifiedBy { get; init; }
    public string? Credential { get; init; }
    public string? Report { get; init; }
}

public sealed record DivinaManifest
{
    [JsonPropertyName("@context")]
    public string Context { get; init; } = "https://readium.org/webpub-manifest/context.jsonld";

    public required DivinaMetadata Metadata { get; init; }
    public required IReadOnlyList<OpdsLink> Links { get; init; }
    public required IReadOnlyList<OpdsLink> ReadingOrder { get; init; }
}

public sealed record DivinaMetadata
{
    [JsonPropertyName("@type")]
    public string? Type { get; init; }

    public required string Identifier { get; init; }
    public required string Title { get; init; }
    public required string ConformsTo { get; init; }
    public required DateTimeOffset Modified { get; init; }
    public string? Language { get; init; }
    public string? ReadingProgression { get; init; }
    public required int NumberOfPages { get; init; }
}

public sealed record AudiobookManifest
{
    [JsonPropertyName("@context")]
    public string Context { get; init; } = "https://readium.org/webpub-manifest/context.jsonld";

    public required AudiobookMetadata Metadata { get; init; }
    public IReadOnlyList<OpdsLink>? Links { get; init; }
    public required IReadOnlyList<OpdsLink> ReadingOrder { get; init; }
    public IReadOnlyList<OpdsLink>? Toc { get; init; }
}

public sealed record AudiobookMetadata
{
    [JsonPropertyName("@type")]
    public string Type { get; init; } = "http://schema.org/Audiobook";

    public required string ConformsTo { get; init; }
    public required string Identifier { get; init; }
    public required string Title { get; init; }
    public IReadOnlyList<ContributorObject>? Author { get; init; }
    public IReadOnlyList<ContributorObject>? Narrator { get; init; }
    public string? Language { get; init; }
    public string? Publisher { get; init; }
    public DateOnly? Published { get; init; }
    public required DateTimeOffset Modified { get; init; }
    public string? Description { get; init; }
    public required double Duration { get; init; }
}
