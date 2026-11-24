using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Opdsy.Server.Opds.Endpoints;

internal static class UserStateEndpoints
{
    private static readonly string[] ReadMethods = [HttpMethods.Get, HttpMethods.Head];

    public static void Map(RouteGroupBuilder group)
    {
        group.MapPut("/publications/{id:int}/favourite", FavouriteHandlers.PutAsync);
        group.MapDelete("/publications/{id:int}/favourite", FavouriteHandlers.DeleteAsync);
        group.MapMethods("/annotations", ReadMethods, AnnotationHandlers.ListAsync);
        group.MapPut("/annotations/{id:guid}", AnnotationHandlers.PutAsync);
        group.MapDelete("/annotations/{id:guid}", AnnotationHandlers.DeleteAsync);
        group.MapMethods("/publications/{id:int}/annotations", ReadMethods, AnnotationHandlers.PublicationAsync);
    }
}
