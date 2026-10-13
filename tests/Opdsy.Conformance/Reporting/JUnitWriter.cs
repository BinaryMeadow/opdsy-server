using System.Globalization;
using System.Xml.Linq;
using Opdsy.Conformance.Checks;

namespace Opdsy.Conformance.Reporting;

internal static class JUnitWriter
{
    public static void Write(string path, IReadOnlyList<CheckResult> results)
    {
        var suite = new XElement("testsuite",
            new XAttribute("name", "opdsy-conformance"),
            new XAttribute("tests", results.Count),
            new XAttribute("failures", results.Count(r => r.Outcome.Status == CheckStatus.Failed)),
            new XAttribute("skipped", results.Count(r => r.Outcome.Status == CheckStatus.Skipped)),
            results.Select(ToTestCase));

        new XDocument(new XElement("testsuites", suite)).Save(path);
    }

    private static XElement ToTestCase(CheckResult result)
    {
        var testCase = new XElement("testcase",
            new XAttribute("classname", $"spec {result.Check.SpecReference}"),
            new XAttribute("name", $"{result.Check.Id}: {result.Check.Title}"),
            new XAttribute("time", result.Duration.TotalSeconds.ToString("0.000", CultureInfo.InvariantCulture)));

        switch (result.Outcome.Status)
        {
            case CheckStatus.Failed:
                testCase.Add(new XElement("failure", new XAttribute("message", result.Outcome.Detail ?? "")));
                break;
            case CheckStatus.Skipped:
                testCase.Add(new XElement("skipped", new XAttribute("message", result.Outcome.Detail ?? "")));
                break;
            case CheckStatus.Passed:
                break;
        }

        return testCase;
    }
}
