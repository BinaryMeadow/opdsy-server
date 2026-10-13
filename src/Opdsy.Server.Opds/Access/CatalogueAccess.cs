using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Opdsy.Server.Opds.Http;

namespace Opdsy.Server.Opds.Access;

public enum CatalogueAccessOutcome
{
    Allowed,
    Challenge,
}

public sealed record CatalogueAccess(CatalogueAccessOutcome Outcome, IReadOnlySet<int> LibraryIds, bool IsAnonymous, int? UserId = null)
{
    public static CatalogueAccess Challenge { get; } = new(CatalogueAccessOutcome.Challenge, new HashSet<int>(), true);
}

public interface ICatalogueAccessPolicy
{
    Task<CatalogueAccess> ResolveAsync(HttpContext context, CancellationToken cancellationToken);
}

internal sealed class DenyAllCatalogueAccessPolicy : ICatalogueAccessPolicy
{
    public Task<CatalogueAccess> ResolveAsync(HttpContext context, CancellationToken cancellationToken) =>
        Task.FromResult(CatalogueAccess.Challenge);
}

internal sealed class CatalogueScope
{
    private CatalogueAccess access = CatalogueAccess.Challenge;

    public IReadOnlyList<int> LibraryIds { get; private set; } = [];

    public bool IsAnonymous => access.IsAnonymous;

    public int? UserId => access.Outcome == CatalogueAccessOutcome.Allowed && !access.IsAnonymous ? access.UserId : null;

    public bool Permits(int libraryId) => access.Outcome == CatalogueAccessOutcome.Allowed && access.LibraryIds.Contains(libraryId);

    public void Set(CatalogueAccess value)
    {
        access = value;
        LibraryIds = value.Outcome == CatalogueAccessOutcome.Allowed ? [.. value.LibraryIds.Order()] : [];
    }

    public IResult Denied() =>
        IsAnonymous ? TypedResults.Challenge() : Problems.Forbidden("You do not have access to this library.");
}

internal sealed class CatalogueAccessFilter : IEndpointFilter
{
    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        var http = context.HttpContext;
        var policy = http.RequestServices.GetRequiredService<ICatalogueAccessPolicy>();
        var access = await policy.ResolveAsync(http, http.RequestAborted);
        if (access.Outcome != CatalogueAccessOutcome.Allowed)
        {
            return TypedResults.Challenge();
        }

        http.RequestServices.GetRequiredService<CatalogueScope>().Set(access);
        return await next(context);
    }
}
