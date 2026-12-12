using System.Globalization;
using System.Text.RegularExpressions;
using Opdsy.Server.Data.Entities;
using Opdsy.Server.Opds.Audiobooks;
using Opdsy.Server.Opds.Http;
using Opdsy.Server.Opds.Models;

namespace Opdsy.Server.Opds.Feeds;

internal static partial class PublicationMapper
{
    public const string SchemaBook = "http://schema.org/Book";
    public const string SchemaAudiobook = "http://schema.org/Audiobook";

    private static readonly string[] ImageOrder = ["cover", "thumbnail-512", "thumbnail-256"];

    public static OpdsPublication Map(Publication publication, OpdsUrls urls)
    {
        ArgumentNullException.ThrowIfNull(publication);
        return new OpdsPublication
        {
            CatalogueId = publication.Id,
            Metadata = MapMetadata(publication, urls),
            Links = MapLinks(publication, urls),
            Images = MapImages(publication, urls),
        };
    }

    public static DateTimeOffset Modified(Publication publication) => HttpCaching.Truncate(publication.Modified);

    public static string? NormaliseLanguage(string? language)
    {
        if (string.IsNullOrWhiteSpace(language))
        {
            return null;
        }

        var candidate = language.Trim().Replace('_', '-');
        return Bcp47().IsMatch(candidate) ? candidate : null;
    }

    public static string LanguageTitle(string code)
    {
        var normalised = NormaliseLanguage(code);
        if (normalised is null)
        {
            return code;
        }

        try
        {
            var culture = CultureInfo.GetCultureInfo(normalised, predefinedOnly: true);
            return string.IsNullOrEmpty(culture.NativeName) ? code : culture.NativeName;
        }
        catch (CultureNotFoundException)
        {
            return code;
        }
    }

    private static PublicationMetadata MapMetadata(Publication publication, OpdsUrls urls)
    {
        var roles = publication.Contributors
            .Where(c => c.Contributor is not null)
            .OrderBy(c => c.Position).ThenBy(c => c.ContributorId)
            .ToLookup(c => c.Role, StringComparer.Ordinal);
        return new PublicationMetadata
        {
            Type = TypeOf(publication),
            Identifier = publication.Identifier,
            Title = publication.Title,
            SortAs = string.Equals(publication.SortTitle, publication.Title, StringComparison.Ordinal) ? null : publication.SortTitle,
            Subtitle = publication.Subtitle,
            Author = Contributors(roles, "author", urls),
            Translator = Contributors(roles, "translator", urls),
            Editor = Contributors(roles, "editor", urls),
            Artist = Contributors(roles, "artist", urls),
            Illustrator = Contributors(roles, "illustrator", urls),
            Letterer = Contributors(roles, "letterer", urls),
            Penciler = Contributors(roles, "penciler", urls),
            Colorist = Contributors(roles, "colorist", urls),
            Inker = Contributors(roles, "inker", urls),
            Narrator = Contributors(roles, "narrator", urls),
            Contributor = OtherContributors(roles, urls),
            Language = NormaliseLanguage(publication.Language),
            Publisher = publication.Publisher,
            Published = publication.Published,
            Modified = Modified(publication),
            Description = publication.Description,
            Subject = Subjects(publication, urls),
            BelongsTo = BelongsTo(publication, urls),
            ReadingProgression = publication.ReadingProgression,
            Duration = publication.Duration is > 0 ? publication.Duration : null,
            NumberOfPages = publication.NumberOfPages is > 0 ? publication.NumberOfPages : null,
            Accessibility = Accessibility(publication.Accessibility),
        };
    }

    private static readonly HashSet<string> NamedRoles = new(StringComparer.Ordinal)
    {
        "author", "translator", "editor", "artist", "illustrator", "letterer", "penciler", "colorist", "inker", "narrator",
    };

    private static List<ContributorObject>? Contributors(ILookup<string, PublicationContributor> roles, string role, OpdsUrls urls)
    {
        var list = roles[role].Select(c => Contributor(c, null, urls)).ToList();
        return list.Count == 0 ? null : list;
    }

    private static List<ContributorObject>? OtherContributors(ILookup<string, PublicationContributor> roles, OpdsUrls urls)
    {
        var list = roles
            .Where(g => !NamedRoles.Contains(g.Key))
            .SelectMany(g => g.Select(c => Contributor(c, string.Equals(g.Key, "contributor", StringComparison.Ordinal) ? null : g.Key, urls)))
            .ToList();
        return list.Count == 0 ? null : list;
    }

