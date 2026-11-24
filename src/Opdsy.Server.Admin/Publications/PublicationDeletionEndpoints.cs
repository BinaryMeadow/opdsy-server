using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Opdsy.Server.Admin.Collections;
using Opdsy.Server.Auth.Users;

namespace Opdsy.Server.Admin.Publications;

internal static class PublicationDeletionEndpoints
{
    public static void Map(RouteGroupBuilder admin) =>
        admin.MapDelete("/publications/{id:int}", async (int id, HttpContext context, PublicationDeletionService service, CancellationToken ct) =>
        {
            var result = await service.DeleteAsync(id, AuditActor.From(context), ct);
            return result.Succeeded ? Results.NoContent() : CollectionEndpoints.Problem(result);
        });
}
