using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Opdsy.Server.Admin.Libraries;
using Opdsy.Server.Admin.Publications;
using Opdsy.Server.Auth;
using Opdsy.Server.Auth.Audit;
using Opdsy.Server.Auth.Users;
using Opdsy.Server.Data;
using Opdsy.Server.Data.Entities;
using Opdsy.Server.Library.Paths;
using Opdsy.Server.Library.Scanning;
using Opdsy.Server.Metadata;

namespace Opdsy.Server.Admin.Duplicates;

public sealed partial class DuplicateService(
    OpdsyDbContext db,
    LibraryCatalogue catalogue,
    ILibraryScanScheduler scheduler,
    IAuditLog audit,
    PublicationAdminService publications,
    ILogger<DuplicateService> logger)
{
    public const string ReadOnlyLibrary = "Files can only be deleted from managed libraries. The server never writes to filesystem or hybrid libraries.";
    public const string NotADuplicate = "The file has no remaining duplicate, so it was not deleted.";

    private static readonly SemaphoreSlim DeleteGate = new(1, 1);

    public async Task<PagedResult<DuplicateGroup>> ListAsync(DuplicateKind kind, int skip, int take, CancellationToken cancellationToken)
    {
        (skip, take) = (Math.Max(0, skip), take <= 0 ? 50 : Math.Min(take, PublicationAdminService.MaxTake));
        return kind == DuplicateKind.Exact
            ? await ExactAsync(skip, take, cancellationToken)
            : await LikelyAsync(skip, take, cancellationToken);
    }

    public async Task<AdminResult<bool>> DeleteAsync(int fileId, AuditActor actor, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(actor);
        await DeleteGate.WaitAsync(cancellationToken);
        try
        {
            var file = await db.LibraryFiles.AsNoTracking().FirstOrDefaultAsync(f => f.Id == fileId && !f.IsMissing, cancellationToken);
            if (file is null || Root(file.LibraryId) is not { } root || !root.Guard.TryResolve(file.RelativePath, out var fullPath) || !File.Exists(fullPath))
            {
                return AdminResult.Fail<bool>(StatusCodes.Status404NotFound, "The file was not found.");
            }

            if (!IsWritable(file.LibraryId))
            {
                return AdminResult.Fail<bool>(StatusCodes.Status409Conflict, ReadOnlyLibrary);
            }

            if (!await HasDuplicateOnDiskAsync(file, cancellationToken))
            {
                return AdminResult.Fail<bool>(StatusCodes.Status409Conflict, NotADuplicate);
            }

            File.Delete(fullPath);
            await publications.RemoveFileRecordsAsync([file.Id], cancellationToken);
            LogDeleted(file.Id, file.LibraryId);
            await audit.WriteAsync(new AuditEntry(AuditEventTypes.DuplicateDeleted, actor, $"Library {file.LibraryId}: deleted duplicate '{file.RelativePath}' ({file.Length} bytes, SHA-256 {file.ContentHash})."), cancellationToken);
            scheduler.RequestScan(file.LibraryId);
            return AdminResult.Ok(true);
        }
        finally
        {
            DeleteGate.Release();
        }
    }

    internal static string Normalise(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return "";
        }

        var builder = new StringBuilder(value.Length);
        var space = false;
        foreach (var c in value.Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark)
            {
                continue;
            }

            if (char.IsLetterOrDigit(c))
            {
                if (space && builder.Length > 0)
                {
                    builder.Append(' ');
                }

                builder.Append(char.ToLowerInvariant(c));
                space = false;
            }
            else
            {
                space = true;
            }
        }

        return builder.ToString();
    }

    private async Task<PagedResult<DuplicateGroup>> ExactAsync(int skip, int take, CancellationToken cancellationToken)
    {
        var hashes = db.LibraryFiles
            .Where(f => !f.IsMissing && f.ContentHash != null)
            .GroupBy(f => f.ContentHash!)
            .Where(g => g.Count() > 1)
            .Select(g => new { Hash = g.Key, Length = g.Max(f => f.Length) });
        var total = await hashes.CountAsync(cancellationToken);
        var page = await hashes.OrderByDescending(h => h.Length).ThenBy(h => h.Hash).Skip(skip).Take(take).Select(h => h.Hash).ToListAsync(cancellationToken);
        var files = await Files(db.LibraryFiles.Where(f => !f.IsMissing && f.ContentHash != null && page.Contains(f.ContentHash)), cancellationToken);
        var groups = page.Select(hash =>
        {
            var members = files.Where(f => f.ContentHash == hash).ToList();
            return new DuplicateGroup(DuplicateKind.Exact, hash, members[0].PublicationTitle, null, members.Sum(f => f.Length), members);
        }).ToList();
        return new PagedResult<DuplicateGroup>(total, skip, take, groups);
    }

    private async Task<PagedResult<DuplicateGroup>> LikelyAsync(int skip, int take, CancellationToken cancellationToken)
    {
        var groups = await LikelyGroupsAsync(cancellationToken);
        var page = groups.Skip(skip).Take(take).ToList();
        var ids = page.SelectMany(g => g.Publications).ToList();
        var files = await Files(db.LibraryFiles.Where(f => !f.IsMissing && f.PublicationId != null && ids.Contains(f.PublicationId.Value)), cancellationToken);
        var result = page.Select(g =>
        {
            var members = files.Where(f => g.Publications.Contains(f.PublicationId!.Value)).ToList();
            return new DuplicateGroup(DuplicateKind.Likely, g.Key, g.Title, g.Author, members.Sum(f => f.Length), members);
        }).ToList();
        return new PagedResult<DuplicateGroup>(groups.Count, skip, take, result);
    }

    private async Task<List<LikelyGroup>> LikelyGroupsAsync(CancellationToken cancellationToken)
    {
        var rows = await db.Publications.AsNoTracking()
            .Where(p => p.UnavailableSince == null)
            .Matchable(catalogue.SubfolderMatchingSkipped)
            .Select(p => new
            {
                p.Id,
                p.Title,
                Author = p.Contributors.Where(c => c.Role == ContributorRoles.Author).OrderBy(c => c.Position).Select(c => c.Contributor!.Name).FirstOrDefault(),
                Hashes = p.Files.Where(f => !f.IsMissing).Select(f => f.ContentHash).ToList(),
                Folder = p.Files.Where(f => !f.IsMissing).OrderBy(f => f.LibraryId).ThenBy(f => f.RelativePath).Select(f => new { f.LibraryId, f.RelativePath }).FirstOrDefault(),
                MediaTypes = p.Files.Where(f => !f.IsMissing).Select(f => f.MediaType).ToList(),
            })
            .ToListAsync(cancellationToken);
        return [.. rows
            .Select(r => new { Row = r, Key = LikelyKey(r.Title, r.Author, r.Folder?.LibraryId, r.Folder?.RelativePath) + (r.MediaTypes.Any(MediaTypes.IsAudio) ? "|audio" : ""), Files = string.Join(',', r.Hashes.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)) })
            .Where(r => r.Key.Length > 1 && !r.Key.StartsWith('|'))
            .GroupBy(r => r.Key, StringComparer.Ordinal)
            .Where(g => g.Count() > 1 && g.Select(r => r.Files).Distinct(StringComparer.Ordinal).Count() > 1)
            .Select(g => new LikelyGroup(g.Key, g.First().Row.Title, g.First().Row.Author, [.. g.Select(r => r.Row.Id).Order()]))
            .OrderBy(g => g.Key, StringComparer.Ordinal)];
    }

    internal static string LikelyKey(string? title, string? author, int? libraryId, string? relativePath)
    {
        var key = Normalise(title) + "|" + Normalise(author);
        if (!IsIssueNumber(title) || libraryId is null)
        {
            return key;
        }

        var slash = relativePath?.LastIndexOf('/') ?? -1;
        return $"{key}|{libraryId}:{(slash < 0 ? "" : relativePath![..slash])}";
    }

    internal static bool IsIssueNumber(string? title) => IssueNumber().IsMatch(Normalise(title));

    [GeneratedRegex(@"^((issue|vol|volume|book|chapter|ch|part|no|number|tome|episode|ep|t)\s?)?\d+$", RegexOptions.CultureInvariant)]
    private static partial Regex IssueNumber();

    private async Task<bool> HasDuplicateOnDiskAsync(LibraryFile file, CancellationToken cancellationToken)
    {
        var others = new List<LibraryFile>();
        if (file.ContentHash is { } hash)
        {
            others.AddRange(await db.LibraryFiles.AsNoTracking().Where(f => f.Id != file.Id && !f.IsMissing && f.ContentHash == hash).ToListAsync(cancellationToken));
        }

        if (file.PublicationId is { } publication && (await LikelyGroupsAsync(cancellationToken)).FirstOrDefault(g => g.Publications.Contains(publication)) is { } group)
        {
            var peers = group.Publications.Where(p => p != publication).ToList();
            others.AddRange(await db.LibraryFiles.AsNoTracking().Where(f => !f.IsMissing && f.PublicationId != null && peers.Contains(f.PublicationId.Value)).ToListAsync(cancellationToken));
        }

        return others.Any(f => Root(f.LibraryId) is { } root && root.Guard.TryResolve(f.RelativePath, out var path) && File.Exists(path));
    }

    private async Task<List<DuplicateFile>> Files(IQueryable<LibraryFile> query, CancellationToken cancellationToken)
    {
        var rows = await query.AsNoTracking()
            .OrderBy(f => f.LibraryId).ThenBy(f => f.RelativePath)
            .Select(f => new { f.Id, f.LibraryId, LibraryName = f.Library!.Name, f.RelativePath, f.MediaType, f.Length, f.ContentHash, f.PublicationId, Title = f.Publication == null ? null : f.Publication.Title })
            .ToListAsync(cancellationToken);
        return [.. rows.Select(f => new DuplicateFile(f.Id, f.LibraryId, f.LibraryName, f.RelativePath, f.MediaType, f.Length, f.ContentHash, f.PublicationId, f.Title, IsWritable(f.LibraryId)))];
    }

    private bool IsWritable(int libraryId) => catalogue.DefinitionOf(libraryId)?.Organisation.Mode == OrganisationMode.Managed;

    private LibraryRoot? Root(int libraryId) =>
        catalogue.DefinitionOf(libraryId) is { } definition ? new LibraryRoot(libraryId, definition.RootPath, definition.Include, definition.Exclude) : null;

    [LoggerMessage(Level = LogLevel.Information, Message = "Deleted duplicate file {FileId} from library {LibraryId}")]
    private partial void LogDeleted(int fileId, int libraryId);

    private sealed record LikelyGroup(string Key, string Title, string? Author, IReadOnlyList<int> Publications);
}
