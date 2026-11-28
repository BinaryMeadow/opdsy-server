using Microsoft.EntityFrameworkCore;
using Opdsy.Server.Data;
using Opdsy.Server.Data.Entities;
using Opdsy.Server.Metadata;

namespace Opdsy.Server.Library.Publications;

public static class PublicationMetadataApplier
{
    public const string UntitledTitle = "Untitled";

    public static async Task ApplyAsync(OpdsyDbContext db, Publication publication, BookMetadata metadata, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(publication);
        ArgumentNullException.ThrowIfNull(metadata);

        publication.Title = Limit(metadata.Title) ?? UntitledTitle;
        publication.SortTitle = Limit(metadata.SortTitle) ?? publication.Title;
        publication.Subtitle = Limit(metadata.Subtitle);
        publication.Description = DescriptionSanitiser.Sanitise(metadata.Description);
        publication.Language = Limit(metadata.Language);
        publication.Publisher = Limit(metadata.Publisher);
        publication.Published = metadata.Published;
        publication.SeriesPosition = metadata.Series?.Position;
        publication.Series = metadata.Series is null ? null : await SeriesAsync(db, metadata.Series.Name.Trim(), cancellationToken);
        publication.SeriesId = publication.Series?.Id;
        publication.NumberOfPages = metadata.NumberOfPages is > 0 ? metadata.NumberOfPages : null;
        publication.WordCount = metadata.WordCount is > 0 ? metadata.WordCount : null;
        publication.Duration = metadata.Duration is > 0 and < double.MaxValue ? metadata.Duration : null;
        publication.ReadingProgression = metadata.ReadingProgression is ReadingProgressions.LeftToRight or ReadingProgressions.RightToLeft ? metadata.ReadingProgression : null;
        publication.Accessibility = Accessibility(metadata.Accessibility);
        ApplyRating(publication, metadata.Rating);
        publication.Groups = [.. metadata.Collections.Select(c => (Name: Limit(c.Name), c.Kind, c.Position)).Where(c => c.Name is not null).Take(20).Select(c => new PublicationGroup { Name = c.Name!, Kind = c.Kind, Position = c.Position })];

        if (db.Entry(publication).State != EntityState.Added)
        {
            await db.Entry(publication).Collection(p => p.Contributors).LoadAsync(cancellationToken);
            await db.Entry(publication).Collection(p => p.Tags).LoadAsync(cancellationToken);
        }

        await ApplyContributorsAsync(db, publication, metadata.Contributors, cancellationToken);
        await ApplyTagsAsync(db, publication, metadata.Subjects, cancellationToken);
    }

    private static void ApplyRating(Publication publication, BookRating? value)
    {
        var rating = value is null ? null : BookRating.Create(value.Value, value.Count, value.Source);
        publication.Rating = rating?.Value;
        publication.RatingCount = rating?.Count;
        publication.RatingSource = rating?.Source;
    }

    private static async Task ApplyContributorsAsync(OpdsyDbContext db, Publication publication, IReadOnlyList<BookContributor> contributors, CancellationToken cancellationToken)
    {
        var desired = contributors
            .SelectMany(c => ContributorNames.Split(c.Name).Select(n => c with { Name = Limit(n) ?? "", SortAs = n == c.Name.Trim() ? c.SortAs : null }))
            .Where(c => c.Name.Length > 0)
            .DistinctBy(c => (ContributorNames.Key(c.Name), c.Role))
            .ToList();

        var links = new List<(Contributor Contributor, string Role, int Position)>();
        for (var i = 0; i < desired.Count; i++)
        {
            links.Add((await ContributorAsync(db, desired[i], cancellationToken), desired[i].Role, i));
        }

        foreach (var stale in publication.Contributors.Where(l => !links.Any(d => Same(l, d.Contributor, d.Role))).ToList())
        {
            publication.Contributors.Remove(stale);
            db.PublicationContributors.Remove(stale);
        }

        foreach (var (contributor, role, position) in links)
        {
            var link = publication.Contributors.FirstOrDefault(l => Same(l, contributor, role));
            if (link is null)
            {
                publication.Contributors.Add(new PublicationContributor { Contributor = contributor, Role = role, Position = position });
            }
            else
            {
                link.Position = position;
            }
        }
    }

    private static bool Same(PublicationContributor link, Contributor contributor, string role) =>
        link.Role == role && (ReferenceEquals(link.Contributor, contributor) || (contributor.Id != 0 && link.ContributorId == contributor.Id));

