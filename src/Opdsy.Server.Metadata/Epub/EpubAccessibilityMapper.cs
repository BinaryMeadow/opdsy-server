using System.Text.RegularExpressions;
using VersOne.Epub.Schema;

namespace Opdsy.Server.Metadata.Epub;

internal static partial class EpubAccessibilityMapper
{
    private static readonly HashSet<string> AccessModes = new(StringComparer.Ordinal)
    {
        "auditory", "chartOnVisual", "chemOnVisual", "colorDependent", "diagramOnVisual", "mathOnVisual",
        "musicOnVisual", "tactile", "textOnVisual", "textual", "visual",
    };

    private static readonly HashSet<string> SufficientModes = new(StringComparer.Ordinal) { "auditory", "tactile", "textual", "visual" };

    private static readonly HashSet<string> Features = new(StringComparer.Ordinal)
    {
        "annotations", "ARIA", "bookmarks", "index", "pageBreakMarkers", "printPageNumbers", "pageNavigation", "readingOrder",
        "structuralNavigation", "tableOfContents", "taggedPDF", "alternativeText", "audioDescription", "closedCaptions",
        "captions", "describedMath", "longDescription", "openCaptions", "signLanguage", "transcript", "displayTransformability",
        "synchronizedAudioText", "timingControl", "unlocked", "ChemML", "latex", "latex-chemistry", "MathML", "MathML-chemistry",
        "ttsMarkup", "highContrastAudio", "highContrastDisplay", "largePrint", "braille", "tactileGraphic", "tactileObject",
        "fullRubyAnnotations", "horizontalWriting", "rubyAnnotations", "verticalWriting", "withAdditionalWordSegmentation",
        "withoutAdditionalWordSegmentation", "none", "unknown",
    };

    private static readonly HashSet<string> Hazards = new(StringComparer.Ordinal)
    {
        "flashing", "motionSimulation", "sound", "none", "noFlashingHazard", "noMotionSimulationHazard", "noSoundHazard",
        "unknown", "unknownFlashingHazard", "unknownMotionSimulationHazard", "unknownSoundHazard",
    };

    public static BookAccessibility? Map(EpubMetadata source)
    {
        var metas = source.MetaItems
            .Where(m => string.IsNullOrEmpty(m.Refines) && !string.IsNullOrWhiteSpace(m.Content))
            .Select(m => (Key: m.Property ?? m.Name ?? "", Value: m.Content.Trim()))
            .ToList();

        var result = new BookAccessibility
        {
            ConformsTo = [.. ConformsTo(source, metas)],
            AccessModes = [.. Values(metas, "schema:accessMode").SelectMany(Split).Where(AccessModes.Contains).Distinct(StringComparer.Ordinal)],
            AccessModesSufficient = [.. Sufficient(metas)],
            Features = [.. Values(metas, "schema:accessibilityFeature").SelectMany(Split).Where(Features.Contains).Distinct(StringComparer.Ordinal)],
            Hazards = [.. Values(metas, "schema:accessibilityHazard").SelectMany(Split).Where(Hazards.Contains).Distinct(StringComparer.Ordinal)],
            Summary = Values(metas, "schema:accessibilitySummary").FirstOrDefault(),
            CertifiedBy = Values(metas, "a11y:certifiedBy").FirstOrDefault(),
            Credential = Values(metas, "a11y:certifierCredential").FirstOrDefault(),
            Report = Values(metas, "a11y:certifierReport").FirstOrDefault(IsAbsoluteUri),
        };
        return result.IsEmpty ? null : result;
    }

    internal static string? ConformanceUri(string value)
    {
        if (IsAbsoluteUri(value))
        {
            return value;
        }

        var match = ConformanceText().Match(value);
        if (!match.Success)
        {
            return null;
        }

        var version = match.Groups["epub"].Value == "1.0" ? "10" : "11";
        var level = match.Groups["level"].Value.ToLowerInvariant();
        return version == "10"
            ? $"http://www.idpf.org/epub/a11y/accessibility-20170105.html#wcag-{level}"
            : $"https://www.w3.org/TR/epub-a11y-11#wcag-{match.Groups["wcag"].Value}-{level}";
    }

    private static IEnumerable<string> ConformsTo(EpubMetadata source, List<(string Key, string Value)> metas) =>
        Values(metas, "dcterms:conformsTo")
            .Concat(source.Links.Where(l => string.IsNullOrEmpty(l.Refines) && l.Href is not null && l.Href.Contains("/a11y", StringComparison.OrdinalIgnoreCase)).Select(l => l.Href))
            .Select(ConformanceUri)
            .OfType<string>()
            .Distinct(StringComparer.Ordinal)
            .Take(10);

    private static IEnumerable<IReadOnlyList<string>> Sufficient(List<(string Key, string Value)> metas) =>
        Values(metas, "schema:accessModeSufficient")
            .Select<string, IReadOnlyList<string>>(v => [.. Split(v).Where(SufficientModes.Contains).Distinct(StringComparer.Ordinal)])
            .Where(s => s.Count > 0)
            .DistinctBy(s => string.Join(',', s))
            .Take(20);

    private static IEnumerable<string> Values(List<(string Key, string Value)> metas, string key) =>
        metas.Where(m => string.Equals(m.Key, key, StringComparison.OrdinalIgnoreCase)).Select(m => m.Value).Take(100);

    private static IEnumerable<string> Split(string value) =>
        value.Split([',', ' '], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    private static bool IsAbsoluteUri(string value) =>
        Uri.TryCreate(value, UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps);

    [GeneratedRegex(@"EPUB\s+Accessibility\s+(?<epub>1\.[01])\s*-\s*WCAG\s+(?<wcag>2\.[0-2])\s+Level\s+(?<level>A{1,3})\b", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase, 1000)]
    private static partial Regex ConformanceText();
}
