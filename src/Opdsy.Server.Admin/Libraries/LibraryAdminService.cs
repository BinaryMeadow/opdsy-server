using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Opdsy.Server.Data;
using Opdsy.Server.Data.Entities;
using Opdsy.Server.Library.Configuration;
using Opdsy.Server.Library.Scanning;

namespace Opdsy.Server.Admin.Libraries;

public sealed record AdminResult<T>(T? Value, int StatusCode, string? Error, IReadOnlyList<string>? Errors = null)
{
    public bool Succeeded => Error is null;
}

public static class AdminResult
{
    public static AdminResult<T> Ok<T>(T value) => new(value, StatusCodes.Status200OK, null);

    public static AdminResult<T> Fail<T>(int statusCode, string error, IReadOnlyList<string>? errors = null) => new(default, statusCode, error, errors);
}

public sealed class LibraryAdminService(OpdsyDbContext db, LibraryDefinitionStore store, LibraryCatalogue catalogue, ScanCoordinator coordinator, ScanProgressTracker progress)
{
    public const string ConfiguredElsewhere = "This library is defined in the server configuration. Change it there and restart the server.";
    public const string NotFound = "Library not found.";

    public async Task<IReadOnlyList<LibrarySummary>> ListAsync(HttpRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var ids = catalogue.ConfiguredLibraryIds;
        var libraries = await db.Libraries.AsNoTracking().Where(l => ids.Contains(l.Id)).OrderBy(l => l.Position).ThenBy(l => l.Name).ToListAsync(cancellationToken);
        var counts = await CountsAsync(ids, cancellationToken);
        var scans = await db.LibraryScans.AsNoTracking().Where(s => ids.Contains(s.LibraryId))
            .GroupBy(s => s.LibraryId).Select(g => g.OrderByDescending(s => s.Id).First()).ToListAsync(cancellationToken);
        var stored = store.List();
        var origin = request.Scheme + "://" + request.Host.ToUriComponent() + request.PathBase.ToUriComponent();
        return [.. libraries.Select(l => Summarise(l, stored, counts.GetValueOrDefault(l.Id, new LibraryCounts(0, 0, 0, 0)), scans.FirstOrDefault(s => s.LibraryId == l.Id), origin))];
    }

    public async Task<AdminResult<int>> CreateAsync(LibraryRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var definition = ToDefinition(request);
        var result = await store.AddAsync(definition, cancellationToken);
        if (!result.Succeeded)
        {
            return AdminResult.Fail<int>(StatusCodes.Status400BadRequest, "The library settings are not valid.", result.Errors);
        }

        await coordinator.ApplyLibraryChangesAsync(cancellationToken);
        var id = await db.Libraries.AsNoTracking().Where(l => l.Name == definition.Name).Select(l => l.Id).FirstAsync(cancellationToken);
        return AdminResult.Ok(id);
    }

    public async Task<AdminResult<int>> UpdateAsync(int id, LibraryRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var name = catalogue.DefinitionOf(id)?.Name;
        if (name is null)
        {
            return AdminResult.Fail<int>(StatusCodes.Status404NotFound, NotFound);
        }

        if (!store.IsManaged(name))
        {
            return AdminResult.Fail<int>(StatusCodes.Status409Conflict, ConfiguredElsewhere);
        }

        var result = await store.UpdateAsync(name, ToDefinition(request), cancellationToken);
        if (!result.Succeeded)
        {
            return AdminResult.Fail<int>(StatusCodes.Status400BadRequest, "The library settings are not valid.", result.Errors);
        }

        await coordinator.ApplyLibraryChangesAsync(cancellationToken);
        return AdminResult.Ok(id);
    }

    public async Task<AdminResult<int>> DeleteAsync(int id, CancellationToken cancellationToken)
    {
        var name = catalogue.DefinitionOf(id)?.Name;
        if (name is null)
        {
            return AdminResult.Fail<int>(StatusCodes.Status404NotFound, NotFound);
        }

        if (!store.IsManaged(name))
        {
            return AdminResult.Fail<int>(StatusCodes.Status409Conflict, ConfiguredElsewhere);
        }

        var result = await store.RemoveAsync(name, cancellationToken);
        if (!result.Succeeded)
        {
            return AdminResult.Fail<int>(StatusCodes.Status400BadRequest, "The library could not be removed.", result.Errors);
        }

        await coordinator.ApplyLibraryChangesAsync(cancellationToken);
        return AdminResult.Ok(id);
    }

