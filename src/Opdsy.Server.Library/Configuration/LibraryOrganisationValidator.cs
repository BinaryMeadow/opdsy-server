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

        ValidateFallbacks(library, failures);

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

    private static void ValidateFallbacks(LibraryDefinition library, List<string> failures)
    {
        var name = library.Name;
        if (library.FallbackTemplates.Count == 0)
        {
            return;
        }

        if (library.Mode != OrganisationMode.Managed)
        {
            failures.Add($"Opdsy:Libraries '{name}' sets FallbackTemplates, which apply only in Managed mode.");
            return;
        }

        if (library.FallbackTemplates.Count > PathTemplate.MaxFallbacks)
        {
            failures.Add($"Opdsy:Libraries '{name}' has more than {PathTemplate.MaxFallbacks} fallback templates.");
        }

        for (var i = 0; i < library.FallbackTemplates.Count; i++)
        {
            if (!PathTemplate.TryParse(library.FallbackTemplates[i], isFileTemplate: true, out _, out var error))
            {
                failures.Add($"Opdsy:Libraries '{name}' fallback template {i + 1} is not valid: {error}");
            }
        }
    }
}
