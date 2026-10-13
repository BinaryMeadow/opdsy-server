using System.Globalization;
using System.Security.Claims;
using Opdsy.Server.Auth.Access;
using Opdsy.Server.Opds.Access;

namespace Opdsy.Server.Host.Opds;

internal sealed class CatalogueAccessPolicy(ILibraryAccessService access) : ICatalogueAccessPolicy
{
    public async Task<CatalogueAccess> ResolveAsync(HttpContext context, CancellationToken cancellationToken)
    {
        var decision = await access.ResolveAsync(context, cancellationToken);
        return decision.Outcome == LibraryAccessOutcome.Allowed
            ? new CatalogueAccess(CatalogueAccessOutcome.Allowed, decision.LibraryIds, decision.IsAnonymous, decision.IsAnonymous ? null : UserId(context.User))
            : CatalogueAccess.Challenge;
    }

    private static int? UserId(ClaimsPrincipal user) =>
        int.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), NumberStyles.None, CultureInfo.InvariantCulture, out var id) ? id : null;
}
