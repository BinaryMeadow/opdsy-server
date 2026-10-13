namespace Opdsy.Server.Metadata;

internal static class BookFiles
{
    public static FileStream Open(string path) =>
        new(path, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, FileOptions.Asynchronous);

    public static FileStream OpenSync(string path) =>
        new(path, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, FileOptions.RandomAccess);

    public static string? Trim(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    public static IEnumerable<string> SplitList(string? value, params char[] separators) =>
        string.IsNullOrWhiteSpace(value)
            ? []
            : value.Split(separators, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Distinct(StringComparer.Ordinal);

    public static string MediaTypeFor(string path, IReadOnlyDictionary<string, string> types) =>
        types.TryGetValue(Path.GetExtension(path), out var type) ? type : "application/octet-stream";
}
