using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Opdsy.Server.Data;
using Opdsy.Server.Opds.Http;

namespace Opdsy.Server.Opds.Web;

internal static class AuthorPhotoHandler
{
    public static async Task<IResult> GetAsync(int id, HttpContext context, WebLibraryService service, CancellationToken cancellationToken)
    {
        var photos = context.RequestServices.GetService<IContributorPhotos>();
        if (photos is not null && await service.AuthorVisibleAsync(id, cancellationToken) && await photos.PhotoAsync(id, cancellationToken) is { } photo)
        {
            return Results.File(photo.Path, photo.MediaType);
        }

        return Problems.NotFound("The author has no photo.");
    }
}
