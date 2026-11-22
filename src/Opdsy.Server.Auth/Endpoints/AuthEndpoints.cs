using System.Globalization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Opdsy.Server.Auth.Access;
using Opdsy.Server.Auth.Http;
using Opdsy.Server.Auth.Users;
using Opdsy.Server.Data;

namespace Opdsy.Server.Auth.Endpoints;

public sealed record SetupRequest(string? UserName, string? Password, string? DisplayName = null);

public sealed record SetupStatus(bool SetupRequired);

public sealed record CreateUserRequest(string? UserName, string? Password, string? Role);

public sealed record UpdateUserRequest(string? Role, bool? Disabled, string? DisplayName = null, string? Avatar = null);

public sealed record SetPasswordRequest(string? Password);

public sealed record CreateAppPasswordRequest(string? Name);

public sealed record LibraryAccessRequest(bool Restricted, bool AllowAnonymous, IReadOnlyList<int>? UserIds);

public sealed record UserLibraryAccessRequest(bool Limited, IReadOnlyList<int>? LibraryIds);

public sealed record AuditEventSummary(long Id, DateTimeOffset OccurredAt, string Type, int? UserId, string? UserName, string? RemoteAddress, string? Detail);

internal static class AuthEndpoints
{
    public const int DefaultAuditLimit = 100;
    public const int MaximumAuditLimit = 500;

    public static void Map(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapMethods(AuthConstants.AuthenticationDocumentPath, [HttpMethods.Get, HttpMethods.Head], AuthenticationDocument).AllowAnonymous();
        MapSetup(endpoints);
        MapAdmin(endpoints);
    }

    private static void MapSetup(IEndpointRouteBuilder endpoints)
    {
        var setup = endpoints.MapGroup("/api/setup").AllowAnonymous().RequireRateLimiting(RateLimitPolicies.Authentication);
        setup.MapGet("/", async (ISetupService service, CancellationToken ct) => TypedResults.Ok(new SetupStatus(await service.IsSetupRequiredAsync(ct))));
        setup.MapPost("/", CompleteSetupAsync).WithMetadata(SecureTransportMetadata.Instance);
    }

    private static void MapAdmin(IEndpointRouteBuilder endpoints)
    {
        var admin = endpoints.MapGroup("/api/admin")
            .RequireAuthorization(AuthConstants.AdminPolicy)
            .RequireRateLimiting(RateLimitPolicies.Admin);
        admin.MapGet("/users", async (IUserService users, CancellationToken ct) => TypedResults.Ok(await users.ListAsync(ct)));
        admin.MapPost("/users", CreateUserAsync);
        admin.MapPut("/users/{id:int}", async (int id, UpdateUserRequest? request, HttpContext context, IUserService users, CancellationToken ct) =>
            ToResult(await users.UpdateAsync(id, request?.Role, request?.Disabled, request?.DisplayName, request?.Avatar, AuditActor.From(context), ct)));
        admin.MapPut("/users/{id:int}/password", async (int id, SetPasswordRequest? request, HttpContext context, IUserService users, CancellationToken ct) =>
            ToResult(await users.SetPasswordAsync(id, request?.Password, AuditActor.From(context), ct)));
        admin.MapDelete("/users/{id:int}/password", async (int id, HttpContext context, IUserService users, CancellationToken ct) =>
            ToResult(await users.RemovePasswordAsync(id, AuditActor.From(context), ct)));
        admin.MapDelete("/users/{id:int}", async (int id, HttpContext context, IUserService users, CancellationToken ct) =>
            ToResult(await users.DeleteAsync(id, AuditActor.From(context), ct)));
        admin.MapGet("/users/{id:int}/app-passwords", async (int id, IAppPasswordService service, CancellationToken ct) =>
            ToResult(await service.ListAsync(id, ct)));
        admin.MapPost("/users/{id:int}/app-passwords", CreateAppPasswordAsync);
        admin.MapDelete("/users/{id:int}/app-passwords/{appPasswordId:int}", RevokeAppPasswordAsync);
        admin.MapGet("/users/{id:int}/library-access", async (int id, ILibraryAccessService service, CancellationToken ct) =>
            ToResult(await service.GetUserAsync(id, ct)));
        admin.MapPut("/users/{id:int}/library-access", UpdateUserLibraryAccessAsync);
        admin.MapGet("/libraries/{id:int}/access", async (int id, ILibraryAccessService service, CancellationToken ct) =>
            ToResult(await service.GetAsync(id, ct)));
        admin.MapPut("/libraries/{id:int}/access", UpdateLibraryAccessAsync);
        admin.MapGet("/audit", AuditAsync);
    }