    public async Task<AdminResult<int>> ReorderAsync(IReadOnlyList<int> ids, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(ids);
        var configured = catalogue.ConfiguredLibraryIds;
        if (ids.Count != configured.Count || ids.Distinct().Count() != ids.Count || !ids.All(configured.Contains))
        {
            return AdminResult.Fail<int>(StatusCodes.Status400BadRequest, "List every library exactly once.");
        }

        var libraries = await db.Libraries.OrderBy(l => l.Position).ThenBy(l => l.Name).ToListAsync(cancellationToken);
        var ordered = ids.Select(id => libraries.First(l => l.Id == id)).Concat(libraries.Where(l => !ids.Contains(l.Id)));
        var position = 0;
        foreach (var library in ordered)
        {
            library.Position = position++;
        }

        await db.SaveChangesAsync(cancellationToken);
        return AdminResult.Ok(ids.Count);
    }

    private async Task<Dictionary<int, LibraryCounts>> CountsAsync(IReadOnlyList<int> ids, CancellationToken cancellationToken)
    {
        var rows = await db.LibraryFiles.AsNoTracking().Where(f => ids.Contains(f.LibraryId))
            .GroupBy(f => f.LibraryId)
            .Select(g => new
            {
                LibraryId = g.Key,
                Files = g.Count(),
                Missing = g.Count(f => f.IsMissing),
                Failed = g.Count(f => f.ScanError != null),
            })
            .ToListAsync(cancellationToken);
        var publications = await db.LibraryFiles.AsNoTracking().Where(f => ids.Contains(f.LibraryId) && !f.IsMissing && f.PublicationId != null)
            .Select(f => new { f.LibraryId, f.PublicationId }).Distinct()
            .GroupBy(f => f.LibraryId).Select(g => new { LibraryId = g.Key, Count = g.Count() })
            .ToListAsync(cancellationToken);
        return rows.ToDictionary(
            r => r.LibraryId,
            r => new LibraryCounts(publications.FirstOrDefault(p => p.LibraryId == r.LibraryId)?.Count ?? 0, r.Files, r.Missing, r.Failed));
    }

    private LibrarySummary Summarise(Data.Entities.Library library, IReadOnlyList<StoredLibrary> stored, LibraryCounts counts, LibraryScan? scan, string origin)
    {
        var entry = stored.FirstOrDefault(s => string.Equals(s.Definition.Name.Trim(), library.Name, StringComparison.OrdinalIgnoreCase));
        var definition = entry?.Definition ?? new LibraryDefinition { Name = library.Name };
        var id = library.Id.ToString(System.Globalization.CultureInfo.InvariantCulture);
        return new LibrarySummary(
            library.Id,
            library.Name,
            library.RootPath,
            definition.Path,
            definition.Include,
            definition.Exclude,
            library.OrganisationMode,
            definition.Kind,
            definition.Template,
            definition.FallbackTemplates,
            definition.Rules,
            definition.Incoming,
            catalogue.DefinitionOf(library.Id)?.IncomingPath,
            entry?.Source == LibrarySource.Managed,
            library.IsOffline,
            library.IsRestricted,
            library.AllowAnonymous,
            coordinator.RunningLibraryId == library.Id,
            coordinator.QueuedLibraryIds.Contains(library.Id),
            counts,
            scan is null ? null : new LibraryScanSummary(scan.Id, scan.StartedAt, scan.CompletedAt, scan.FilesProcessed, scan.FilesFailed),
            new OpdsLinks(origin + "/opds/v2/libraries/" + id, origin + "/opds/v1.2/libraries/" + id),
            library.IsOffline ? OfflineReason(library) : null,
            LibraryScanProgress.From(progress.Get(library.Id)),
            definition.SkipSubfolderMatching,
            definition.ExcludeFromAuthors);
    }

    private static string OfflineReason(Data.Entities.Library library) =>
        new Library.Paths.LibraryRoot(library.Id, library.RootPath, [], []).Probe() switch
        {
            Library.Paths.RootState.Unreadable => "unreadable",
            Library.Paths.RootState.Missing => "missing",
            _ => "empty",
        };

    private static LibraryDefinition ToDefinition(LibraryRequest request) => new()
    {
        Name = request.Name?.Trim() ?? string.Empty,
        Path = string.IsNullOrWhiteSpace(request.Path) ? null : request.Path.Trim(),
        Include = [.. request.Include ?? []],
        Exclude = [.. request.Exclude ?? []],
        Mode = request.Mode ?? OrganisationMode.Filesystem,
        Kind = request.Kind ?? LibraryKind.Mixed,
        Template = string.IsNullOrWhiteSpace(request.Template) ? null : request.Template.Trim(),
        FallbackTemplates = request.Mode != OrganisationMode.Managed ? [] : [.. (request.FallbackTemplates ?? []).Where(t => !string.IsNullOrWhiteSpace(t)).Select(t => t.Trim())],
        Rules = [.. request.Rules ?? []],
        Incoming = string.IsNullOrWhiteSpace(request.Incoming) ? null : request.Incoming.Trim(),
        SkipSubfolderMatching = request.SkipSubfolderMatching ?? false,
        ExcludeFromAuthors = request.ExcludeFromAuthors ?? false,
    };
}
