using Microsoft.AspNetCore.Http;
using Opdsy.Server.Admin.Libraries;

namespace Opdsy.Server.Admin;

internal static class AdminProblems
{
    internal static IResult ToResult<T>(AdminResult<T> result) => result.Succeeded ? Results.Ok(result.Value) : Problem(result);

    internal static IResult Problem<T>(AdminResult<T> result)
    {
        var extensions = result.Errors is null ? null : new Dictionary<string, object?> { ["errors"] = result.Errors };
        return TypedResults.Problem(result.Error, statusCode: result.StatusCode, title: Title(result.StatusCode), extensions: extensions);
    }

    internal static IResult BodyRequired() =>
        TypedResults.Problem("A request body is required.", statusCode: StatusCodes.Status400BadRequest, title: "Bad request");

    internal static IResult NotFound(string detail) =>
        TypedResults.Problem(detail, statusCode: StatusCodes.Status404NotFound, title: "Not found");

    private static string Title(int status) => status switch
    {
        StatusCodes.Status403Forbidden => "Forbidden",
        StatusCodes.Status404NotFound => "Not found",
        StatusCodes.Status409Conflict => "Conflict",
        StatusCodes.Status413PayloadTooLarge => "Payload too large",
        _ => "Bad request",
    };
}
