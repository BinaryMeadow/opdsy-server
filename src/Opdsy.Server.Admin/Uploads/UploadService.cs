using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.Net.Http.Headers;
using Opdsy.Server.Auth;
using Opdsy.Server.Auth.Audit;
using Opdsy.Server.Auth.Users;
using Opdsy.Server.Library.Organisation;
using Opdsy.Server.Library.Organisation.Import;
using Opdsy.Server.Library.Scanning;

namespace Opdsy.Server.Admin.Uploads;

public sealed partial class UploadService(
    ImportService imports,
    BookExtractor extractor,
    IOptions<UploadOptions> options,
    IAuditLog audit,
    TimeProvider time,
    ILogger<UploadService> logger)
{
    private const int MaxDuplicateSuffix = 1000;
    private const string StagingPrefix = ".opdsy-upload-";

    public async Task<OrganisationResult<UploadResult>> UploadAsync(int libraryId, HttpRequest request, AuditActor actor, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(actor);
        var target = imports.StagingDirectory(libraryId);
        if (target.Error is { } error)
        {
            return new OrganisationResult<UploadResult>(null, error);
        }

        if (Boundary(request) is not { } boundary)
        {
            return new OrganisationResult<UploadResult>(null, OrganisationError.Invalid("Send the files as multipart/form-data."));
        }

        var folder = "upload-" + time.GetUtcNow().ToString("yyyyMMddHHmmss", System.Globalization.CultureInfo.InvariantCulture) + "-" + Guid.NewGuid().ToString("N")[..8];
        var directory = Path.Combine(target.Value!, folder);
        Directory.CreateDirectory(directory);
        try
        {
            var files = await ReceiveAsync(libraryId, new MultipartReader(boundary, request.Body), directory, actor, cancellationToken);
            if (files.Count == 0)
            {
                return new OrganisationResult<UploadResult>(null, OrganisationError.Invalid("The request contains no files."));
            }

            return new OrganisationResult<UploadResult>(await ImportAsync(libraryId, directory, files, actor, cancellationToken), null);
        }
        finally
        {
            Remove(directory);
            RemoveIfEmpty(target.Value!);
        }
    }

    private async Task<List<UploadFileResult>> ReceiveAsync(int libraryId, MultipartReader reader, string directory, AuditActor actor, CancellationToken cancellationToken)
    {
        var results = new List<UploadFileResult>();
        var claimed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        while (await reader.ReadNextSectionAsync(cancellationToken) is { } section)
        {
            if (!ContentDispositionHeaderValue.TryParse(section.ContentDisposition, out var disposition) || !disposition.IsFileDisposition())
            {
                continue;
            }

            var original = HeaderUtilities.RemoveQuotes(disposition.FileNameStar.HasValue ? disposition.FileNameStar : disposition.FileName).Value ?? "";
            var result = results.Count >= options.Value.MaxFiles
                ? new UploadFileResult(original, UploadFileState.Rejected, null, null, $"At most {options.Value.MaxFiles} files can be uploaded at once.")
                : await StoreAsync(libraryId, section.Body, original, directory, claimed, cancellationToken);
            results.Add(result);
            await AuditAsync(result, actor, cancellationToken);
        }

        return results;
    }

    private async Task<UploadFileResult> StoreAsync(int libraryId, Stream body, string original, string directory, HashSet<string> claimed, CancellationToken cancellationToken)
    {
        var name = SafeName(original);
        if (name is null || !extractor.IsSupported(name))
        {
            await body.CopyToAsync(Stream.Null, cancellationToken);
            return Rejected(original, "The file type is not supported.");
        }

        if (!imports.Accepts(libraryId, name))
        {
            await body.CopyToAsync(Stream.Null, cancellationToken);
            return Rejected(original, $"This library does not hold {Path.GetExtension(name).TrimStart('.').ToUpperInvariant()} files.");
        }

        var staging = Path.Combine(directory, StagingPrefix + Guid.NewGuid().ToString("N") + Path.GetExtension(name));
        try
        {
            if (await CopyAsync(body, staging, cancellationToken) is { } tooLarge)
            {
                return Rejected(original, tooLarge);
            }

            if (await ValidateAsync(staging, name, cancellationToken) is { } invalid)
            {
                return Rejected(original, invalid);
            }

            var stored = Claim(directory, name, claimed);
            if (stored is null)
            {
                return Rejected(original, "No free file name was found.");
            }

            File.Move(staging, Path.Combine(directory, stored), overwrite: false);
            return new UploadFileResult(original, UploadFileState.Accepted, stored, null, null);
        }
        finally
        {
            File.Delete(staging);
        }
    }

    private async Task<string?> CopyAsync(Stream body, string staging, CancellationToken cancellationToken)
    {
        var limit = options.Value.MaxFileBytes;
        var buffer = new byte[81_920];
        long total = 0;
        await using var output = new FileStream(staging, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1, FileOptions.Asynchronous);
        int read;
        while ((read = await body.ReadAsync(buffer, cancellationToken)) > 0)
        {
            total += read;
            if (total > limit)
            {
                await body.CopyToAsync(Stream.Null, cancellationToken);
                return $"The file is larger than {options.Value.MaxFileMegabytes} MB.";
            }

            await output.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
        }

        return total == 0 ? "The file is empty." : null;
    }

    private async Task<string?> ValidateAsync(string staging, string name, CancellationToken cancellationToken)
    {
        var header = new byte[ContentSniffer.HeaderLength];
        int length;
        await using (var input = File.OpenRead(staging))
        {
            length = await input.ReadAtLeastAsync(header, header.Length, throwOnEndOfStream: false, cancellationToken);
        }

        if (!ContentSniffer.Matches(Path.GetExtension(name), header.AsSpan(0, length)))
        {
            return $"The content is not a valid {Path.GetExtension(name).TrimStart('.').ToUpperInvariant()} file.";
        }

        var extracted = await extractor.ExtractAsync(staging, name, cancellationToken);
        return extracted is { Failed: true } ? extracted.Error : null;
    }

    private async Task<UploadResult> ImportAsync(int libraryId, string directory, List<UploadFileResult> files, AuditActor actor, CancellationToken cancellationToken)
    {
        var sources = files.Where(f => f.StoredAs is not null).ToDictionary(f => f.StoredAs!, StringComparer.Ordinal);
        if (sources.Count > 0)
        {
            var imported = await imports.ImportAsync(libraryId, directory, sources.Keys.ToHashSet(StringComparer.Ordinal), new OrganisationActor(actor.UserName, actor.RemoteAddress), cancellationToken);
            var items = (imported.Value?.Items ?? []).ToDictionary(i => i.Source, StringComparer.Ordinal);
            foreach (var (source, file) in sources)
            {
                var index = files.IndexOf(file);
                files[index] = items.TryGetValue(source, out var item) && item.State == ImportItemState.Moved
                    ? file with { State = UploadFileState.Imported, StoredAs = null, Target = item.Target }
                    : file with { State = UploadFileState.Rejected, StoredAs = null, Error = (items.TryGetValue(source, out var skipped) ? skipped.Detail : null) ?? imported.Error?.Message ?? "The file could not be added to the library." };
            }
        }

        var importedCount = files.Count(f => f.State == UploadFileState.Imported);
        LogUploaded(libraryId, importedCount, files.Count - importedCount);
        return new UploadResult(libraryId, importedCount, files.Count - importedCount, files);
    }

    private Task AuditAsync(UploadFileResult result, AuditActor actor, CancellationToken cancellationToken) =>
        audit.WriteAsync(
            result.State == UploadFileState.Rejected
                ? new AuditEntry(AuditEventTypes.UploadRejected, actor, $"Rejected upload '{result.FileName}': {result.Error}")
                : new AuditEntry(AuditEventTypes.UploadAccepted, actor, $"Accepted upload '{result.FileName}'."),
            cancellationToken);

    internal static string? SafeName(string original)
    {
        var leaf = original.Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries).LastOrDefault();
        if (leaf is null)
        {
            return null;
        }

        var extension = Path.GetExtension(leaf).ToLowerInvariant();
        if (extension.Length < 2 || extension.Any(c => !char.IsAsciiLetterOrDigit(c) && c != '.'))
        {
            return null;
        }

        var stem = SafePathSegment.Sanitise(Path.GetFileNameWithoutExtension(leaf));
        return SafePathSegment.Truncate(stem, SafePathSegment.MaxBytes - extension.Length - 8).TrimEnd(' ', '.') + extension;
    }

    private static string? Claim(string directory, string name, HashSet<string> claimed)
    {
        var stem = Path.GetFileNameWithoutExtension(name);
        var extension = Path.GetExtension(name);
        for (var n = 1; n <= MaxDuplicateSuffix; n++)
        {
            var candidate = n == 1 ? name : $"{stem} ({n}){extension}";
            if (!File.Exists(Path.Combine(directory, candidate)) && claimed.Add(candidate))
            {
                return candidate;
            }
        }

        return null;
    }

    private static string? Boundary(HttpRequest request)
    {
        if (!MediaTypeHeaderValue.TryParse(request.ContentType, out var type) || !type.MediaType.Equals("multipart/form-data", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var boundary = HeaderUtilities.RemoveQuotes(type.Boundary).Value;
        return string.IsNullOrWhiteSpace(boundary) || boundary.Length > 70 ? null : boundary;
    }

    private static void Remove(string directory)
    {
        if (Directory.Exists(directory))
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    private static void RemoveIfEmpty(string directory)
    {
        if (Directory.Exists(directory) && !Directory.EnumerateFileSystemEntries(directory).Any())
        {
            Directory.Delete(directory);
        }
    }

    private static UploadFileResult Rejected(string original, string error) => new(original, UploadFileState.Rejected, null, null, error);

    [LoggerMessage(Level = LogLevel.Information, Message = "Upload to library {LibraryId}: {Imported} imported, {Rejected} rejected")]
    private partial void LogUploaded(int libraryId, int imported, int rejected);
}
