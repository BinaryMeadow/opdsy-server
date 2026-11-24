using Microsoft.Extensions.Primitives;
using Microsoft.Net.Http.Headers;

namespace Opdsy.Server.Opds.Http;

public static class OpdsMediaTypes
{
    public const string Feed = "application/opds+json";
    public const string Publication = "application/opds-publication+json";
    public const string Problem = "application/problem+json";
    public const string OpenAccess = "http://opds-spec.org/acquisition/open-access";
    public const string Sample = "http://opds-spec.org/acquisition/sample";
    public const string Divina = "application/divina+json";
    public const string DivinaProfile = "https://readium.org/webpub-manifest/profiles/divina";
    public const string Audiobook = "application/audiobook+json";
    public const string AudiobookPackage = "application/audiobook+zip";
    public const string AudiobookProfile = "https://readium.org/webpub-manifest/profiles/audiobook";
    public const string Mp3 = "audio/mpeg";
    public const string ComicZip = "application/vnd.comicbook+zip";
    public const string ComicRar = "application/vnd.comicbook-rar";
    public const string Comic7z = "application/x-cb7";
    public const string ComicTar = "application/x-cbt";
    public const string Pdf = "application/pdf";
    public const string Epub = "application/epub+zip";
    public const string Mobi = "application/x-mobipocket-ebook";
    public const string Kindle = "application/vnd.amazon.ebook";
    public const string Progression = "application/opds-progression+json";
    public const string ProgressionRel = "http://opds-spec.org/progression";
    public const string AtomNavigation = "application/atom+xml;profile=opds-catalog;kind=navigation";
    public const string AtomAcquisition = "application/atom+xml;profile=opds-catalog;kind=acquisition";
    public const string AtomEntry = "application/atom+xml;type=entry;profile=opds-catalog";
    public const string OpenSearchDescription = "application/opensearchdescription+xml";
    public const string PseStreamRel = "http://vaemendis.net/opds-pse/stream";

    public static bool IsComic(string? mediaType) => mediaType is ComicZip or ComicRar or Comic7z or ComicTar;

    public static bool IsReflowable(string? mediaType) => mediaType is Epub or Mobi;

    public static bool IsReflowable(string? mediaType, string path) =>
        IsReflowable(mediaType) || (mediaType == Kindle && Path.GetExtension(path).Equals(".azw", StringComparison.OrdinalIgnoreCase));

    public static bool IsPaged(string? mediaType) => IsComic(mediaType) || mediaType == Pdf;

    public static bool IsAudio(string? mediaType) => mediaType is not null && mediaType.StartsWith("audio/", StringComparison.OrdinalIgnoreCase);
}

internal static class ContentNegotiation
{
    private const int NoMatch = -1;

    public static bool Accepts(StringValues accept, string mediaType)
    {
        if (StringValues.IsNullOrEmpty(accept) || !MediaTypeHeaderValue.TryParseList(accept, out var ranges) || ranges.Count == 0)
        {
            return true;
        }

        var produced = MediaTypeHeaderValue.Parse(mediaType);
        var best = NoMatch;
        var quality = 0d;
        foreach (var range in ranges)
        {
            var specificity = Specificity(range, produced);
            var q = range.Quality ?? 1d;
            if (specificity > best)
            {
                best = specificity;
                quality = q;
            }
            else if (specificity == best && q > quality)
            {
                quality = q;
            }
        }

        return best != NoMatch && quality > 0;
    }

    private static int Specificity(MediaTypeHeaderValue range, MediaTypeHeaderValue produced)
    {
        if (range.MatchesAllTypes)
        {
            return 0;
        }

        if (!range.Type.Equals(produced.Type, StringComparison.OrdinalIgnoreCase))
        {
            return NoMatch;
        }

        if (range.MatchesAllSubTypes)
        {
            return 1;
        }

        if (range.SubType.Equals(produced.SubType, StringComparison.OrdinalIgnoreCase))
        {
            return 3;
        }

        return IsSuffixFamily(range, produced, "json") || IsSuffixFamily(range, produced, "xml") ? 2 : NoMatch;
    }

    private static bool IsSuffixFamily(MediaTypeHeaderValue range, MediaTypeHeaderValue produced, string suffix) =>
        range.SubType.Equals(suffix, StringComparison.OrdinalIgnoreCase)
        && produced.Suffix.Equals(suffix, StringComparison.OrdinalIgnoreCase);
}