    private static ContributorObject Contributor(PublicationContributor entry, string? role, OpdsUrls urls) => new()
    {
        Name = entry.Contributor!.Name,
        SortAs = entry.Contributor.SortAs,
        Role = role,
        Links = [new OpdsLink { Href = urls.Contributor(entry.ContributorId), Type = OpdsMediaTypes.Feed }],
    };

    private static List<SubjectObject>? Subjects(Publication publication, OpdsUrls urls)
    {
        if (publication.Tags.Count == 0)
        {
            return null;
        }

        return [.. publication.Tags
            .OrderBy(t => t.Name, StringComparer.OrdinalIgnoreCase).ThenBy(t => t.Id)
            .Select(t => new SubjectObject
            {
                Name = t.Name,
                Code = t.Code,
                Scheme = Uri.TryCreate(t.Scheme, UriKind.Absolute, out _) ? t.Scheme : null,
                Links = [new OpdsLink { Href = urls.Tag(t.Id), Type = OpdsMediaTypes.Feed }],
            })];
    }

    private static BelongsTo? BelongsTo(Publication publication, OpdsUrls urls)
    {
        var series = publication.Series is { } value
            ? new List<CollectionObject>
            {
                new()
                {
                    Name = value.Name,
                    SortAs = value.SortAs,
                    Position = publication.SeriesPosition is { } position ? (double)position : null,
                    Links = [new OpdsLink { Href = urls.Series(value.Id), Type = OpdsMediaTypes.Feed }],
                },
            }
            : null;
        var collection = Curated(publication, urls) is { } curated ? [.. Groups(publication, "collection") ?? [], .. curated] : Groups(publication, "collection");
        var storyArc = Groups(publication, "storyArc");
        return series is null && collection is null && storyArc is null
            ? null
            : new BelongsTo { Series = series, Collection = collection, StoryArc = storyArc };
    }

    private static List<CollectionObject>? Curated(Publication publication, OpdsUrls urls) =>
        publication.CollectionItems.Count == 0
            ? null
            : [.. publication.CollectionItems
                .Where(i => i.Collection is not null)
                .OrderBy(i => i.Collection!.Name, StringComparer.OrdinalIgnoreCase).ThenBy(i => i.CollectionId)
                .Select(i => new CollectionObject
                {
                    Name = i.Collection!.Name,
                    Position = i.Position + 1,
                    Links = [new OpdsLink { Href = urls.Collection(i.CollectionId), Type = OpdsMediaTypes.Feed }],
                })];

    private static List<CollectionObject>? Groups(Publication publication, string kind)
    {
        var list = publication.Groups
            .Where(g => string.Equals(g.Kind, kind, StringComparison.Ordinal))
            .Select(g => new CollectionObject { Name = g.Name, Position = g.Position is { } position ? (double)position : null })
            .ToList();
        return list.Count == 0 ? null : list;
    }

    private static string TypeOf(Publication publication) =>
        publication.Files.Count > 0 && publication.Files.All(f => f.MediaType.StartsWith("audio/", StringComparison.OrdinalIgnoreCase)) ? SchemaAudiobook : SchemaBook;

    private static AccessibilityObject? Accessibility(PublicationAccessibility? value)
    {
        if (value is null)
        {
            return null;
        }

        var certification = value.CertifiedBy is null && value.Credential is null && value.Report is null
            ? null
            : new CertificationObject { CertifiedBy = value.CertifiedBy, Credential = value.Credential, Report = value.Report };
        return new AccessibilityObject
        {
            ConformsTo = NullIfEmpty(value.ConformsTo),
            AccessMode = NullIfEmpty(value.AccessModes),
            AccessModeSufficient = value.AccessModesSufficient.Count == 0
                ? null
                : [.. value.AccessModesSufficient.Select(s => (IReadOnlyList<string>)s.Split(',', StringSplitOptions.RemoveEmptyEntries))],
            Feature = NullIfEmpty(value.Features),
            Hazard = NullIfEmpty(value.Hazards),
            Certification = certification,
            Summary = value.Summary,
        };
    }

    private static List<string>? NullIfEmpty(List<string> values) => values.Count == 0 ? null : values;

    private static List<OpdsLink> MapLinks(Publication publication, OpdsUrls urls)
    {
        var links = new List<OpdsLink>
        {
            new() { Href = urls.Publication(publication.Id), Rel = "self", Type = OpdsMediaTypes.Publication },
        };
        links.AddRange(publication.Files.OrderBy(f => f.Position).ThenBy(f => f.Id).Select(f => Acquisition(publication.Id, f, urls)));
        if (publication.Files.Any(f => OpdsMediaTypes.IsComic(f.MediaType) && !f.IsMissing && f.Library is not { IsOffline: true }))
        {
            links.Add(new OpdsLink { Href = urls.Divina(publication.Id), Rel = "alternate", Type = OpdsMediaTypes.Divina });
            links.Add(new OpdsLink { Href = urls.DivinaSample(publication.Id), Rel = OpdsMediaTypes.Sample, Type = OpdsMediaTypes.Divina });
        }

        AddAudiobookLinks(links, publication, urls);
        links.Add(ProgressionLink(publication.Id, urls));
        return links;
    }

