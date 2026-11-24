using System.Globalization;
using Microsoft.AspNetCore.Http;

namespace Opdsy.Server.Opds.Feeds;

internal sealed class OpdsUrls(HttpRequest request)
{
    public const string Root = "/opds/v2";
    public const string AtomRoot = "/opds/v1.2";
    public const string AuthenticationDocumentPath = "/opds/auth";
    public const string AuthenticationDocumentRel = "http://opds-spec.org/auth/document";
    public const string AuthenticationDocumentMediaType = "application/opds-authentication+json";

    private readonly string origin = request.Scheme + "://" + request.Host.ToUriComponent() + request.PathBase.ToUriComponent();

    private static readonly string[] AtomNavigationPaths = ["", "/libraries", "/folders", "/authors", "/series", "/tags", "/languages", "/collections"];

    public string Absolute(string path) => origin + path;

    public string Self() => origin + request.Path.ToUriComponent() + request.QueryString.ToUriComponent();

    public string Start() => Absolute(Root);

    public string AuthenticationDocument() => Absolute(AuthenticationDocumentPath);

    public string Libraries() => Absolute(Root + "/libraries");

    public string Library(int id) => Absolute(Root + "/libraries/" + Number(id));

    public string Folders() => Absolute(Root + "/folders");

    public string LibraryFolder(int id, string path) =>
        Absolute(Root + "/libraries/" + Number(id) + "/folders" + string.Concat(path.Split('/', StringSplitOptions.RemoveEmptyEntries).Select(s => "/" + Uri.EscapeDataString(s))));

    public string Authors() => Absolute(Root + "/authors");

    public string Contributor(int id) => Absolute(Root + "/contributors/" + Number(id));

    public string AllSeries() => Absolute(Root + "/series");

    public string Series(int id) => Absolute(Root + "/series/" + Number(id));

    public string Tags() => Absolute(Root + "/tags");

    public string Tag(int id) => Absolute(Root + "/tags/" + Number(id));

    public string Collections() => Absolute(Root + "/collections");

    public string Collection(int id) => Absolute(Root + "/collections/" + Number(id));

    public string Languages() => Absolute(Root + "/languages");

    public string Language(string code) => Absolute(Root + "/languages/" + Uri.EscapeDataString(code));

    public string Recent() => Absolute(Root + "/recent");

    public string SearchTemplate() => Absolute(Root + "/search{?query,title,author,language}");

    public string Publication(int id) => Absolute(Root + "/publications/" + Number(id));

    public string File(int publicationId, int fileId) => Publication(publicationId) + "/files/" + Number(fileId);

    public string Image(int publicationId, string rel, DateTimeOffset modified) => Publication(publicationId) + "/images/" + Uri.EscapeDataString(rel) + "?v=" + modified.ToUnixTimeMilliseconds().ToString(CultureInfo.InvariantCulture);

    public string Divina(int publicationId) => Publication(publicationId) + "/divina";

    public string DivinaSample(int publicationId) => Divina(publicationId) + "/sample";

    public string Page(int publicationId, int index) => Publication(publicationId) + "/pages/" + Number(index);

    public string Audiobook(int publicationId) => Publication(publicationId) + "/audiobook";

    public string AudiobookSample(int publicationId) => Audiobook(publicationId) + "/sample";

    public string AudiobookSampleTrack(int publicationId, int index) => AudiobookSample(publicationId) + "/tracks/" + Number(index);

    public string AudiobookPackage(int publicationId) => Audiobook(publicationId) + "/package";

    public string Progression(int publicationId) => Publication(publicationId) + "/progression";

    public string Reading() => Absolute(Root + "/reading");

    public string Favourites() => Absolute(Root + "/favourites");

    public string CurrentPath() => origin + request.Path.ToUriComponent();

    public string AtomStart() => Absolute(AtomRoot);

    public string AtomPublication(int publicationId) => Absolute(AtomRoot + "/publications/" + Number(publicationId));

    public string PseStream(int publicationId) => AtomPublication(publicationId) + "/pse/{pageNumber}?maxWidth={maxWidth}";

    public string OpenSearchDescription() => Absolute(AtomRoot + "/opensearch.xml");

    public string AtomSearchTemplate() => Absolute(AtomRoot + "/search?query={searchTerms}");

    public string JsonSearchTemplate() => Absolute(Root + "/search?query={searchTerms}");

    public string? ToAtom(string href) => Swap(href, Root, AtomRoot);

    public string? ToJson(string href) => Swap(href, AtomRoot, Root);

    public string Alternate()
    {
        var self = Self();
        return ToAtom(self) ?? ToJson(self) ?? self;
    }

    public string AtomFeedType(string atomHref)
    {
        var prefix = origin + AtomRoot;
        if (!atomHref.StartsWith(prefix, StringComparison.Ordinal))
        {
            return Http.OpdsMediaTypes.AtomAcquisition;
        }

        var path = atomHref[prefix.Length..];
        var query = path.IndexOf('?', StringComparison.Ordinal);
        path = (query >= 0 ? path[..query] : path).TrimEnd('/');
        return Array.IndexOf(AtomNavigationPaths, path) >= 0 ? Http.OpdsMediaTypes.AtomNavigation : Http.OpdsMediaTypes.AtomAcquisition;
    }

    private string? Swap(string href, string from, string to)
    {
        var prefix = origin + from;
        if (!href.StartsWith(prefix, StringComparison.Ordinal))
        {
            return null;
        }

        var rest = href[prefix.Length..];
        return rest.Length == 0 || rest[0] is '/' or '?' ? origin + to + rest : null;
    }

    public static string Number(int value) => value.ToString(CultureInfo.InvariantCulture);
}
