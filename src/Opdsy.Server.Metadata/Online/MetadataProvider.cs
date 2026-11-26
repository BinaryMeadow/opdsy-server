using System.Globalization;
using System.Text.Json;
using Opdsy.Server.Metadata.Online.Providers;

namespace Opdsy.Server.Metadata.Online;

public sealed record ProviderContext(MetadataHttpClient Http, EgressPolicy Policy, string? ApiKey = null);

public interface IMetadataProvider
{
    MetadataProviderInfo Info { get; }

    Task<IReadOnlyList<MetadataCandidate>> SearchAsync(MetadataQuery query, ProviderContext context, CancellationToken cancellationToken);

    Task TestAsync(ProviderContext context, CancellationToken cancellationToken);
}

public interface IAuthorMetadataProvider
{
    MetadataProviderInfo Info { get; }

    Task<AuthorCandidate?> FindAuthorAsync(string name, ProviderContext context, CancellationToken cancellationToken);
}

public sealed class MetadataProviderRegistry
{
    private readonly Dictionary<string, IMetadataProvider> providers;

    public MetadataProviderRegistry(IEnumerable<IMetadataProvider> providers)
    {
        ArgumentNullException.ThrowIfNull(providers);
        this.providers = providers.ToDictionary(p => p.Info.Id, StringComparer.Ordinal);
    }

    public static MetadataProviderRegistry CreateDefault() => new(
    [
        new OpenLibraryProvider(),
        new GoogleBooksProvider(),
        new ComicVineProvider(),
        new AppleBooksProvider(),
        new AudnexusProvider(),
        new HardcoverProvider(),
    ]);

    public IReadOnlyList<IMetadataProvider> All => [.. MetadataProviderIds.All.Where(providers.ContainsKey).Select(id => providers[id])];

    public IMetadataProvider? Find(string? id) => id is not null && providers.TryGetValue(id, out var provider) ? provider : null;

    public IReadOnlyList<IAuthorMetadataProvider> AuthorProviders => [.. All.OfType<IAuthorMetadataProvider>()];
}

internal static class Json
{
    public static string? Str(this JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value) ? AsString(value) : null;

    public static string? AsString(this JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.String => Clean(value.GetString()),
        JsonValueKind.Number => value.GetRawText(),
        _ => null,
    };

    public static JsonElement? Obj(this JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Object ? value : null;

    public static IEnumerable<JsonElement> Arr(this JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Array
            ? value.EnumerateArray()
            : [];

    public static IReadOnlyList<string> Strings(this JsonElement element, string name, int max = 20) =>
        [.. element.Arr(name).Select(v => v.AsString()).OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase).Take(max)];

    public static string? FirstString(this JsonElement element, string name) =>
        element.Arr(name).Select(v => v.AsString()).FirstOrDefault(v => v is not null);

    public static int? Int(this JsonElement element, string name)
    {
        if (element.ValueKind != JsonValueKind.Object || !element.TryGetProperty(name, out var value))
        {
            return null;
        }

        if (value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var number))
        {
            return number;
        }

        return value.ValueKind == JsonValueKind.String && int.TryParse(value.GetString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed) ? parsed : null;
    }

    public static double? Double(this JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetDouble(out var number) ? number : null;

    public static BookRating? Rating(this JsonElement element, string value, string count, string source) =>
        BookRating.Create(element.Double(value), element.Int(count) ?? (int?)element.Double(count), source);

    public static decimal? Decimal(string? value) =>
        decimal.TryParse(value, NumberStyles.Number, CultureInfo.InvariantCulture, out var parsed) && parsed is >= 0 and < 100000 ? parsed / 1.0000000000000000000000000000m : null;

    public static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}

public static class ProviderValues
{
    private static readonly string[] DateFormats =
    [
        "yyyy-MM-dd", "yyyy-MM", "yyyy", "MMMM d, yyyy", "MMM d, yyyy", "d MMMM yyyy", "d MMM yyyy", "MMMM yyyy", "MMM yyyy", "MMMM, yyyy",
    ];

    private static readonly Dictionary<string, string> MarcLanguages = new(StringComparer.OrdinalIgnoreCase)
    {
        ["eng"] = "en",
        ["fre"] = "fr",
        ["fra"] = "fr",
        ["ger"] = "de",
        ["deu"] = "de",
        ["spa"] = "es",
        ["ita"] = "it",
        ["por"] = "pt",
        ["dut"] = "nl",
        ["nld"] = "nl",
        ["rus"] = "ru",
        ["jpn"] = "ja",
        ["chi"] = "zh",
        ["zho"] = "zh",
        ["ara"] = "ar",
        ["pol"] = "pl",
        ["swe"] = "sv",
        ["dan"] = "da",
        ["nor"] = "no",
        ["fin"] = "fi",
        ["tur"] = "tr",
        ["kor"] = "ko",
        ["heb"] = "he",
        ["gre"] = "el",
        ["ell"] = "el",
        ["cze"] = "cs",
        ["ces"] = "cs",
        ["hun"] = "hu",
        ["urd"] = "ur",
        ["hin"] = "hi",
        ["per"] = "fa",
        ["fas"] = "fa",
        ["ukr"] = "uk",
        ["wel"] = "cy",
        ["cym"] = "cy",
    };

    public static DateOnly? ParseDate(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var text = value.Trim();
        if (DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var stamp) && text.Contains('T', StringComparison.Ordinal))
        {
            return Sane(DateOnly.FromDateTime(stamp.UtcDateTime));
        }

        return DateTime.TryParseExact(text, DateFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
            ? Sane(DateOnly.FromDateTime(date))
            : null;
    }

    public static DateOnly? FromYear(int? year) => year is >= 1000 and <= 2999 ? new DateOnly(year.Value, 1, 1) : null;

    public static string? Language(string? code)
    {
        var value = Json.Clean(code);
        if (value is null)
        {
            return null;
        }

        if (MarcLanguages.TryGetValue(value, out var mapped))
        {
            return mapped;
        }

        return value.Length is >= 2 and <= 8 && value.All(c => char.IsAsciiLetter(c) || c == '-') ? value : null;
    }

    public static Uri? SafeImage(string? url, MetadataProviderInfo provider)
    {
        ArgumentNullException.ThrowIfNull(provider);
        var value = Json.Clean(url);
        if (value is null)
        {
            return null;
        }

        if (value.StartsWith("http://", StringComparison.OrdinalIgnoreCase))
        {
            value = "https://" + value[7..];
        }

        return Uri.TryCreate(value, UriKind.Absolute, out var uri) && EgressPolicy.IsSafeUri(uri) && provider.IsImageHost(uri.Host) ? uri : null;
    }

    public static Uri? SafeLink(string? url)
    {
        var value = Json.Clean(url);
        return value is not null && Uri.TryCreate(value, UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp) ? uri : null;
    }

    public static string Escape(string value) => Uri.EscapeDataString(value);

    private static DateOnly? Sane(DateOnly date) => date.Year is >= 1000 and <= 2999 ? date : null;
}
