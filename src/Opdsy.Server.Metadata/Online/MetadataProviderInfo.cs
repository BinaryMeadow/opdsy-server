namespace Opdsy.Server.Metadata.Online;

[Flags]
public enum ProviderCapabilities
{
    None = 0,
    IsbnLookup = 1,
    AsinLookup = 2,
    TitleSearch = 4,
    Covers = 8,
    AuthorBiography = 16,
    AuthorPhoto = 32,
}

[Flags]
public enum MediaKinds
{
    None = 0,
    Book = 1,
    Comic = 2,
    Audiobook = 4,
    All = Book | Comic | Audiobook,
}

public static class MetadataProviderIds
{
    public const string OpenLibrary = "openlibrary";
    public const string GoogleBooks = "googlebooks";
    public const string ComicVine = "comicvine";
    public const string AppleBooks = "applebooks";
    public const string Audnexus = "audnexus";
    public const string Hardcover = "hardcover";

    public static IReadOnlyList<string> All { get; } = [OpenLibrary, GoogleBooks, ComicVine, AppleBooks, Audnexus, Hardcover];
}

public sealed record MetadataProviderInfo
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public required ProviderCapabilities Capabilities { get; init; }
    public required MediaKinds MediaKinds { get; init; }
    public bool RequiresApiKey { get; init; }
    public bool AcceptsApiKey { get; init; }
    public required IReadOnlyList<string> ApiHosts { get; init; }
    public required IReadOnlyList<string> ImageHosts { get; init; }
    public TimeSpan MinimumInterval { get; init; } = TimeSpan.FromSeconds(1);
    public required string Attribution { get; init; }
    public required Uri TermsUrl { get; init; }

    public bool Supports(ProviderCapabilities capability) => (Capabilities & capability) == capability;

    public bool Supports(MediaKinds kind) => (MediaKinds & kind) != 0;

    public bool IsApiHost(string host) => HostList.Matches(ApiHosts, host);

    public bool IsImageHost(string host) => HostList.Matches(ImageHosts, host) || IsApiHost(host);
}

public static class HostList
{
    public static bool Matches(IEnumerable<string> entries, string host)
    {
        ArgumentNullException.ThrowIfNull(entries);
        ArgumentNullException.ThrowIfNull(host);
        return entries.Any(entry => entry.StartsWith('.')
            ? host.EndsWith(entry, StringComparison.OrdinalIgnoreCase) && host.Length > entry.Length
            : string.Equals(entry, host, StringComparison.OrdinalIgnoreCase));
    }
}
