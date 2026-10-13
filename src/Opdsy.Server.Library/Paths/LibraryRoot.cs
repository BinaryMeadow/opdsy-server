using Microsoft.Extensions.FileSystemGlobbing;

namespace Opdsy.Server.Library.Paths;

public sealed class LibraryRoot
{
    private static readonly EnumerationOptions WalkOptions = new()
    {
        RecurseSubdirectories = false,
        IgnoreInaccessible = true,
        AttributesToSkip = FileAttributes.Hidden | FileAttributes.System | FileAttributes.ReparsePoint,
        ReturnSpecialDirectories = false,
    };

    private readonly Matcher matcher = new(StringComparison.OrdinalIgnoreCase);

    public LibraryRoot(int id, string rootPath, IEnumerable<string> include, IEnumerable<string> exclude)
    {
        ArgumentNullException.ThrowIfNull(include);
        ArgumentNullException.ThrowIfNull(exclude);
        Id = id;
        Guard = new PathGuard(rootPath);
        var includes = include.ToList();
        matcher.AddIncludePatterns(includes.Count == 0 ? ["**/*"] : includes);
        matcher.AddExcludePatterns(exclude);
    }

    public int Id { get; }

    public PathGuard Guard { get; }

    public string FullPath(string relativePath) => Path.Combine(Guard.Root, relativePath);

    public bool Matches(string relativePath) => matcher.Match(relativePath).HasMatches;

    public RootState Probe()
    {
        try
        {
            if (!Directory.Exists(Guard.Root))
            {
                return RootState.Missing;
            }

            return Directory.EnumerateFileSystemEntries(Guard.Root).Any() ? RootState.Populated : RootState.Empty;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return RootState.Missing;
        }
    }

    public IEnumerable<string> EnumerateFiles(Func<string, bool> isSupported)
    {
        ArgumentNullException.ThrowIfNull(isSupported);
        var pending = new Stack<DirectoryInfo>();
        pending.Push(new DirectoryInfo(Guard.Root));
        while (pending.TryPop(out var directory))
        {
            foreach (var entry in directory.EnumerateFileSystemInfos("*", WalkOptions))
            {
                if (entry is DirectoryInfo child)
                {
                    pending.Push(child);
                    continue;
                }

                var relative = Path.GetRelativePath(Guard.Root, entry.FullName).Replace('\\', '/');
                if (isSupported(relative) && Matches(relative))
                {
                    yield return relative;
                }
            }
        }
    }
}

public enum RootState
{
    Missing,
    Empty,
    Populated,
}
