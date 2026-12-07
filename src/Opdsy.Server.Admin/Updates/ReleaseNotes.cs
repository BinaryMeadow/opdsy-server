using System.Text;
using System.Text.RegularExpressions;

namespace Opdsy.Server.Admin.Updates;

public sealed record ReleaseNoteGroup(string Title, IReadOnlyList<string> Items);

public sealed record ReleaseNotesEntry(string Version, string? Date, IReadOnlyList<ReleaseNoteGroup> Groups);

public sealed record VersionNotes(string CurrentVersion, ReleaseNotesEntry? Notes);

public sealed partial class ReleaseNotes
{
    private const string ResourceName = "Opdsy.Server.Admin.CHANGELOG.md";
    private readonly Lazy<IReadOnlyList<ReleaseNotesEntry>> entries = new(Load);

    public ReleaseNotesEntry? For(string version)
    {
        ArgumentNullException.ThrowIfNull(version);
        var wanted = UpdateChecker.Normalise(version);
        return entries.Value.FirstOrDefault(entry => string.Equals(entry.Version, wanted, StringComparison.OrdinalIgnoreCase));
    }

    internal static IReadOnlyList<ReleaseNotesEntry> Parse(TextReader reader)
    {
        var result = new List<ReleaseNotesEntry>();
        string? version = null;
        string? date = null;
        var groups = new List<ReleaseNoteGroup>();
        string? title = null;
        var items = new List<string>();
        StringBuilder? item = null;

        void EndItem()
        {
            if (item is not null)
            {
                items.Add(item.ToString());
                item = null;
            }
        }

        void EndGroup()
        {
            EndItem();
            if (title is not null && items.Count > 0)
            {
                groups.Add(new ReleaseNoteGroup(title, items));
            }

            title = null;
            items = [];
        }

        void EndVersion()
        {
            EndGroup();
            if (version is not null)
            {
                result.Add(new ReleaseNotesEntry(version, date, groups));
            }

            version = null;
            date = null;
            groups = [];
        }

        while (reader.ReadLine() is { } line)
        {
            if (VersionHeading().Match(line) is { Success: true } heading)
            {
                EndVersion();
                version = heading.Groups["version"].Value;
                date = heading.Groups["date"].Success ? heading.Groups["date"].Value : null;
            }
            else if (version is null)
            {
                continue;
            }
            else if (line.StartsWith("### ", StringComparison.Ordinal))
            {
                EndGroup();
                title = line[4..].Trim();
            }
            else if (title is not null && line.TrimStart().StartsWith("- ", StringComparison.Ordinal))
            {
                EndItem();
                item = new StringBuilder(line.TrimStart()[2..].Trim());
            }
            else if (item is not null && line.Length > 0 && char.IsWhiteSpace(line[0]))
            {
                item.Append(' ').Append(line.Trim());
            }
            else
            {
                EndItem();
            }
        }

        EndVersion();
        return result;
    }

    private static IReadOnlyList<ReleaseNotesEntry> Load()
    {
        using var stream = typeof(ReleaseNotes).Assembly.GetManifestResourceStream(ResourceName);
        if (stream is null)
        {
            return [];
        }

        using var reader = new StreamReader(stream);
        return Parse(reader);
    }

    [GeneratedRegex(@"^## \[(?<version>[^\]]+)\](?: - (?<date>\d{4}-\d{2}-\d{2}))?")]
    private static partial Regex VersionHeading();
}
