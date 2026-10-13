using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;
using Opdsy.Server.Opds.Feeds;
using Opdsy.Server.Opds.Http;

namespace Opdsy.Server.Opds.Atom;

internal static class OpenSearchHandlers
{
    public static async Task<IResult> DescriptionAsync(HttpContext context, CatalogueQueries queries, IOptions<OpdsOptions> options, CancellationToken cancellationToken)
    {
        var body = AtomWriter.OpenSearchDescription(new OpdsUrls(context.Request), options.Value.Title);
        return new OpdsJsonResult(body, OpdsMediaTypes.OpenSearchDescription, await queries.CatalogueModifiedAsync(cancellationToken));
    }
}
