using Opdsy.Server.Data.Entities;

namespace Opdsy.Server.Library.Organisation;

public sealed record HybridRule(string? Directory, string? Field, string? Value, PathTemplate? GroupBy, bool Flatten)
{
    public bool AppliesTo(string directory, OrganisationFields fields)
    {
        ArgumentNullException.ThrowIfNull(directory);
        ArgumentNullException.ThrowIfNull(fields);
        if (Directory is { Length: > 0 } scope && directory != scope && !directory.StartsWith(scope + "/", StringComparison.Ordinal))
        {
            return false;
        }

        return Field is null || fields.Matches(Field, Value ?? "");
    }

    public string FolderFor(OrganisationFields fields)
    {
        var parts = new List<string>();
        if (!string.IsNullOrEmpty(Directory))
        {
            parts.Add(Directory);
        }

        if (!Flatten && GroupBy is not null)
        {
            parts.AddRange(GroupBy.Expand(fields));
        }

        return string.Join('/', parts);
    }
}

public sealed record LibraryOrganisation(OrganisationMode Mode, PathTemplate? Template, string? IncomingPath, IReadOnlyList<HybridRule> Rules)
{
    public static LibraryOrganisation Filesystem { get; } = new(OrganisationMode.Filesystem, null, null, []);
}

public sealed class HybridRuleDefinition
{
    public string? Directory { get; set; }

    public string? Field { get; set; }

    public string? Value { get; set; }

    public string? GroupBy { get; set; }

    public bool Flatten { get; set; }

    public static string NormaliseDirectory(string? directory) =>
        string.Join('/', (directory ?? "").Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));

    public string? Validate()
    {
        var directory = NormaliseDirectory(Directory);
        if (directory.Length == 0 && string.IsNullOrWhiteSpace(Field))
        {
            return "needs a Directory, a Field or both";
        }

        if (directory.Split('/').Any(s => s is "." or "..") || Path.IsPathRooted(Directory ?? ""))
        {
            return "has a Directory that is not a relative path inside the library";
        }

        if (!string.IsNullOrWhiteSpace(Field) && (!OrganisationFields.FieldNames.Contains(Field.Trim().ToLowerInvariant()) || string.IsNullOrWhiteSpace(Value)))
        {
            return $"needs a Field of {string.Join(", ", OrganisationFields.FieldNames)} and a Value";
        }

        if (Flatten == !string.IsNullOrWhiteSpace(GroupBy))
        {
            return "needs exactly one of GroupBy or Flatten";
        }

        return Flatten || PathTemplate.TryParse(GroupBy, isFileTemplate: false, out _, out var error) ? null : "has an invalid GroupBy: " + error;
    }

    public HybridRule ToRule()
    {
        var directory = NormaliseDirectory(Directory);
        return new HybridRule(
            directory.Length == 0 ? null : directory,
            string.IsNullOrWhiteSpace(Field) ? null : Field.Trim().ToLowerInvariant(),
            Value?.Trim(),
            Flatten ? null : PathTemplate.Parse(GroupBy, isFileTemplate: false),
            Flatten);
    }
}