    private static async Task ApplyTagsAsync(OpdsyDbContext db, Publication publication, IReadOnlyList<BookSubject> subjects, CancellationToken cancellationToken)
    {
        var desired = new List<Tag>();
        foreach (var subject in subjects.Where(s => Limit(s.Name) is not null).DistinctBy(s => (s.Name.Trim(), s.Scheme)))
        {
            var tag = await TagAsync(db, Limit(subject.Name)!, Limit(subject.Scheme), cancellationToken);
            tag.Code ??= Limit(subject.Code);
            desired.Add(tag);
        }

        foreach (var stale in publication.Tags.Where(t => !desired.Contains(t)).ToList())
        {
            publication.Tags.Remove(stale);
        }

        foreach (var tag in desired.Where(t => !publication.Tags.Contains(t)))
        {
            publication.Tags.Add(tag);
        }
    }

    private static async Task<Contributor> ContributorAsync(OpdsyDbContext db, BookContributor value, CancellationToken cancellationToken)
    {
        var contributor = await SimilarContributorAsync(db, value.Name, cancellationToken)
            ?? db.Contributors.Local.FirstOrDefault(c => c.Name == value.Name)
            ?? await db.Contributors.FirstOrDefaultAsync(c => c.Name == value.Name, cancellationToken);
        if (contributor is null)
        {
            contributor = new Contributor { Name = value.Name };
            db.Contributors.Add(contributor);
        }

        contributor.SortAs ??= Limit(value.SortAs);
        return contributor;
    }

    public static async Task<Contributor?> ExistingContributorAsync(OpdsyDbContext db, string name, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(db);
        return await SimilarContributorAsync(db, name, cancellationToken)
            ?? await db.Contributors.FirstOrDefaultAsync(c => c.Name == name, cancellationToken);
    }

    private static async Task<Contributor?> SimilarContributorAsync(OpdsyDbContext db, string name, CancellationToken cancellationToken)
    {
        var key = ContributorNames.Key(name);
        var surname = ContributorNames.Surname(name);
        if (key.Length == 0 || surname is null)
        {
            return null;
        }

        var pattern = "%" + surname.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("%", "\\%", StringComparison.Ordinal).Replace("_", "\\_", StringComparison.Ordinal) + "%";
        var candidates = await db.Contributors.Where(c => EF.Functions.Like(c.Name, pattern, "\\")).OrderBy(c => c.Id).Take(500).ToListAsync(cancellationToken);
        return candidates.Find(c => ContributorNames.Key(c.Name) == key)
            ?? db.Contributors.Local.Where(c => c.Id == 0).FirstOrDefault(c => ContributorNames.Key(c.Name) == key);
    }

    private static async Task<Series> SeriesAsync(OpdsyDbContext db, string name, CancellationToken cancellationToken)
    {
        var series = db.Series.Local.FirstOrDefault(s => s.Name == name)
            ?? await db.Series.FirstOrDefaultAsync(s => s.Name == name, cancellationToken);
        if (series is null)
        {
            series = new Series { Name = name };
            db.Series.Add(series);
        }

        return series;
    }

    private static async Task<Tag> TagAsync(OpdsyDbContext db, string name, string? scheme, CancellationToken cancellationToken)
    {
        var tag = db.Tags.Local.FirstOrDefault(t => t.Name == name && t.Scheme == scheme)
            ?? await db.Tags.FirstOrDefaultAsync(t => t.Name == name && t.Scheme == scheme, cancellationToken);
        if (tag is null)
        {
            tag = new Tag { Name = name, Scheme = scheme };
            db.Tags.Add(tag);
        }

        return tag;
    }

    private static PublicationAccessibility? Accessibility(BookAccessibility? value) =>
        value is null || value.IsEmpty
            ? null
            : new PublicationAccessibility
            {
                ConformsTo = Strings(value.ConformsTo),
                AccessModes = Strings(value.AccessModes),
                AccessModesSufficient = Strings(value.AccessModesSufficient.Select(s => string.Join(',', s))),
                Features = Strings(value.Features),
                Hazards = Strings(value.Hazards),
                Summary = Limit(value.Summary),
                CertifiedBy = Limit(value.CertifiedBy),
                Credential = Limit(value.Credential),
                Report = Limit(value.Report),
            };

    private static List<string> Strings(IEnumerable<string> values) =>
        [.. values.Select(Limit).OfType<string>().Distinct(StringComparer.Ordinal).Take(50)];

    private static string? Limit(string? value)
    {
        var trimmed = value?.Trim();
        return string.IsNullOrEmpty(trimmed) ? null : trimmed.Length > 1000 ? trimmed[..1000] : trimmed;
    }
}
