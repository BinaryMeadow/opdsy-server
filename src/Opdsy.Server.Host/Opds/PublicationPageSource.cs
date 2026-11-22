using Opdsy.Server.Library.Pages;
using Opdsy.Server.Opds;

namespace Opdsy.Server.Host.Opds;

internal sealed class PublicationPageSource(PageService pages) : IPublicationPageSource
{
    public int NormaliseWidth(int requested) => PageService.NormaliseWidth(requested);

    public async Task<IReadOnlyList<PageDescriptor>?> ListAsync(int libraryFileId, CancellationToken cancellationToken)
    {
        var listed = await pages.GetPagesAsync(libraryFileId, cancellationToken);
        return listed is null ? null : [.. listed.Select(p => new PageDescriptor(p.MediaType, p.Width, p.Height))];
    }

    public Task<PageImage?> GetAsync(int libraryFileId, int index, int? maxWidth, CancellationToken cancellationToken) =>
        ReadAsync(libraryFileId, index, maxWidth, compatible: false, cancellationToken);

    public Task<PageImage?> GetCompatibleAsync(int libraryFileId, int index, int? maxWidth, CancellationToken cancellationToken) =>
        ReadAsync(libraryFileId, index, maxWidth, compatible: true, cancellationToken);

    private async Task<PageImage?> ReadAsync(int libraryFileId, int index, int? maxWidth, bool compatible, CancellationToken cancellationToken)
    {
        var page = await pages.GetPageAsync(libraryFileId, index, maxWidth, compatible, preferStream: true, cancellationToken);
        return page is null ? null : new PageImage(page.Data, page.MediaType, page.Width, page.Height) { Content = page.Content };
    }
}