    private static OpdsLink ProgressionLink(int publicationId, OpdsUrls urls) => new()
    {
        Href = urls.Progression(publicationId),
        Rel = OpdsMediaTypes.ProgressionRel,
        Type = OpdsMediaTypes.Progression,
        Properties = new LinkProperties
        {
            Authenticate = new AuthenticateObject { Href = urls.AuthenticationDocument(), Type = OpdsUrls.AuthenticationDocumentMediaType },
        },
    };

    private static void AddAudiobookLinks(List<OpdsLink> links, Publication publication, OpdsUrls urls)
    {
        var tracks = AudiobookManifests.Tracks(publication.Files);
        if (tracks.Count == 0)
        {
            return;
        }

        links.Add(new OpdsLink { Href = urls.Audiobook(publication.Id), Rel = "alternate", Type = OpdsMediaTypes.Audiobook });
        if (AudiobookManifests.HasSample(tracks))
        {
            links.Add(new OpdsLink { Href = urls.AudiobookSample(publication.Id), Rel = OpdsMediaTypes.Sample, Type = OpdsMediaTypes.Audiobook });
        }

        if (!AudiobookManifests.CanPackage(tracks))
        {
            return;
        }

        links.Add(new OpdsLink
        {
            Href = urls.AudiobookPackage(publication.Id),
            Rel = OpdsMediaTypes.OpenAccess,
            Type = OpdsMediaTypes.AudiobookPackage,
            Properties = new LinkProperties
            {
                Availability = new Availability { State = "available" },
                IndirectAcquisition = [.. tracks.Select(t => t.File.MediaType).Distinct(StringComparer.OrdinalIgnoreCase).Select(t => new IndirectAcquisition { Type = t })],
            },
        });
    }

    private static OpdsLink Acquisition(int publicationId, LibraryFile file, OpdsUrls urls)
    {
        var unavailable = file.IsMissing || file.Library is { IsOffline: true };
        return new OpdsLink
        {
            Href = urls.File(publicationId, file.Id),
            Rel = OpdsMediaTypes.OpenAccess,
            Type = file.MediaType,
            Size = file.Length > 0 ? file.Length : null,
            Properties = new LinkProperties
            {
                Availability = unavailable
                    ? new Availability { State = "unavailable", Since = file.MissingSince is { } since ? HttpCaching.Truncate(since) : null }
                    : new Availability { State = "available" },
            },
        };
    }

    private static List<OpdsLink>? MapImages(Publication publication, OpdsUrls urls)
    {
        var images = publication.Images
            .Where(i => i.Width > 0 && i.Height > 0 && Array.IndexOf(ImageOrder, i.Rel) >= 0)
            .OrderBy(i => Array.IndexOf(ImageOrder, i.Rel))
            .Select(i => new OpdsLink { Href = urls.Image(publication.Id, i.Rel, publication.Modified), Type = i.MediaType, Width = i.Width, Height = i.Height })
            .ToList();
        return images.Count == 0 ? null : images;
    }

    [GeneratedRegex(@"^((en-GB-oed|i-ami|i-bnn|i-default|i-enochian|i-hak|i-klingon|i-lux|i-mingo|i-navajo|i-pwn|i-tao|i-tay|i-tsu|sgn-BE-FR|sgn-BE-NL|sgn-CH-DE)|(art-lojban|cel-gaulish|no-bok|no-nyn|zh-guoyu|zh-hakka|zh-min|zh-min-nan|zh-xiang))$|^(([A-Za-z]{2,3}(-([A-Za-z]{3}(-[A-Za-z]{3}){0,2}))?)|[A-Za-z]{4}|[A-Za-z]{5,8})(-([A-Za-z]{4}))?(-([A-Za-z]{2}|[0-9]{3}))?(-([A-Za-z0-9]{5,8}|[0-9][A-Za-z0-9]{3}))*(-([0-9A-WY-Za-wy-z](-[A-Za-z0-9]{2,8})+))*(-(x(-[A-Za-z0-9]{1,8})+))?$|^(x(-[A-Za-z0-9]{1,8})+)$", RegexOptions.CultureInvariant, 1000)]
    private static partial Regex Bcp47();
}
