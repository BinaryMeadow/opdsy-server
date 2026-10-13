using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Opdsy.Server.Auth.Audit;
using Opdsy.Server.Auth.Users;
using Opdsy.Server.Data;

namespace Opdsy.Server.Auth.Access;

public enum LibraryAccessOutcome
{
    Allowed,
    Challenge,
}

public sealed record LibraryAccessDecision(LibraryAccessOutcome Outcome, IReadOnlySet<int> LibraryIds, bool IsAnonymous);

public interface ILibraryAccessService
{
    Task<LibraryAccessDecision> ResolveAsync(HttpContext context, CancellationToken cancellationToken);

    Task<ServiceResult<LibraryAccessSummary>> GetAsync(int libraryId, CancellationToken cancellationToken);

    Task<ServiceResult<LibraryAccessSummary>> UpdateAsync(
        int libraryId,
        bool restricted,
        bool allowAnonymous,
        IReadOnlyCollection<int> userIds,
        AuditActor actor,
        CancellationToken cancellationToken);
}

internal sealed class LibraryAccessService(OpdsyDbContext db, IAuditLog audit) : ILibraryAccessService
{
    private static readonly IReadOnlySet<int> None = new HashSet<int>();

    public async Task<LibraryAccessDecision> ResolveAsync(HttpContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        var authentication = context.Features.Get<IAuthenticateResultFeature>()?.AuthenticateResult
            ?? await context.AuthenticateAsync();
        if (authentication is { Succeeded: false, Failure: not null })
        {
            return new LibraryAccessDecision(LibraryAccessOutcome.Challenge, None, true);
        }

        var user = context.User;
        if (user.Identity?.IsAuthenticated == true && int.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out var userId))
        {
            var query = db.Libraries.AsNoTracking();
            if (!user.IsInRole(AuthConstants.AdminRole))
            {
                query = query.Where(l => !l.IsRestricted || l.AllowAnonymous || l.UserAccess.Any(a => a.UserId == userId));
            }

            var ids = await query.Select(l => l.Id).ToListAsync(cancellationToken);
            return new LibraryAccessDecision(LibraryAccessOutcome.Allowed, ids.ToHashSet(), false);
        }

        var anonymous = await db.Libraries.AsNoTracking().Where(l => l.AllowAnonymous).Select(l => l.Id).ToListAsync(cancellationToken);
        return anonymous.Count == 0
            ? new LibraryAccessDecision(LibraryAccessOutcome.Challenge, None, true)
            : new LibraryAccessDecision(LibraryAccessOutcome.Allowed, anonymous.ToHashSet(), true);
    }

    public async Task<ServiceResult<LibraryAccessSummary>> GetAsync(int libraryId, CancellationToken cancellationToken)
    {
        var summary = await SummariseAsync(libraryId, cancellationToken);
        return summary is null ? ServiceResult.NotFound<LibraryAccessSummary>("The library does not exist.") : ServiceResult.Ok<LibraryAccessSummary>(summary);
    }

    public async Task<ServiceResult<LibraryAccessSummary>> UpdateAsync(
        int libraryId,
        bool restricted,
        bool allowAnonymous,
        IReadOnlyCollection<int> userIds,
        AuditActor actor,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(userIds);
        ArgumentNullException.ThrowIfNull(actor);
        var library = await db.Libraries.Include(l => l.UserAccess).SingleOrDefaultAsync(l => l.Id == libraryId, cancellationToken);
        if (library is null)
        {
            return ServiceResult.NotFound<LibraryAccessSummary>("The library does not exist.");
        }

        var wanted = userIds.ToHashSet();
        var known = await db.Users.Where(u => wanted.Contains(u.Id)).Select(u => u.Id).ToListAsync(cancellationToken);
        if (known.Count != wanted.Count)
        {
            return ServiceResult.Invalid<LibraryAccessSummary>("One or more user ids do not exist.");
        }

        library.IsRestricted = restricted;
        library.AllowAnonymous = allowAnonymous;
        foreach (var grant in library.UserAccess.Where(a => !wanted.Contains(a.UserId)).ToList())
        {
            library.UserAccess.Remove(grant);
        }

        foreach (var id in wanted.Where(id => library.UserAccess.All(a => a.UserId != id)))
        {
            library.UserAccess.Add(new Data.Entities.LibraryUserAccess { LibraryId = library.Id, UserId = id });
        }

        await db.SaveChangesAsync(cancellationToken);
        var detail = $"Library {library.Id} restricted={restricted} anonymous={allowAnonymous} users=[{string.Join(',', wanted.Order())}].";
        await audit.WriteAsync(new AuditEntry(AuditEventTypes.LibraryAccessChanged, actor, detail), cancellationToken);
        return ServiceResult.Ok<LibraryAccessSummary>((await SummariseAsync(libraryId, cancellationToken))!);
    }

    private async Task<LibraryAccessSummary?> SummariseAsync(int libraryId, CancellationToken cancellationToken)
    {
        var library = await db.Libraries.AsNoTracking().Include(l => l.UserAccess).SingleOrDefaultAsync(l => l.Id == libraryId, cancellationToken);
        return library is null
            ? null
            : new LibraryAccessSummary(library.Id, library.Name, library.IsRestricted, library.AllowAnonymous, [.. library.UserAccess.Select(a => a.UserId).Order()]);
    }
}
