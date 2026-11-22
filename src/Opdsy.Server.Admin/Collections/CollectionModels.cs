namespace Opdsy.Server.Admin.Collections;

public sealed record CollectionRequest(string? Name, string? Description);

public sealed record CollectionItemsRequest(IReadOnlyList<int>? PublicationIds);

public sealed record CollectionMatchRequest(string? Query, int? LibraryId, string? Status, string? Author, string? Series);

public sealed record CollectionMatchResult(int Matched, int Added, CollectionDetail Collection);

public sealed record CollectionSummary(int Id, string Name, string? Description, int ItemCount, int? CoverPublicationId, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt);

public sealed record CollectionItemSummary(int PublicationId, int Position, string Title, string? Authors, bool Unavailable);

public sealed record CollectionDetail(int Id, string Name, string? Description, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt, IReadOnlyList<CollectionItemSummary> Items);
