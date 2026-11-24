namespace Opdsy.Server.Library.Organisation.Import;

public static class IncomingClutter
{
    private static readonly HashSet<string> Names = new(StringComparer.OrdinalIgnoreCase)
    {
        "@eaDir",
        "#recycle",
        "#snapshot",
        "Thumbs.db",
        "desktop.ini",
    };

    public static bool IsClutter(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        return name.StartsWith('.') || Names.Contains(name);
    }

    public static bool IsInClutter(string root, string path) =>
        Path.GetRelativePath(root, path).Split(Path.DirectorySeparatorChar).Any(IsClutter);
}
