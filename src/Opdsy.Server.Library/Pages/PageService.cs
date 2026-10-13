using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Opdsy.Server.Data;
using Opdsy.Server.Data.Entities;
using Opdsy.Server.Library.Configuration;
using Opdsy.Server.Library.Covers;
using Opdsy.Server.Library.Paths;
using Opdsy.Server.Metadata;
using Opdsy.Server.Metadata.Pages;

namespace Opdsy.Server.Library.Pages;

public sealed record PageContent(byte[] Data, string MediaType, int? Width, int? Height);

public sealed class PageCache(ImageCache cache)
{
    public const string DirectoryName = "pages";

    public ImageCache Cache { get; } = cache;
}

public sealed partial class PageService(
    PageCache pageCache,
    ComicPageReader comics,
    PdfPageRenderer pdfs,
    IServiceScopeFactory scopes,
    IOptions<LibraryOptions> options,
    TimeProvider timeProvider,
    ILogger<PageService> logger)
{
    private const int LockStripes = 64;
    private const string CompatibleSuffix = "-c";

    private readonly SemaphoreSlim[] locks = [.. Enumerable.Range(0, LockStripes).Select(_ => new SemaphoreSlim(1, 1))];

    public static IReadOnlyList<int> Widths { get; } = [160, 320, 480, 640, 800, 1080, 1280, 1600, 1920, 2560];

    private ImageCache Cache => pageCache.Cache;

    public static bool IsPaged(string? mediaType) => MediaTypes.IsComic(mediaType) || mediaType == MediaTypes.Pdf;

    public static int NormaliseWidth(int requested) => Widths.LastOrDefault(w => w <= requested, Widths[0]);

    public static string Fingerprint(LibraryFile file)
    {
        ArgumentNullException.ThrowIfNull(file);
        var identity = file.ContentHash ?? file.Length.ToString(System.Globalization.CultureInfo.InvariantCulture) + "-" + file.LastModified.UtcTicks.ToString(System.Globalization.CultureInfo.InvariantCulture);
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(identity)))[..32];
    }

    public async Task<IReadOnlyList<PageInfo>?> GetPagesAsync(int libraryFileId, CancellationToken cancellationToken)
    {
        var source = await ResolveAsync(libraryFileId, cancellationToken);
        if (source is null)
        {
            return null;
        }

        var listing = await GuardAsync<PageListing>(source, async () => await IndexAsync(source, cancellationToken));
        return listing?.Pages;
    }

    public Task<PageContent?> GetPageAsync(int libraryFileId, int index, int? maxWidth, CancellationToken cancellationToken) =>
        GetPageAsync(libraryFileId, index, maxWidth, compatible: false, cancellationToken);

    public async Task<PageContent?> GetPageAsync(int libraryFileId, int index, int? maxWidth, bool compatible, CancellationToken cancellationToken)
    {
        var source = await ResolveAsync(libraryFileId, cancellationToken);
        if (source is null)
        {
            return null;
        }

        return await GuardAsync(source, async () =>
        {
            var listing = await IndexAsync(source, cancellationToken);
            if (index < 0 || index >= listing.Pages.Count)
            {
                return null;
            }

            var page = listing.Pages[index];
            var resized = maxWidth is { } requested && !(page.Width <= NormaliseWidth(requested))
                ? await ResizedAsync(source, listing, page, NormaliseWidth(requested), cancellationToken)
                : null;
            if (resized is not null && (!compatible || PageImageProcessor.IsCompatible(resized.MediaType)))
            {
                return resized;
            }

            return compatible && !PageImageProcessor.IsCompatible(resized?.MediaType ?? page.MediaType)
                ? await CompatibleAsync(source, listing, page, cancellationToken)
                : resized ?? await OriginalAsync(source, listing, page, cancellationToken);
        });
    }

    private async Task<T?> GuardAsync<T>(PageSource source, Func<Task<T?>> work)
        where T : class
    {
        try
        {
            return await work();
        }
        catch (InvalidBookException ex)
        {
            LogUnreadable(source.Id, ex.Message);
        }
        catch (TimeoutException)
        {
            LogUnreadable(source.Id, "Reading the file timed out.");
        }
        catch (IOException ex)
        {
            LogUnreadable(source.Id, ex.Message);
        }

        return null;
    }

    private async Task<PageSource?> ResolveAsync(int libraryFileId, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<OpdsyDbContext>();
        var file = await db.LibraryFiles.AsNoTracking().Include(f => f.Library).FirstOrDefaultAsync(f => f.Id == libraryFileId, cancellationToken);
        if (file?.Library is null || file.IsMissing || file.Library.IsOffline || !IsPaged(file.MediaType)
            || !Directory.Exists(file.Library.RootPath) || !new PathGuard(file.Library.RootPath).TryResolve(file.RelativePath, out var fullPath)
            || !File.Exists(fullPath))
        {
            return null;
        }

        return new PageSource(file.Id, fullPath, file.MediaType, Fingerprint(file));
    }

    private async Task<PageListing> IndexAsync(PageSource source, CancellationToken cancellationToken)
    {
        if (await LoadIndexAsync(source, cancellationToken) is { } stored)
        {
            return stored;
        }

        var gate = Gate(source);
        await gate.WaitAsync(cancellationToken);
        try
        {
            if (await LoadIndexAsync(source, cancellationToken) is { } built)
            {
                return built;
            }

            Cache.RemovePrefix(source.Id.ToString(System.Globalization.CultureInfo.InvariantCulture) + "/");
            var listing = await RunAsync(() => Build(source, null, cancellationToken), cancellationToken);
            await SaveIndexAsync(source, listing, cancellationToken);
            return listing;
        }
        finally
        {
            gate.Release();
        }
    }

    private PageListing Build(PageSource source, Action<PageInfo, byte[]>? capture, CancellationToken cancellationToken)
    {
        if (source.MediaType == MediaTypes.Pdf)
        {
            return new PageListing(false, pdfs.List(source.Path, PdfSettings(), cancellationToken));
        }

        return comics.List(
            source.Path,
            (page, data) =>
            {
                Cache.Write(Key(source, page.Index, null), data);
                capture?.Invoke(page, data);
            },
            cancellationToken);
    }

    private async Task<PageListing?> LoadIndexAsync(PageSource source, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<OpdsyDbContext>();
        var index = await db.PageIndexes.AsNoTracking().Include(i => i.Pages).FirstOrDefaultAsync(i => i.LibraryFileId == source.Id, cancellationToken);
        if (index is null || !string.Equals(index.Signature, source.Signature, StringComparison.Ordinal))
        {
            return null;
        }

        return new PageListing(index.IsSolid, [.. index.Pages.OrderBy(p => p.Index).Select(p => new PageInfo(p.Index, p.EntryName, p.MediaType, p.Width, p.Height, p.Length))]);
    }

    private async Task SaveIndexAsync(PageSource source, PageListing listing, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<OpdsyDbContext>();
        await db.PageEntries.Where(p => p.LibraryFileId == source.Id).ExecuteDeleteAsync(cancellationToken);
        await db.PageIndexes.Where(p => p.LibraryFileId == source.Id).ExecuteDeleteAsync(cancellationToken);
        db.PageIndexes.Add(new PageIndex
        {
            LibraryFileId = source.Id,
            Signature = source.Signature,
            IsSolid = listing.IsSolid,
            CreatedAt = timeProvider.GetUtcNow(),
            Pages = [.. listing.Pages.Select(p => new PageEntry
            {
                LibraryFileId = source.Id,
                Index = p.Index,
                EntryName = p.EntryName.Length > 1024 ? p.EntryName[..1024] : p.EntryName,
                MediaType = p.MediaType,
                Width = p.Width,
                Height = p.Height,
                Length = p.Length,
            })],
        });
        await db.SaveChangesAsync(cancellationToken);
    }

    private async Task<PageContent> OriginalAsync(PageSource source, PageListing listing, PageInfo page, CancellationToken cancellationToken)
    {
        if (source.MediaType != MediaTypes.Pdf && !listing.IsSolid)
        {
            var data = await RunAsync(() => comics.ReadPage(source.Path, page.EntryName, cancellationToken), cancellationToken);
            return new PageContent(data, page.MediaType, page.Width, page.Height);
        }

        var key = Key(source, page.Index, null);
        if (await Cache.ReadAsync(key, cancellationToken) is { } cached)
        {
            return Describe(cached, page);
        }

        var gate = Gate(source);
        await gate.WaitAsync(cancellationToken);
        try
        {
            return await Cache.ReadAsync(key, cancellationToken) is { } written
                ? Describe(written, page)
                : await RunAsync(() => Produce(source, page, key, cancellationToken), cancellationToken);
        }
        finally
        {
            gate.Release();
        }
    }

    private PageContent Produce(PageSource source, PageInfo page, string key, CancellationToken cancellationToken)
    {
        if (source.MediaType == MediaTypes.Pdf)
        {
            var rendered = pdfs.Render(source.Path, page.Index, page.Width ?? PdfSettings().MaxWidth, page.Height ?? PdfSettings().MaxWidth, cancellationToken);
            Cache.Write(key, rendered.Data);
            return new PageContent(rendered.Data, rendered.MediaType, rendered.Width, rendered.Height);
        }

        byte[]? captured = null;
        LogSolidExtraction(source.Id, page.Index);
        Build(source, (p, data) => captured = p.Index == page.Index ? data : captured, cancellationToken);
        return captured is null
            ? throw new InvalidBookException("The page is no longer in the comic archive.")
            : new PageContent(captured, page.MediaType, page.Width, page.Height);
    }

    private async Task<PageContent> ResizedAsync(PageSource source, PageListing listing, PageInfo page, int width, CancellationToken cancellationToken)
    {
        var key = Key(source, page.Index, width);
        if (await Cache.ReadAsync(key, cancellationToken) is { } cached)
        {
            return Describe(cached, page);
        }

        var original = await OriginalAsync(source, listing, page, cancellationToken);
        var resized = await RunAsync(() => PageImageProcessor.Resize(original.Data, width), cancellationToken);
        if (resized is null)
        {
            return original;
        }

        await Cache.WriteAsync(key, resized.Data, cancellationToken);
        return new PageContent(resized.Data, resized.MediaType, resized.Width, resized.Height);
    }

    private async Task<PageContent> CompatibleAsync(PageSource source, PageListing listing, PageInfo page, CancellationToken cancellationToken)
    {
        var key = Key(source, page.Index, null, CompatibleSuffix);
        if (await Cache.ReadAsync(key, cancellationToken) is { } cached)
        {
            return Describe(cached, page);
        }

        var original = await OriginalAsync(source, listing, page, cancellationToken);
        if (PageImageProcessor.IsCompatible(original.MediaType))
        {
            return original;
        }

        var converted = await RunAsync(() => PageImageProcessor.ToCompatible(original.Data), cancellationToken);
        if (converted is null)
        {
            LogUnconvertible(source.Id, page.Index, original.MediaType);
            return original;
        }

        await Cache.WriteAsync(key, converted.Data, cancellationToken);
        return new PageContent(converted.Data, converted.MediaType, converted.Width, converted.Height);
    }

    private static PageContent Describe(byte[] data, PageInfo page)
    {
        var header = ImageHeader.Read(data.AsSpan(0, Math.Min(data.Length, ImageHeader.ProbeBytes)));
        return new PageContent(data, header?.MediaType ?? page.MediaType, header?.Width ?? page.Width, header?.Height ?? page.Height);
    }

    private async Task<T> RunAsync<T>(Func<T> work, CancellationToken cancellationToken) =>
        await Task.Run(work, cancellationToken).WaitAsync(options.Value.Formats.ExtractionTimeout, cancellationToken);

    private PdfRenderSettings PdfSettings() => new(options.Value.Pages.PdfDpi, options.Value.Pages.PdfMaxWidth);

    private SemaphoreSlim Gate(PageSource source) => locks[(uint)source.Id % LockStripes];

    private static string Key(PageSource source, int index, int? width, string variant = "")
    {
        var id = source.Id.ToString(System.Globalization.CultureInfo.InvariantCulture);
        var page = index.ToString(System.Globalization.CultureInfo.InvariantCulture);
        var suffix = width is { } w ? "-w" + w.ToString(System.Globalization.CultureInfo.InvariantCulture) : string.Empty;
        return $"{id}/{source.Signature}/{page}{suffix}{variant}.page";
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Pages of library file {LibraryFileId} could not be read: {Reason}")]
    private partial void LogUnreadable(int libraryFileId, string reason);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Page {Index} of library file {LibraryFileId} ({MediaType}) could not be converted to JPEG or PNG")]
    private partial void LogUnconvertible(int libraryFileId, int index, string mediaType);

    [LoggerMessage(Level = LogLevel.Information, Message = "Re-extracting solid archive {LibraryFileId} sequentially for page {Index}")]
    private partial void LogSolidExtraction(int libraryFileId, int index);

    private sealed record PageSource(int Id, string Path, string MediaType, string Signature);
}
