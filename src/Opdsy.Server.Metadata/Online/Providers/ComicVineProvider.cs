using System.Text.Json;

namespace Opdsy.Server.Metadata.Online.Providers;

public sealed class ComicVineProvider : IMetadataProvider
{
    private const string Api = "https://comicvine.gamespot.com/api";
    private const string IssueFields = "id,name,issue_number,volume,cover_date,store_date,description,image,site_detail_url";

    public MetadataProviderInfo Info { get; } = new()
    {
        Id = MetadataProviderIds.ComicVine,
        Name = "ComicVine",
        Capabilities = ProviderCapabilities.TitleSearch | ProviderCapabilities.Covers,
        MediaKinds = MediaKinds.Comic,
        RequiresApiKey = true,
        AcceptsApiKey = true,
        ApiHosts = ["comicvine.gamespot.com"],
        ImageHosts = ["comicvine.gamespot.com"],
        MinimumInterval = TimeSpan.FromSeconds(1),
        Attribution = "Metadata from ComicVine (comicvine.gamespot.com). Non-commercial use only.",
        TermsUrl = new Uri("https://comicvine.gamespot.com/api/"),
    };

    public async Task<IReadOnlyList<MetadataCandidate>> SearchAsync(MetadataQuery query, ProviderContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        ArgumentNullException.ThrowIfNull(context);
        RequireKey(context);
        var series = Json.Clean(query.Series) ?? (string.IsNullOrWhiteSpace(query.FreeText) ? null : query.FreeText);
        var issues = new List<MetadataCandidate>();
        if (series is not null && query.SeriesPosition is { } number)
        {
            using var volumes = await GetAsync($"search/?resources=volume&query={ProviderValues.Escape(series)}&limit=3&field_list=id,name,start_year,publisher", context, cancellationToken);
            var found = volumes is null ? [] : Results(volumes.RootElement).Take(3).Select(v => (Id: v.Int("id"), Publisher: v.Obj("publisher")?.Str("name"))).Where(v => v.Id is not null).ToList();
            foreach (var volume in found)
            {
                using var list = await GetAsync($"issues/?filter=volume:{volume.Id},issue_number:{Number(number)}&limit=2&field_list={IssueFields}", context, cancellationToken);
                if (list is not null)
                {
                    issues.AddRange(Results(list.RootElement).Select(i => Parse(i, volume.Publisher)).OfType<MetadataCandidate>());
                }
            }
        }

        if (issues.Count == 0 && query.HasSearchTerms)
        {
            using var search = await GetAsync($"search/?resources=issue&query={ProviderValues.Escape(query.SearchText)}&limit=5&field_list={IssueFields}", context, cancellationToken);
            if (search is not null)
            {
                issues.AddRange(Results(search.RootElement).Take(5).Select(i => Parse(i, null)).OfType<MetadataCandidate>());
            }
        }

        for (var i = 0; i < Math.Min(2, issues.Count); i++)
        {
            issues[i] = await WithCreditsAsync(issues[i], context, cancellationToken);
        }

        return issues;
    }

    public async Task TestAsync(ProviderContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        RequireKey(context);
        using var document = await GetAsync("search/?resources=volume&query=batman&limit=1&field_list=id", context, cancellationToken);
    }

    private async Task<MetadataCandidate> WithCreditsAsync(MetadataCandidate candidate, ProviderContext context, CancellationToken cancellationToken)
    {
        using var detail = await GetAsync($"issue/4000-{candidate.CandidateId}/?field_list=person_credits", context, cancellationToken);
        if (detail is null || detail.RootElement.Obj("results") is not { } issue)
        {
            return candidate;
        }

        var writers = issue.Arr("person_credits")
            .Where(p => p.Str("role")?.Contains("writer", StringComparison.OrdinalIgnoreCase) ?? false)
            .Select(p => p.Str("name")).OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase).Take(5).ToList();
        return writers.Count == 0 ? candidate : candidate with { Authors = writers };
    }

    private async Task<JsonDocument?> GetAsync(string pathAndQuery, ProviderContext context, CancellationToken cancellationToken)
    {
        var separator = pathAndQuery.Contains('?', StringComparison.Ordinal) ? "&" : "?";
        var keyless = $"{Api}/{pathAndQuery}{separator}format=json";
        var url = $"{keyless}&api_key={ProviderValues.Escape(context.ApiKey!)}";
        var document = await context.Http.GetJsonAsync(Info, new MetadataRequest(new Uri(url), keyless) { IsCacheable = r => r.Int("status_code") is 1 or 101 }, context.Policy, cancellationToken);
        if (document is null)
        {
            return null;
        }

        var status = document.RootElement.Int("status_code");
        if (status is 1 or null)
        {
            return document;
        }

        document.Dispose();
        if (status == 101)
        {
            return null;
        }

        throw new OnlineMetadataException(Info.Id, status == 100 ? MetadataFailure.Unauthorised : status == 107 ? MetadataFailure.RateLimited : MetadataFailure.InvalidResponse, $"ComicVine rejected the request (status {status}).");
    }

    private MetadataCandidate? Parse(JsonElement issue, string? publisher)
    {
        var id = issue.Int("id");
        var volume = issue.Obj("volume");
        var volumeName = volume?.Str("name");
        var number = Json.Decimal(issue.Str("issue_number"));
        var name = issue.Str("name");
        var title = name ?? (volumeName is null ? null : number is null ? volumeName : $"{volumeName} #{Number(number.Value)}");
        if (id is null || title is null)
        {
            return null;
        }

        var image = issue.Obj("image");
        return new MetadataCandidate
        {
            Provider = Info.Id,
            CandidateId = id.Value.ToString(System.Globalization.CultureInfo.InvariantCulture),
            Title = title,
            Description = DescriptionSanitiser.Sanitise(issue.Str("description")),
            Publisher = publisher,
            Published = ProviderValues.ParseDate(issue.Str("cover_date") ?? issue.Str("store_date")),
            Series = volumeName,
            SeriesPosition = number,
            CoverUrl = image is { } img ? ProviderValues.SafeImage(img.Str("original_url") ?? img.Str("super_url") ?? img.Str("medium_url"), Info) : null,
            SourceUrl = ProviderValues.SafeLink(issue.Str("site_detail_url")),
            MediaKind = MediaKinds.Comic,
        };
    }

    private static IEnumerable<JsonElement> Results(JsonElement root) => root.Arr("results");

    private static string Number(decimal value) => value.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);

    private void RequireKey(ProviderContext context)
    {
        if (string.IsNullOrWhiteSpace(context.ApiKey))
        {
            throw new OnlineMetadataException(Info.Id, MetadataFailure.MissingApiKey, "ComicVine needs an API key.");
        }
    }
}
