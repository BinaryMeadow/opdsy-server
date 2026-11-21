using Opdsy.Server.Data.Entities;
using Opdsy.Server.Library.Organisation;

namespace Opdsy.Server.Library.Configuration;

internal static class LibraryOrganisationValidator
{
    public static void Validate(LibraryDefinition library, List<string> failures)
    {
        var name = library.Name;
        if (!Enum.IsDefined(library.Mode))
        {
            failures.Add($"Opdsy:Libraries '{name}' has an unknown Mode; use Filesystem, Managed or Hybrid.");
            return;
        }

        if (library.Mode == OrganisationMode.Managed)
        {
            if (!PathTemplate.TryParse(library.Template, isFileTemplate: true, out _, out var error))
            {
                failures.Add($"Opdsy:Libraries '{name}' needs a valid Template in Managed mode: {error}");
            }
        }
        else if (!string.IsNullOrWhiteSpace(library.Template))
        {
            failures.Add($"Opdsy:Libraries '{name}' sets Template, which applies only in Managed mode.");
        }

        if (library.Mode != OrganisationMode.Hybrid && library.Rules.Count > 0)
        {
            failures.Add($"Opdsy:Libraries '{name}' sets Rules, which apply only in Hybrid mode.");
        }

        for (var i = 0; i < library.Rules.Count; i++)
        {
            if (library.Rules[i].Validate() is { } error)
            {
                failures.Add($"Opdsy:Libraries '{name}' rule {i} {error}.");
            }
        }
    }
}
