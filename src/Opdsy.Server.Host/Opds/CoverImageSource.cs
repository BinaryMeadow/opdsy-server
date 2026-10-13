using Opdsy.Server.Library.Covers;
using Opdsy.Server.Opds;

namespace Opdsy.Server.Host.Opds;

internal sealed class CoverImageSource(CoverStore covers) : ICoverImageSource
{
    public async Task<CoverImageFile?> OpenAsync(int publicationId, string rel, CancellationToken cancellationToken)
    {
        var image = await covers.OpenAsync(publicationId, rel, cancellationToken);
        return image is null ? null : new CoverImageFile(image.FilePath, image.MediaType);
    }
}
