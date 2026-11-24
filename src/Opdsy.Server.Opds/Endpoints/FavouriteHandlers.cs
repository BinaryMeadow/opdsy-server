using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Opdsy.Server.Opds.Feeds;
using Opdsy.Server.Opds.Http;

namespace Opdsy.Server.Opds.Endpoints;

internal static class FavouriteHandlers
{
    public static async Task<IResult> PutAsync(int id, CatalogueQueries queries, TimeProvider time, CancellationToken cancellationToken)
    {
        var target = await ResolveAsync(id, queries, cancellationToken);
        if (target.Error is not null)
        {
            return target.Error;
        }

        var added = time.GetUtcNow().UtcTicks;
        await queries.Db.Database.ExecuteSqlAsync(
            $"INSERT INTO Favourites (UserId, PublicationId, AddedAt) VALUES ({target.UserId}, {id}, {added}) ON CONFLICT (UserId, PublicationId) DO NOTHING",
            cancellationToken);
        return TypedResults.NoContent();
    }

    public static async Task<IResult> DeleteAsync(int id, CatalogueQueries queries, CancellationToken cancellationToken)
    {
        var target = await ResolveAsync(id, queries, cancellationToken);
        if (target.Error is not null)
        {
            return target.Error;
        }

        await queries.Db.Favourites.Where(f => f.UserId == target.UserId && f.PublicationId == id).ExecuteDeleteAsync(cancellationToken);
        return TypedResults.NoContent();
    }

    public static async Task<IResult> PutFolderAsync(int library, string? path, CatalogueQueries queries, TimeProvider time, CancellationToken cancellationToken)
    {
        if (queries.Scope.UserId is not { } userId)
        {
            return TypedResults.Challenge();
        }

        if (FolderTree.Normalise(path) is not { } folder)
        {
            return Problems.NotFound("The folder does not exist.");
        }

        if (!await queries.Libraries().AnyAsync(l => l.Id == library, cancellationToken))
        {
            return await queries.LibraryExistsAsync(library, cancellationToken)
                ? Problems.Forbidden("You do not have access to this library.")
                : Problems.NotFound("The library does not exist.");
        }

        if (await FolderTree.ChildrenAsync(queries, library, folder, cancellationToken) is null)
        {
            return Problems.NotFound("The folder does not exist.");
        }

        var added = time.GetUtcNow().UtcTicks;
        await queries.Db.Database.ExecuteSqlAsync(
            $"INSERT INTO FolderFavourites (UserId, LibraryId, Path, AddedAt) VALUES ({userId}, {library}, {folder}, {added}) ON CONFLICT (UserId, LibraryId, Path) DO NOTHING",
            cancellationToken);
        return TypedResults.NoContent();
    }

    public static async Task<IResult> DeleteFolderAsync(int library, string? path, CatalogueQueries queries, CancellationToken cancellationToken)
    {
        if (queries.Scope.UserId is not { } userId)
        {
            return TypedResults.Challenge();
        }

        if (FolderTree.Normalise(path) is not { } folder)
        {
            return Problems.NotFound("The folder does not exist.");
        }

        await queries.Db.FolderFavourites.Where(f => f.UserId == userId && f.LibraryId == library && f.Path == folder).ExecuteDeleteAsync(cancellationToken);
        return TypedResults.NoContent();
    }

    private static async Task<FavouriteTarget> ResolveAsync(int id, CatalogueQueries queries, CancellationToken cancellationToken)
    {
        if (queries.Scope.UserId is not { } userId)
        {
            return new FavouriteTarget(0, TypedResults.Challenge());
        }

        if (await queries.Reachable().AnyAsync(p => p.Id == id, cancellationToken))
        {
            return new FavouriteTarget(userId, null);
        }

        return new FavouriteTarget(0, await queries.PublicationExistsAsync(id, cancellationToken)
            ? Problems.Forbidden("You do not have access to this publication.")
            : Problems.NotFound("The publication does not exist."));
    }

    private sealed record FavouriteTarget(int UserId, IResult? Error);
}
