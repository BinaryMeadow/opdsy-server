var root = args.Length > 0 ? args[0] : "tests/fixtures";
var register = Path.Combine(root, "SOURCES.md");
if (!File.Exists(register))
{
    Console.Error.WriteLine($"The fixture register {register} is missing.");
    return 1;
}

var listed = File.ReadAllLines(register)
    .Select(line => line.Trim())
    .Where(line => line.StartsWith("- `", StringComparison.Ordinal))
    .Select(line => line[3..])
    .Where(line => line.Contains('`', StringComparison.Ordinal))
    .Select(line => line[..line.IndexOf('`', StringComparison.Ordinal)])
    .ToHashSet(StringComparer.Ordinal);

var unlisted = Directory.GetFiles(root, "*", SearchOption.AllDirectories)
    .Select(file => Path.GetRelativePath(root, file).Replace('\\', '/'))
    .Where(file => file != "SOURCES.md" && !listed.Contains(file))
    .Order(StringComparer.Ordinal)
    .ToList();

foreach (var file in unlisted)
{
    Console.Error.WriteLine($"Fixture {file} is not listed in {register}.");
}

Console.WriteLine(unlisted.Count == 0 ? "ok" : $"{unlisted.Count} unlisted fixture(s).");
return unlisted.Count == 0 ? 0 : 1;
