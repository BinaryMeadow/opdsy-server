using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Opdsy.Server.Admin.Libraries;
using Opdsy.Server.Admin.Publications;
using Opdsy.Server.Auth;
using Opdsy.Server.Auth.Audit;
using Opdsy.Server.Auth.Users;
using Opdsy.Server.Data;
using Opdsy.Server.Library.Publications;
using Opdsy.Server.Metadata;

namespace Opdsy.Server.Admin.Duplicates;

public sealed class AuthorDuplicateService(OpdsyDbContext db, MetadataOverrideService overrides, IAuditLog audit)
{
    public const string NotDuplicates = "The authors are not variants of the same name.";
    public const int MaximumPublications = 2000;

    private static readonly SemaphoreSlim MergeGate = new(1, 1);

    public async Task<PagedResult<AuthorDuplicateGroup>> ListAsync(int skip, int take, CancellationToken cancellationToken)
    {
        (skip, take) = (Math.Max(0, skip), take <= 0 ? 50 : Math.Min(take, PublicationAdminService.MaxTake));
        var groups = await GroupsAsync(cancellationToken);
        return new PagedResult<AuthorDuplicateGroup>(groups.Count, skip, take, [.. groups.Skip(skip).Take(take)]);
    }

    public async Task<AdminResult<AuthorMergeResult>> MergeAsync(AuthorMergeRequest? request, AuditActor actor, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(actor);
        var name = request?.Name?.Trim();
        var ids = request?.ContributorIds?.Distinct().ToList() ?? [];
        if (string.IsNullOrEmpty(name) || name.Length > 200 || ids.Count == 0)
        {
            return AdminResult.Fail<AuthorMergeResult>(StatusCodes.Status400BadRequest, "Choose the authors to merge and the name to keep.");
        }

        await MergeGate.WaitAsync(cancellationToken);
        try
        {
            return await MergeAsync(ids, name, actor, cancellationToken);
        }
        finally
        {
            MergeGate.Release();
        }
    }

    private async Task<AdminResult<AuthorMergeResult>> MergeAsync(List<int> ids, string name, AuditActor actor, CancellationToken cancellationToken)
    {
        var sources = await db.Contributors.AsNoTracking().Where(c => ids.Contains(c.Id)).Select(c => new { c.Id, c.Name }).ToListAsync(cancellationToken);
        if (sources.Count != ids.Count)
        {
            return AdminResult.Fail<AuthorMergeResult>(StatusCodes.Status404NotFound, "One or more authors were not found.");
        }

        var key = ContributorNames.OrderlessKey(name);
        if (key.Length == 0 || sources.Any(s => ContributorNames.OrderlessKey(s.Name) != key))
        {
            return AdminResult.Fail<AuthorMergeResult>(StatusCodes.Status400BadRequest, NotDuplicates);
        }

        var canonical = await CanonicalAsync(name, cancellationToken);
        var others = sources.Select(s => s.Id).Where(id => id != canonical).ToList();
        var publicationIds = await db.PublicationContributors.AsNoTracking()
            .Where(l => others.Contains(l.ContributorId) && l.Role == ContributorRoles.Author)
            .Select(l => l.PublicationId).Distinct().OrderBy(id => id).Take(MaximumPublications + 1).ToListAsync(cancellationToken);
        if (publicationIds.Count > MaximumPublications)
        {
            return AdminResult.Fail<AuthorMergeResult>(StatusCodes.Status409Conflict, $"More than {MaximumPublications} books would change. Merge fewer authors at a time.");
        }

        var updated = await RewriteAsync(publicationIds, key, name, actor.UserName ?? "admin", cancellationToken);
        await db.Contributors.Where(c => others.Contains(c.Id) && !c.Publications.Any()).ExecuteDeleteAsync(cancellationToken);
        var variants = string.Join(", ", sources.Where(s => s.Name != name).Select(s => $"'{s.Name}'"));
        await audit.WriteAsync(new AuditEntry(AuditEventTypes.DuplicateAuthorsMerged, actor, $"Merged author variants {variants} into '{name}' on {updated} publication(s)."), cancellationToken);
        return AdminResult.Ok(new AuthorMergeResult(updated));
    }

    private async Task<int> RewriteAsync(List<int> publicationIds, string key, string name, string editedBy, CancellationToken cancellationToken)
    {
        var updated = 0;
        foreach (var publicationId in publicationIds)
        {
            if (await overrides.GetAsync(publicationId, cancellationToken) is not { } view)
            {
                continue;
            }

            var authors = Replace(view.Effective.GetAuthors().Select(a => a.Name), key, name);
            await overrides.SetAsync(publicationId, (view.Override ?? new MetadataOverride()) with { Authors = authors }, editedBy, cancellationToken);
            updated++;
        }

        return updated;
    }

    internal static List<string> Replace(IEnumerable<string> authors, string key, string name)
    {
        var result = new List<string>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var author in authors.SelectMany(ContributorNames.Split))
        {
            var value = ContributorNames.OrderlessKey(author) == key ? name : author;
            if (seen.Add(ContributorNames.OrderlessKey(value)))
            {
                result.Add(value);
            }
        }

        return result;
    }

    internal static AuthorDuplicateVariant Suggest(IReadOnlyList<AuthorDuplicateVariant> variants) =>
        variants.OrderByDescending(v => v.Publications).ThenBy(v => v.Name.Contains(',', StringComparison.Ordinal)).ThenBy(v => v.Id).First();

    private async Task<int?> CanonicalAsync(string name, CancellationToken cancellationToken)
    {
        var existing = await PublicationMetadataApplier.ExistingContributorAsync(db, name, cancellationToken);
        if (existing is null)
        {
            return null;
        }

        if (existing.Name != name && !await db.Contributors.AnyAsync(c => c.Name == name, cancellationToken))
        {
            existing.Name = name;
            await db.SaveChangesAsync(cancellationToken);
        }

        return existing.Id;
    }

    private async Task<List<AuthorDuplicateGroup>> GroupsAsync(CancellationToken cancellationToken)
    {
        var authors = await db.Contributors.AsNoTracking()
            .Select(c => new { c.Id, c.Name, Publications = c.Publications.Count(l => l.Role == ContributorRoles.Author) })
            .Where(c => c.Publications > 0)
            .ToListAsync(cancellationToken);
        return
        [
            .. authors
                .Select(a => (Key: ContributorNames.OrderlessKey(a.Name), Variant: new AuthorDuplicateVariant(a.Id, a.Name, a.Publications)))
                .Where(a => a.Key.Length > 0)
                .GroupBy(a => a.Key, StringComparer.Ordinal)
                .Where(g => g.Skip(1).Any())
                .Select(g =>
                {
                    var variants = g.Select(a => a.Variant).OrderByDescending(v => v.Publications).ThenBy(v => v.Name, StringComparer.OrdinalIgnoreCase).ToList();
                    return new AuthorDuplicateGroup(g.Key, Suggest(variants).Name, variants.Sum(v => v.Publications), variants);
                })
                .OrderByDescending(g => g.TotalPublications)
                .ThenBy(g => g.Key, StringComparer.Ordinal),
        ];
    }
}
