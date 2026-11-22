using System.Text.Json.Serialization;
using Microsoft.Extensions.DependencyInjection;
using Opdsy.Server.Data;
using Opdsy.Server.Data.Entities;
using Opdsy.Server.Library.Configuration;
using Opdsy.Server.Library.Organisation.Import;
using Opdsy.Server.Library.Scanning;

namespace Opdsy.Server.Library.Organisation;

public sealed class OrganisationPreviewRequest
{
    [JsonConverter(typeof(JsonStringEnumConverter<OrganisationMode>))]
    public OrganisationMode Mode { get; set; } = OrganisationMode.Filesystem;

    public string? Template { get; set; }

    public List<string> FallbackTemplates { get; set; } = [];

    public List<HybridRuleDefinition> Rules { get; set; } = [];
}

public sealed record OrganisationPreviewFile(int PublicationId, string Path, string? CurrentFolder, string ProposedFolder);

public sealed record OrganisationPreviewFolder(string Path, int Count);

public sealed record OrganisationPreview(int LibraryId, [property: JsonConverter(typeof(JsonStringEnumConverter<OrganisationMode>))] OrganisationMode Mode, int Publications, int Changed, int FolderCount, bool Truncated, IReadOnlyList<OrganisationPreviewFolder> Folders, IReadOnlyList<OrganisationPreviewFile> Files);

public sealed class OrganisationPreviewService(LibraryCatalogue catalogue, IServiceScopeFactory scopes)
{
    public const int MaxFolders = 25;

    public const int MaxFiles = 25;

    public async Task<OrganisationResult<OrganisationPreview>> PreviewAsync(int libraryId, OrganisationPreviewRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (catalogue.DefinitionOf(libraryId) is not { } definition)
        {
            return new(null, OrganisationError.NotFound("The library was not found."));
        }

        var candidate = new LibraryDefinition { Name = definition.Name, Mode = request.Mode, Template = request.Template, FallbackTemplates = [.. (request.FallbackTemplates ?? []).Where(t => !string.IsNullOrWhiteSpace(t))], Rules = request.Rules ?? [] };
        var failures = new List<string>();
        LibraryOrganisationValidator.Validate(candidate, failures);
        if (failures.Count > 0)
        {
            return new(null, OrganisationError.Invalid(string.Join(" ", failures)));
        }

        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<OpdsyDbContext>();
        var assignments = await FolderIndexer.ComputeAsync(db, libraryId, candidate.ResolveOrganisation(), false, null, cancellationToken);
        var allFolders = assignments
            .GroupBy(a => a.Proposed, StringComparer.Ordinal)
            .Select(g => new OrganisationPreviewFolder(g.Key, g.Count()))
            .ToList();
        var folders = allFolders
            .OrderByDescending(f => f.Count)
            .ThenBy(f => f.Path, StringComparer.OrdinalIgnoreCase)
            .ThenBy(f => f.Path, StringComparer.Ordinal)
            .Take(MaxFolders)
            .ToList();
        var files = assignments.Take(MaxFiles).Select(a => new OrganisationPreviewFile(a.PublicationId, a.RelativePath, a.Current, a.Proposed)).ToList();
        return new(
            new OrganisationPreview(libraryId, request.Mode, assignments.Count, assignments.Count(a => a.Current != a.Proposed), allFolders.Count, allFolders.Count > MaxFolders || assignments.Count > MaxFiles, folders, files),
            null);
    }
}
