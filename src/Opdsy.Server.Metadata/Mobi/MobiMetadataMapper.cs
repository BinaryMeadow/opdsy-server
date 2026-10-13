using System.Globalization;

namespace Opdsy.Server.Metadata.Mobi;

internal static class MobiMetadataMapper
{
    public static BookMetadata Map(MobiFile file) => new()
    {
        Title = file.Text(503) ?? file.FullName ?? BookFiles.Trim(file.PalmName.Replace('_', ' ')),
        Contributors = [.. file.Texts(100).SelectMany(a => BookFiles.SplitList(a, '&', ';')).Select(a => new BookContributor(a, ContributorRoles.Author))],
        Publisher = file.Text(101),
        Description = DescriptionSanitiser.Sanitise(file.Text(103)),
        Identifiers = [.. file.Texts(104).Select(i => new BookIdentifier(i, "isbn")), .. file.Texts(113).Select(i => new BookIdentifier(i, "asin"))],
        Subjects = [.. file.Texts(105).SelectMany(s => BookFiles.SplitList(s, ';')).Distinct(StringComparer.OrdinalIgnoreCase).Select(s => new BookSubject(s))],
        Published = Epub.EpubMetadataMapper.ParseDate(file.Text(106)),
        Language = file.Text(524) ?? Language(file.Locale),
        ReadingProgression = file.Text(527) switch
        {
            "rtl" => ReadingProgressions.RightToLeft,
            "ltr" => ReadingProgressions.LeftToRight,
            _ => null,
        },
    };

    internal static string? Language(int locale)
    {
        var lcid = locale & 0xFFFF;
        if (lcid == 0)
        {
            return null;
        }

        try
        {
            var culture = CultureInfo.GetCultureInfo(lcid);
            return string.IsNullOrEmpty(culture.Name) ? null : culture.Name;
        }
        catch (CultureNotFoundException)
        {
            return null;
        }
    }
}
