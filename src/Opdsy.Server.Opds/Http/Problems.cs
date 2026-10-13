using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.Net.Http.Headers;

namespace Opdsy.Server.Opds.Http;

internal static class Problems
{
    public static ProblemHttpResult NotFound(string detail) =>
        TypedResults.Problem(detail, statusCode: StatusCodes.Status404NotFound, title: "Not found");

    public static ProblemHttpResult Forbidden(string detail) =>
        TypedResults.Problem(detail, statusCode: StatusCodes.Status403Forbidden, title: "Forbidden");

    public static ProblemHttpResult BadRequest(string detail) =>
        TypedResults.Problem(detail, statusCode: StatusCodes.Status400BadRequest, title: "Bad request");

    public static ProblemHttpResult Unavailable(string detail) =>
        TypedResults.Problem(detail, statusCode: StatusCodes.Status503ServiceUnavailable, title: "Service unavailable");

    public static ProblemHttpResult NotAcceptable(string mediaType) =>
        TypedResults.Problem(
            $"This resource is only available as {mediaType}.",
            statusCode: StatusCodes.Status406NotAcceptable,
            title: "Not acceptable");
}

public sealed record OpdsMediaTypeMetadata(string MediaType);

internal sealed class ContentNegotiationFilter : IEndpointFilter
{
    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        var http = context.HttpContext;
        http.Response.Headers.Vary = HeaderNames.Accept;
        var produced = http.GetEndpoint()?.Metadata.GetMetadata<OpdsMediaTypeMetadata>();
        if (produced is not null && !ContentNegotiation.Accepts(http.Request.Headers.Accept, produced.MediaType))
        {
            return Problems.NotAcceptable(produced.MediaType);
        }

        return await next(context);
    }
}

internal static class ProgressionProblems
{
    public const string InvalidPayloadType = "https://registry.opds.io/error#progression-invalid-payload";
    public const string IncorrectUserType = "https://registry.opds.io/error#progression-incorrect-user";
    public const string DateType = "https://registry.opds.io/error#progression-date";

    public static ProblemHttpResult InvalidPayload(string detail) =>
        TypedResults.Problem(detail, statusCode: StatusCodes.Status400BadRequest, title: "Progression could not be updated due to an invalid payload.", type: InvalidPayloadType);

    public static ProblemHttpResult IncorrectUser() =>
        TypedResults.Problem(
            "You do not have access to this publication.",
            statusCode: StatusCodes.Status403Forbidden,
            title: "Progression could not be updated for the current user.",
            type: IncorrectUserType);

    public static ProblemHttpResult Stale() =>
        TypedResults.Problem(
            "The stored progression has a later modified date. Fetch it and merge before sending again.",
            statusCode: StatusCodes.Status409Conflict,
            title: "A more recent progression point is already available.",
            type: DateType);

    public static ProblemHttpResult UnsupportedMediaType() =>
        TypedResults.Problem(
            $"Send the progression as {OpdsMediaTypes.Progression} or application/json.",
            statusCode: StatusCodes.Status415UnsupportedMediaType,
            title: "Unsupported media type");
}
