using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Net.Http.Headers;
using Opdsy.Server.Data.Entities;
using Opdsy.Server.Opds.Models;
using Opdsy.Server.Opds.Packaging;

namespace Opdsy.Server.Opds.Audiobooks;

internal sealed record AudiobookPackage(ZipLayout Layout, EntityTagHeaderValue Tag, string FileName);

internal static class AudiobookPackager
{
    public const string ManifestName = "manifest.json";
    public const string AudioFolder = "audio/";

    public static string EntryName(AudiobookTrack track, int count)
    {
        var width = Math.Max(3, count.ToString(CultureInfo.InvariantCulture).Length);
        return (track.Index + 1).ToString(CultureInfo.InvariantCulture).PadLeft(width, '0') + "-" + Sanitise(Path.GetFileName(track.File.RelativePath), "track");
    }

    public static string EntryHref(string entryName) => AudioFolder + Uri.EscapeDataString(entryName);

    public static AudiobookPackage Build(
        Publication publication,
        IReadOnlyList<AudiobookTrack> tracks,
        IReadOnlyList<AudiobookChapter> chapters,
        IReadOnlyDictionary<int, string> paths,
        IReadOnlyDictionary<int, uint> checksums,
        ZipLimits limits)
    {
        var names = tracks.Select(t => EntryName(t, tracks.Count)).ToList();
        var manifest = AudiobookManifests.Build(publication, tracks, new AudiobookContent(t => EntryHref(names[t.Index]), t => t.Duration, chapters, null));
        var manifestBytes = OpdsJsonContext.Serialise(manifest);
        var modified = AudiobookManifests.Modified(publication, tracks);
        var entries = new List<ZipEntrySource>(tracks.Count + 1)
        {
            new(ManifestName, Packaging.Crc.Compute(manifestBytes), modified, new MemorySegment(manifestBytes)),
        };
        entries.AddRange(tracks.Select(t => new ZipEntrySource(
            AudioFolder + names[t.Index],
            checksums.TryGetValue(t.File.Id, out var crc) ? crc : 0,
            t.File.LastModified,
            new FileSegment(paths[t.File.Id], 0, t.File.Length))));
        var layout = ZipPackageWriter.Build(entries, limits);
        return new AudiobookPackage(layout, Tag(manifestBytes, tracks), Sanitise(publication.Title, "audiobook") + ".audiobook");
    }

    internal static EntityTagHeaderValue Tag(byte[] manifest, IReadOnlyList<AudiobookTrack> tracks)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        hash.AppendData(manifest);
        foreach (var track in tracks)
        {
            var file = track.File;
            hash.AppendData(Encoding.UTF8.GetBytes(string.Join(
                '|',
                file.Id.ToString(CultureInfo.InvariantCulture),
                file.Length.ToString(CultureInfo.InvariantCulture),
                file.ContentHash ?? string.Empty,
                file.LastModified.UtcTicks.ToString(CultureInfo.InvariantCulture))));
        }

        return new EntityTagHeaderValue("\"" + WebEncoders.Base64UrlEncode(hash.GetHashAndReset())[..22] + "-package\"");
    }

    internal static string Sanitise(string value, string fallback)
    {
        var builder = new StringBuilder(value.Length);
        foreach (var c in value.Trim())
        {
            builder.Append(char.IsLetterOrDigit(c) || c is ' ' or '-' or '_' or '.' or '(' or ')' ? c : '_');
        }

        var result = builder.ToString().Trim(' ', '.');
        if (result.Length > 120)
        {
            result = result[..120].TrimEnd(' ', '.');
        }

        return result.Length == 0 ? fallback : result;
    }
}
