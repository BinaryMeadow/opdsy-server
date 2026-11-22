namespace Opdsy.Server.Data;

public sealed record ContributorPhoto(string Path, string MediaType);

public interface IContributorPhotos
{
    Task<ContributorPhoto?> PhotoAsync(int id, CancellationToken cancellationToken);
}