    private static FileContentHttpResult AuthenticationDocument(HttpContext context, AuthenticationDocumentWriter writer)
    {
        context.Response.Headers.CacheControl = "no-cache";
        return TypedResults.Bytes(writer.Serialise(context.Request), AuthConstants.AuthenticationDocumentMediaType);
    }

    private static async Task<IResult> CompleteSetupAsync(SetupRequest? request, HttpContext context, ISetupService service, CancellationToken ct)
    {
        var result = await service.CreateFirstAdministratorAsync(request?.UserName, request?.Password, request?.DisplayName, AuditActor.From(context), AuditEventTypes.SetupCompleted, ct);
        return result.Succeeded ? TypedResults.Created("/api/admin/users", result.Value) : ToProblem(result.Error!);
    }

    private static async Task<IResult> CreateUserAsync(CreateUserRequest? request, HttpContext context, IUserService users, CancellationToken ct)
    {
        var result = await users.CreateAsync(request?.UserName, request?.Password, request?.Role, AuditActor.From(context), ct);
        return result.Succeeded ? TypedResults.Created("/api/admin/users", result.Value) : ToProblem(result.Error!);
    }

    private static async Task<IResult> CreateAppPasswordAsync(int id, CreateAppPasswordRequest? request, HttpContext context, IAppPasswordService service, CancellationToken ct)
    {
        var result = await service.CreateAsync(id, request?.Name, AuditActor.From(context), ct);
        if (!result.Succeeded)
        {
            return ToProblem(result.Error!);
        }

        context.Response.Headers.CacheControl = "no-store";
        return TypedResults.Created(
            string.Create(CultureInfo.InvariantCulture, $"/api/admin/users/{id}/app-passwords/{result.Value!.AppPassword.Id}"),
            result.Value);
    }

    private static async Task<IResult> RevokeAppPasswordAsync(int id, int appPasswordId, HttpContext context, IAppPasswordService service, CancellationToken ct)
    {
        var result = await service.RevokeAsync(id, appPasswordId, AuditActor.From(context), ct);
        return result.Succeeded ? TypedResults.NoContent() : ToProblem(result.Error!);
    }

    private static async Task<IResult> UpdateLibraryAccessAsync(int id, LibraryAccessRequest? request, HttpContext context, ILibraryAccessService service, CancellationToken ct)
    {
        if (request is null)
        {
            return TypedResults.Problem("A request body is required.", statusCode: StatusCodes.Status400BadRequest, title: "Bad request");
        }

        return ToResult(await service.UpdateAsync(id, request.Restricted, request.AllowAnonymous, request.UserIds ?? [], AuditActor.From(context), ct));
    }

    private static async Task<IResult> UpdateUserLibraryAccessAsync(int id, UserLibraryAccessRequest? request, HttpContext context, ILibraryAccessService service, CancellationToken ct)
    {
        if (request is null)
        {
            return TypedResults.Problem("A request body is required.", statusCode: StatusCodes.Status400BadRequest, title: "Bad request");
        }

        return ToResult(await service.UpdateUserAsync(id, request.Limited, request.LibraryIds ?? [], AuditActor.From(context), ct));
    }

    private static async Task<IResult> AuditAsync(int? limit, OpdsyDbContext db, CancellationToken ct)
    {
        var take = Math.Clamp(limit ?? DefaultAuditLimit, 1, MaximumAuditLimit);
        var items = await db.AuditEvents.AsNoTracking().OrderByDescending(e => e.Id).Take(take)
            .Select(e => new AuditEventSummary(e.Id, e.OccurredAt, e.Type, e.UserId, e.UserName, e.RemoteAddress, e.Detail))
            .ToListAsync(ct);
        return TypedResults.Ok(items);
    }

    private static IResult ToResult<T>(ServiceResult<T> result) =>
        result.Succeeded ? TypedResults.Ok(result.Value) : ToProblem(result.Error!);

    private static ProblemHttpResult ToProblem(ServiceError error) => error.Kind switch
    {
        ServiceErrorKind.NotFound => TypedResults.Problem(error.Message, statusCode: StatusCodes.Status404NotFound, title: "Not found"),
        ServiceErrorKind.Conflict => TypedResults.Problem(error.Message, statusCode: StatusCodes.Status409Conflict, title: "Conflict"),
        _ => TypedResults.Problem(error.Message, statusCode: StatusCodes.Status400BadRequest, title: "Bad request"),
    };
}
