using System.Globalization;
using System.Xml;
using System.Xml.Linq;

var directory = args.Length > 0 ? args[0] : "artifacts/test-results";
var reports = Directory.GetFiles(directory, "coverage.cobertura*.xml", SearchOption.AllDirectories);
if (reports.Length == 0)
{
    Console.Error.WriteLine($"No Cobertura reports found in {directory}.");
    return 1;
}

var lines = CoverageGate.MergeLines(reports);
return CoverageGate.Report(lines) ? 0 : 1;

internal static class CoverageGate
{
    private static readonly Dictionary<string, double> Minimums = new()
    {
        ["Opdsy.Server.Opds"] = 0.80,
        ["Opdsy.Server.Auth"] = 0.80,
        ["Opdsy.Server.Library"] = 0.80,
        ["Opdsy.Server.Metadata"] = 0.80,
    };

    public static Dictionary<(string Package, string File, int Line), bool> MergeLines(IEnumerable<string> reports)
    {
        var lines = new Dictionary<(string, string, int), bool>();
        var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null };
        foreach (var document in reports.Select(report => Load(report, settings)))
        {
            var sources = document.Descendants("source").Select(s => s.Value.Trim()).ToList();
            foreach (var package in document.Descendants("package"))
            {
                AddPackage(lines, package, sources);
            }
        }

        return lines;
    }

    public static bool Report(Dictionary<(string Package, string File, int Line), bool> lines)
    {
        var passed = true;
        Console.WriteLine($"{"Module",-28} {"Lines",7} {"Covered",8} {"Rate",7}  Gate");
        foreach (var group in lines.GroupBy(l => l.Key.Package).OrderBy(g => g.Key, StringComparer.Ordinal))
        {
            var total = group.Count();
            var covered = group.Count(l => l.Value);
            var rate = (double)covered / total;
            var hasGate = Minimums.TryGetValue(group.Key, out var minimum);
            var ok = !hasGate || rate >= minimum;
            passed &= ok;
            var gate = hasGate ? $"{Percent(minimum, "P0")} {(ok ? "ok" : "FAIL")}" : "-";
            Console.WriteLine($"{group.Key,-28} {total,7} {covered,8} {Percent(rate, "P1"),7}  {gate}");
        }

        return passed;
    }

    private static void AddPackage(Dictionary<(string, string, int), bool> lines, XElement package, List<string> sources)
    {
        var name = (string?)package.Attribute("name") ?? "";
        foreach (var @class in package.Descendants("class"))
        {
            var file = Resolve((string?)@class.Attribute("filename") ?? "", sources);
            foreach (var line in @class.Elements("lines").Elements("line"))
            {
                var key = (name, file, (int)line.Attribute("number")!);
                lines[key] = lines.GetValueOrDefault(key) || (long)line.Attribute("hits")! > 0;
            }
        }
    }

    private static XDocument Load(string report, XmlReaderSettings settings)
    {
        using var reader = XmlReader.Create(report, settings);
        return XDocument.Load(reader);
    }

    // Cobertura may report absolute file names, which must not be prefixed with the source directory.
    private static string Resolve(string file, List<string> sources) =>
        sources
            .Select(source => Path.GetFullPath(Path.IsPathRooted(file) ? file : Path.Join(source, file)))
            .FirstOrDefault(File.Exists) ?? file;

    private static string Percent(double value, string format) => value.ToString(format, CultureInfo.InvariantCulture);
}
