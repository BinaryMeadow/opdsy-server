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
                return ParentBlocksAccess(Guard.Root) ? RootState.Unreadable : RootState.Missing;
            }

            return Directory.EnumerateFileSystemEntries(Guard.Root).Any() ? RootState.Populated : RootState.Empty;
        }
        catch (UnauthorizedAccessException)
        {
            return RootState.Unreadable;
        }
        catch (IOException)
        {
            return RootState.Missing;
        }
    }

    private static bool ParentBlocksAccess(string path)
    {
        var parent = Path.GetDirectoryName(path);
        while (!string.IsNullOrEmpty(parent))
        {
            if (Directory.Exists(parent))
            {
                try
                {
                    _ = Directory.EnumerateFileSystemEntries(parent).Any();
                    return false;
                }
                catch (UnauthorizedAccessException)
                {
                    return true;
                }
                catch (IOException)
                {
                    return false;
                }
            }

            parent = Path.GetDirectoryName(parent);
        }

        return false;
    }

    public IEnumerable<string> EnumerateFiles(Func<string, bool> isSupported)
    {
        ArgumentNullException.ThrowIfNull(isSupported);
        var pending = new Stack<DirectoryInfo>();
        pending.Push(new DirectoryInfo(Guard.Root));
        while (pending.TryPop(out var directory))
        {
            foreach (var entry in Entries(directory))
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

    private static List<FileSystemInfo> Entries(DirectoryInfo directory)
    {
        try
        {
            return [.. directory.EnumerateFileSystemInfos("*", WalkOptions)];
        }
        catch (DirectoryNotFoundException)
        {
            return [];
        }
    }
}

public enum RootState
{
    Missing,
    Unreadable,
    Empty,
    Populated,
}
