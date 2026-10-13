namespace Opdsy.Server.Opds.Atom;

internal static class AtomNames
{
    public const string Atom = "http://www.w3.org/2005/Atom";
    public const string DublinCore = "http://purl.org/dc/terms/";
    public const string Opds = "http://opds-spec.org/2010/catalog";
    public const string OpenSearch = "http://a9.com/-/spec/opensearch/1.1/";
    public const string Thread = "http://purl.org/syndication/thread/1.0";
    public const string Pse = "http://vaemendis.net/opds-pse/ns";
    public const string Xmlns = "http://www.w3.org/2000/xmlns/";
    public const string FacetRel = "http://opds-spec.org/facet";
    public const string ImageRel = "http://opds-spec.org/image";
    public const string ThumbnailRel = "http://opds-spec.org/image/thumbnail";
}

internal sealed class AtomEndpointMetadata
{
    public static readonly AtomEndpointMetadata Instance = new();
}
