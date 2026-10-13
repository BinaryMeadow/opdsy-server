using System.Diagnostics.CodeAnalysis;
using System.Text;

namespace Opdsy.Server.Library.Paths;

public sealed class PathGuard
{
    private const int MaxLinkDepth = 40;
    private const int MaxDecodePasses = 4;

    private readonly string normalisedRoot;
    private readonly StringComparison comparison;

    public PathGuard(string root)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(root);
        var full = Path.GetFullPath(root);
        Root = TrimEnd(ResolveRealPath(full) ?? full);
        normalisedRoot = Root.Normalize(NormalizationForm.FormC);
        IsCaseInsensitive = ProbeCaseInsensitive(Root);
        comparison = IsCaseInsensitive ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
    }

    public string Root { get; }

    public bool IsCaseInsensitive { get; }

    public bool TryResolve(string relativePath, [NotNullWhen(true)] out string? fullPath)
    {
        fullPath = null;
        if (!IsSafeRequest(relativePath))
        {
            return false;
        }

        var candidate = Path.GetFullPath(Path.Combine(Root, relativePath.Replace('\\', '/')));
        if (!IsWithin(candidate))
        {
            return false;
        }

        var real = ResolveRealPath(candidate);
        if (real is null || !IsWithin(real))
        {
            return false;
        }

        fullPath = real;
        return true;
    }

    public bool Contains(string absolutePath)
    {
        if (string.IsNullOrEmpty(absolutePath) || absolutePath.Contains('\0', StringComparison.Ordinal) || !Path.IsPathRooted(absolutePath))
        {
            return false;
        }

        var real = ResolveRealPath(Path.GetFullPath(absolutePath));
        return real is not null && IsWithin(real);
    }

    public static string? ResolveRealPath(string path) => ResolveRealPath(path, 0);

    private static string? ResolveRealPath(string path, int depth)
    {
        if (depth > MaxLinkDepth)
        {
            return null;
        }

        var full = Path.GetFullPath(path);
        var current = Path.GetPathRoot(full) ?? "";
        foreach (var segment in full[current.Length..].Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries))
        {
            var next = Path.Combine(current, segment);
            var target = LinkTarget(next);
            if (target is null)
            {
                current = next;
                continue;
            }

            var resolved = ResolveRealPath(Path.GetFullPath(target, current), depth + 1);
            if (resolved is null)
            {
                return null;
            }

            current = resolved;
        }

        return current;
    }

    private static string? LinkTarget(string path)
    {
        try
        {
            FileSystemInfo info = Directory.Exists(path) ? new DirectoryInfo(path) : new FileInfo(path);
            return info.LinkTarget;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private bool IsWithin(string path)
    {
        var normalised = path.Normalize(NormalizationForm.FormC);
        if (string.Equals(TrimEnd(normalised), normalisedRoot, comparison))
        {
            return true;
        }

        var prefix = normalisedRoot.EndsWith(Path.DirectorySeparatorChar) ? normalisedRoot : normalisedRoot + Path.DirectorySeparatorChar;
        return normalised.StartsWith(prefix, comparison);
    }

    private static bool IsSafeRequest(string relativePath)
    {
        if (string.IsNullOrWhiteSpace(relativePath) || relativePath.Contains('\0', StringComparison.Ordinal)
            || relativePath[0] is '/' or '\\' || Path.IsPathRooted(relativePath))
        {
            return false;
        }

        var rawHasTraversal = HasTraversal(relativePath);
        foreach (var variant in Variants(relativePath))
        {
            if (variant.Contains('\0', StringComparison.Ordinal) || (!rawHasTraversal && HasTraversal(variant))
                || (variant.Length > 0 && variant[0] is '/' or '\\'))
            {
                return false;
            }
        }

        return true;
    }

    private static IEnumerable<string> Variants(string value)
    {
        yield return value.Normalize(NormalizationForm.FormKC);
        var current = value;
        for (var pass = 0; pass < MaxDecodePasses; pass++)
        {
            var decoded = Uri.UnescapeDataString(current);
            if (decoded == current)
            {
                yield break;
            }

            yield return decoded;
            yield return decoded.Normalize(NormalizationForm.FormKC);
            current = decoded;
        }
    }

    private static bool HasTraversal(string value) =>
        value.Replace('\\', '/').Split('/').Any(s => s.Trim() == "..");

    private static bool ProbeCaseInsensitive(string root)
    {
        var flipped = new string([.. root.Select(c => char.IsUpper(c) ? char.ToLowerInvariant(c) : char.ToUpperInvariant(c))]);
        if (flipped != root && Directory.Exists(root))
        {
            return Directory.Exists(flipped);
        }

        return OperatingSystem.IsWindows() || OperatingSystem.IsMacOS();
    }

    private static string TrimEnd(string path) => Path.TrimEndingDirectorySeparator(path);
}
