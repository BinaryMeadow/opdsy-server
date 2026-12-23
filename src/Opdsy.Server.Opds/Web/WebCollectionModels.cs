namespace Opdsy.Server.Opds.Web;

public static class CollectionLimits
{
    public const int MaximumNameLength = 60;
    public const int MaximumDescriptionLength = 280;
    public const int MaximumItems = 10_000;
    public const int MaximumIdsPerRequest = 500;
}

public sealed record WebCollectionSummary(
    int Id,
    string Name,
    string? Description,
    int Count,
    int? CoverPublicationId,
    string? Cover,
    DateTimeOffset UpdatedAt,
    bool ShowOnHome = false,
    int? HomeOrder = null,
    IReadOnlyList<string>? Covers = null);

public sealed record WebCollectionDetail(
    int Id,
    string Name,
    string? Description,
    DateTimeOffset UpdatedAt,
    int Total,
    IReadOnlyList<WebCard> Items,
    bool ShowOnHome = false,
    string Order = WebCollectionOrders.Position);

public sealed record WebCollectionMembership(int Id, string Name, int Count, bool Contains);

public sealed record WebCollectionCreateRequest(string? Name, string? Description, bool? ShowOnHome, IReadOnlyList<int>? PublicationIds);

public sealed record WebCollectionUpdateRequest(string? Name, string? Description, bool? ShowOnHome);

public sealed record WebCollectionItemsRequest(IReadOnlyList<int>? PublicationIds);

public sealed record WebCollectionHomeRequest(IReadOnlyList<int>? Ids);

public sealed record WebCollectionChange(WebCollectionSummary Collection, int Changed);

public static class WebCollectionOrders
{
    public const string Position = "position";
    public const string Added = "added";
    public const string Title = "title";

    public static bool IsKnown(string? order) => order is null or Position or Added or Title;
}
