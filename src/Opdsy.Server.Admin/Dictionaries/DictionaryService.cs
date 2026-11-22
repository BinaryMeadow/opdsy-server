using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Opdsy.Server.Library.Configuration;

namespace Opdsy.Server.Admin.Dictionaries;

public sealed partial class DictionaryService(
    IOptions<LibraryOptions> options,
    IHttpClientFactory httpClients,
    DictionaryCatalogue catalogue,
    ILogger<DictionaryService> logger) : IDisposable
{
    public const string HttpClientName = "Opdsy.Dictionaries";
    public const string DirectoryName = "dictionaries";
    public const long MaxDownloadBytes = 32 * 1024 * 1024;
    private const string ManifestName = "manifest.json";
    private const int MaxRedirects = 3;
    private const int CachedShards = 4;

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private readonly SemaphoreSlim installGate = new(1, 1);
    private readonly Lock cacheGate = new();
    private readonly Dictionary<string, PackManifest?> manifests = new(StringComparer.Ordinal);
    private readonly LinkedList<(string Key, Dictionary<string, PackRecord> Records)> shards = new();

    public string Root => Path.Combine(options.Value.ConfigDirectory, DirectoryName);

    public void Dispose() => installGate.Dispose();

    public IReadOnlyList<DictionaryPackStatus> Status() =>
        catalogue.Packs.Select(pack =>
        {
            var manifest = Manifest(pack.Id);
            return new DictionaryPackStatus(
                pack.Id, pack.Language, pack.Name, pack.Version, pack.Source, pack.Licence, pack.Bytes,
                manifest is not null, manifest?.Version, manifest?.Attribution, manifest?.EntryCount);
        }).ToList();

    public InstalledPack? Installed() =>
        catalogue.Packs.Select(pack => Manifest(pack.Id)).OfType<PackManifest>()
            .Select(m => new InstalledPack(m.Id, m.Language, m.Name, m.Source, m.Licence, m.Attribution))
            .FirstOrDefault();

    public async Task<DictionaryInstallResult> InstallAsync(string id, CancellationToken cancellationToken)
    {
        if (catalogue.Find(id) is not { } pack)
        {
            return DictionaryInstallResult.UnknownPack;
        }

        if (!await installGate.WaitAsync(0, cancellationToken))
        {
            return DictionaryInstallResult.Busy;
        }

        try
        {
            var archive = await DownloadAsync(pack, cancellationToken);
            if (archive is null)
            {
                return DictionaryInstallResult.DownloadFailed;
            }

            if (archive.Length != pack.Bytes || !HashMatches(archive, pack.Sha256))
            {
                LogDigestMismatch(logger, pack.Id);
                return DictionaryInstallResult.Invalid;
            }

            var files = Extract(archive, pack);
            if (files is null)
            {
                return DictionaryInstallResult.Invalid;
            }

            await WriteAsync(pack.Id, files, cancellationToken);
            Forget(pack.Id);
            LogInstalled(logger, pack.Id, pack.Version);
            return DictionaryInstallResult.Installed;
        }
        finally
        {
            installGate.Release();
        }
    }

    public async Task<bool> RemoveAsync(string id, CancellationToken cancellationToken)
    {
        if (catalogue.Find(id) is null)
        {
            return false;
        }

        await installGate.WaitAsync(cancellationToken);
        try
        {
            var directory = Path.Combine(Root, id);
            if (!Directory.Exists(directory))
            {
                return false;
            }

            Directory.Delete(directory, recursive: true);
            Forget(id);
            return true;
        }
        finally
        {
            installGate.Release();
        }
    }

    public Definition? Define(string? word, string? phrase)
    {
        var manifest = catalogue.Packs.Select(pack => Manifest(pack.Id)).OfType<PackManifest>().FirstOrDefault();
        var cleanWord = DictionaryMorphology.CleanWord(word);
        var cleanPhrase = DictionaryMorphology.CleanPhrase(phrase);
        if (manifest is null || (cleanWord is null && cleanPhrase is null))
        {
            return null;
        }

        var queries = new List<string>();
        if (cleanPhrase is not null)
        {
            queries.Add(DictionaryMorphology.PackKey(cleanPhrase));
        }

        if (cleanWord is not null)
        {
            queries.AddRange(DictionaryMorphology.LemmaCandidates(cleanWord));
        }

        var selected = DictionaryMorphology.PackKey(cleanPhrase ?? cleanWord!);
        foreach (var key in queries.Distinct(StringComparer.Ordinal))
        {
            if (Resolve(manifest, key) is { Senses.Count: > 0 } record)
            {
                var headword = record.Word ?? key;
                var senses = record.Senses.Select(s => new DefinitionSense(s.PartOfSpeech, s.Gloss, s.Example, s.Synonyms)).ToList();
                var queried = string.Equals(DictionaryMorphology.PackKey(headword), selected, StringComparison.Ordinal) ? null : cleanPhrase ?? cleanWord;
                return new Definition(headword, queried, record.Pronunciation, senses, manifest.Id);
            }
        }

        return null;
    }

    private PackRecord? Resolve(PackManifest manifest, string key)
    {
        for (var hop = 0; hop <= MaxRedirects; hop++)
        {
            var record = Lookup(manifest, key);
            if (record?.Redirect is not { Length: > 0 } next)
            {
                return record;
            }

            key = next;
        }

        return null;
    }

    private PackRecord? Lookup(PackManifest manifest, string key)
    {
        var shard = ShardForKey(manifest.Shards, key);
        if (shard is null)
        {
            return null;
        }

        var records = Shard(manifest.Id, shard.File);
        return records is not null && records.TryGetValue(key, out var record) ? record : null;
    }

    private static PackShard? ShardForKey(List<PackShard> list, string key)
    {
        int low = 0, high = list.Count - 1, found = -1;
        while (low <= high)
        {
            var mid = (low + high) / 2;
            if (string.CompareOrdinal(list[mid].FirstKey, key) <= 0)
            {
                found = mid;
                low = mid + 1;
            }
            else
            {
                high = mid - 1;
            }
        }

        return found < 0 ? null : list[found];
    }

    private Dictionary<string, PackRecord>? Shard(string id, string file)
    {
        var cacheKey = id + "/" + file;
        lock (cacheGate)
        {
            for (var node = shards.First; node is not null; node = node.Next)
            {
                if (node.Value.Key == cacheKey)
                {
                    shards.Remove(node);
                    shards.AddFirst(node);
                    return node.Value.Records;
                }
            }
        }

        var path = Path.Combine(Root, id, file);
        if (!File.Exists(path))
        {
            return null;
        }

        try
        {
            using var stream = new GZipStream(File.OpenRead(path), CompressionMode.Decompress);
            var records = JsonSerializer.Deserialize<Dictionary<string, PackRecord>>(stream, Json) ?? [];
            lock (cacheGate)
            {
                shards.AddFirst((cacheKey, records));
                while (shards.Count > CachedShards)
                {
                    shards.RemoveLast();
                }
            }

            return records;
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or JsonException)
        {
            LogShardUnreadable(logger, ex, cacheKey);
            return null;
        }
    }

    private PackManifest? Manifest(string id)
    {
        lock (cacheGate)
        {
            if (manifests.TryGetValue(id, out var cached))
            {
                return cached;
            }
        }

        PackManifest? manifest = null;
        var path = Path.Combine(Root, id, ManifestName);
        if (File.Exists(path))
        {
            try
            {
                manifest = Validate(JsonSerializer.Deserialize<PackManifest>(File.ReadAllBytes(path), Json), id);
            }
            catch (Exception ex) when (ex is IOException or JsonException)
            {
                LogManifestUnreadable(logger, ex, id);
            }
        }

        lock (cacheGate)
        {
            manifests[id] = manifest;
        }

        return manifest;
    }

    private void Forget(string id)
    {
        lock (cacheGate)
        {
            manifests.Remove(id);
            for (var node = shards.First; node is not null;)
            {
                var next = node.Next;
                if (node.Value.Key.StartsWith(id + "/", StringComparison.Ordinal))
                {
                    shards.Remove(node);
                }

                node = next;
            }
        }
    }

    private async Task<byte[]?> DownloadAsync(CataloguePack pack, CancellationToken cancellationToken)
    {
        try
        {
            using var client = httpClients.CreateClient(HttpClientName);
            using var response = await client.GetAsync(pack.Url, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            if (!response.IsSuccessStatusCode || response.Content.Headers.ContentLength > MaxDownloadBytes)
            {
                LogDownloadStatus(logger, pack.Id, (int)response.StatusCode);
                return null;
            }

            await using var source = await response.Content.ReadAsStreamAsync(cancellationToken);
            using var buffer = new MemoryStream();
            var chunk = new byte[81920];
            int read;
            while ((read = await source.ReadAsync(chunk, cancellationToken)) > 0)
            {
                if (buffer.Length + read > MaxDownloadBytes)
                {
                    return null;
                }

                await buffer.WriteAsync(chunk.AsMemory(0, read), cancellationToken);
            }

            return buffer.ToArray();
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or TaskCanceledException && !cancellationToken.IsCancellationRequested)
        {
            LogDownloadFailed(logger, ex, pack.Id);
            return null;
        }
    }

    private Dictionary<string, byte[]>? Extract(byte[] archive, CataloguePack pack)
    {
        try
        {
            using var zip = new ZipArchive(new MemoryStream(archive), ZipArchiveMode.Read);
            var manifestEntry = zip.GetEntry(ManifestName);
            if (manifestEntry is null)
            {
                return null;
            }

            var manifestBytes = ReadEntry(manifestEntry);
            var manifest = Validate(JsonSerializer.Deserialize<PackManifest>(manifestBytes, Json), pack.Id);
            if (manifest is null)
            {
                LogManifestInvalid(logger, pack.Id);
                return null;
            }

            var files = new Dictionary<string, byte[]>(StringComparer.Ordinal) { [ManifestName] = manifestBytes };
            foreach (var shard in manifest.Shards)
            {
                var data = zip.GetEntry(shard.File) is { } entry ? ReadEntry(entry) : null;
                if (data is null || data.Length != shard.Bytes || !HashMatches(data, shard.Sha256))
                {
                    LogShardInvalid(logger, pack.Id, shard.File);
                    return null;
                }

                files[shard.File] = data;
            }

            return files;
        }
        catch (Exception ex) when (ex is InvalidDataException or JsonException or IOException)
        {
            LogArchiveUnreadable(logger, ex, pack.Id);
            return null;
        }
    }

    private static byte[] ReadEntry(ZipArchiveEntry entry)
    {
        if (entry.Length > MaxDownloadBytes)
        {
            throw new InvalidDataException("Dictionary entry is too large.");
        }

        using var stream = entry.Open();
        using var buffer = new MemoryStream();
        stream.CopyTo(buffer);
        return buffer.ToArray();
    }

    private async Task WriteAsync(string id, Dictionary<string, byte[]> files, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(Root);
        var staging = Path.Combine(Root, "." + id + "-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(staging);
        try
        {
            foreach (var (name, data) in files)
            {
                await File.WriteAllBytesAsync(Path.Combine(staging, name), data, cancellationToken);
            }

            var target = Path.Combine(Root, id);
            if (Directory.Exists(target))
            {
                Directory.Delete(target, recursive: true);
            }

            Directory.Move(staging, target);
        }
        finally
        {
            if (Directory.Exists(staging))
            {
                Directory.Delete(staging, recursive: true);
            }
        }
    }

    private static PackManifest? Validate(PackManifest? manifest, string id)
    {
        if (manifest is null || manifest.FormatVersion != 1 || !string.Equals(manifest.Id, id, StringComparison.Ordinal))
        {
            return null;
        }

        string[] required = [manifest.Language, manifest.Name, manifest.Version, manifest.Attribution, manifest.Licence];
        if (required.Any(string.IsNullOrWhiteSpace) || manifest.Shards.Count == 0)
        {
            return null;
        }

        var valid = manifest.Shards.All(shard =>
            SafeFile().IsMatch(shard.File)
            && !shard.File.Contains("..", StringComparison.Ordinal)
            && !string.Equals(shard.File, ManifestName, StringComparison.Ordinal)
            && Sha256Hex().IsMatch(shard.Sha256));
        if (!valid)
        {
            return null;
        }

        manifest.Shards.Sort((a, b) => string.CompareOrdinal(a.FirstKey, b.FirstKey));
        return manifest;
    }

    private static bool HashMatches(byte[] data, string expected) =>
        string.Equals(Convert.ToHexStringLower(SHA256.HashData(data)), expected, StringComparison.OrdinalIgnoreCase);

    [GeneratedRegex("^[a-z0-9._-]+$")]
    private static partial Regex SafeFile();

    [GeneratedRegex("^[0-9a-fA-F]{64}$")]
    private static partial Regex Sha256Hex();

    [LoggerMessage(Level = LogLevel.Warning, Message = "The {Pack} dictionary download did not match its pinned size and digest")]
    private static partial void LogDigestMismatch(ILogger logger, string pack);

    [LoggerMessage(Level = LogLevel.Information, Message = "Installed the {Pack} dictionary {Version}")]
    private static partial void LogInstalled(ILogger logger, string pack, string version);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The dictionary shard {Shard} could not be read")]
    private static partial void LogShardUnreadable(ILogger logger, Exception exception, string shard);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The {Pack} dictionary manifest could not be read")]
    private static partial void LogManifestUnreadable(ILogger logger, Exception exception, string pack);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The {Pack} dictionary download failed with status {Status}")]
    private static partial void LogDownloadStatus(ILogger logger, string pack, int status);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The {Pack} dictionary could not be downloaded")]
    private static partial void LogDownloadFailed(ILogger logger, Exception exception, string pack);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The {Pack} dictionary manifest is not valid")]
    private static partial void LogManifestInvalid(ILogger logger, string pack);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The {Pack} dictionary shard {Shard} failed verification")]
    private static partial void LogShardInvalid(ILogger logger, string pack, string shard);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The {Pack} dictionary archive could not be read")]
    private static partial void LogArchiveUnreadable(ILogger logger, Exception exception, string pack);
}
