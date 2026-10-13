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
        else if (!string.IsNullOrWhiteSpace(library.Template) || !string.IsNullOrWhiteSpace(library.Incoming))
        {
            failures.Add($"Opdsy:Libraries '{name}' sets Template or Incoming, which apply only in Managed mode.");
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

    public static void ValidateIncoming(IReadOnlyList<ResolvedLibrary> libraries, List<string> failures)
    {
        foreach (var library in libraries.Where(l => l.Organisation.IncomingPath is not null))
        {
            var incoming = library.Organisation.IncomingPath!;
            if (libraries.Any(other => LibraryOptionsValidator.Overlaps(incoming, other.RootPath)))
            {
                failures.Add($"Opdsy:Libraries '{library.Name}' Incoming must not be the same as, inside, or around a library path.");
            }

            if (libraries.Any(other => other != library && other.Organisation.IncomingPath is { } second && LibraryOptionsValidator.Overlaps(incoming, second)))
            {
                failures.Add($"Opdsy:Libraries '{library.Name}' Incoming must not overlap another library's Incoming directory.");
            }
        }
    }
}
