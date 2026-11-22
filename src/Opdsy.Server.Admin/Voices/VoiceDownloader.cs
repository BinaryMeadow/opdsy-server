using System.Security.Cryptography;

namespace Opdsy.Server.Admin.Voices;

internal static class VoiceDownloader
{
    private const int MaxRedirects = 4;
    private const int BufferSize = 81920;
    private static readonly string[] RedirectHosts = ["github.com", "objects.githubusercontent.com", "release-assets.githubusercontent.com"];

    public static async Task<bool> DownloadAsync(HttpClient client, Uri url, string path, long bytes, string sha256, Action<long>? progress, CancellationToken cancellationToken)
    {
        using var response = await SendAsync(client, url, cancellationToken);
        if (response is null || !response.IsSuccessStatusCode || response.Content.Headers.ContentLength is { } length && length != bytes)
        {
            return false;
        }

        await using var source = await response.Content.ReadAsStreamAsync(cancellationToken);
        await using var target = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None, BufferSize, useAsync: true);
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var buffer = new byte[BufferSize];
        long total = 0;
        int read;
        while ((read = await source.ReadAsync(buffer, cancellationToken)) > 0)
        {
            total += read;
            if (total > bytes)
            {
                return false;
            }

            hash.AppendData(buffer, 0, read);
            await target.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
            progress?.Invoke(total);
        }

        return total == bytes && string.Equals(Convert.ToHexStringLower(hash.GetHashAndReset()), sha256, StringComparison.Ordinal);
    }

    private static async Task<HttpResponseMessage?> SendAsync(HttpClient client, Uri url, CancellationToken cancellationToken)
    {
        for (var hop = 0; hop <= MaxRedirects; hop++)
        {
            var response = await client.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            if ((int)response.StatusCode is < 300 or >= 400 || response.Headers.Location is not { } location)
            {
                return response;
            }

            response.Dispose();
            var next = location.IsAbsoluteUri ? location : new Uri(url, location);
            if (next.Scheme != Uri.UriSchemeHttps || !RedirectHosts.Contains(next.Host, StringComparer.OrdinalIgnoreCase))
            {
                return null;
            }

            url = next;
        }

        return null;
    }
}
