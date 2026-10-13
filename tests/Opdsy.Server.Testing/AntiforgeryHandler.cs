using System.Net;
using System.Text.Json;

namespace Opdsy.Server.Testing;

public sealed class AntiforgeryHandler : DelegatingHandler
{
    public const string SkipHeader = "X-Test-Skip-Antiforgery";
    public const string TokenHeader = "X-CSRF-TOKEN";
    private const string CookieHeader = "Cookie";

    public AntiforgeryHandler()
    {
    }

    public AntiforgeryHandler(HttpMessageHandler inner)
        : base(inner)
    {
    }

    private readonly SemaphoreSlim gate = new(1, 1);

    public CookieContainer Cookies { get; } = new();

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var uri = request.RequestUri!;
        var skip = request.Headers.Remove(SkipHeader);
        if (!skip && NeedsToken(request))
        {
            using var tokenRequest = new HttpRequestMessage(HttpMethod.Get, new Uri(uri, "/api/antiforgery"));
            foreach (var header in request.Headers.Where(h => h.Key != CookieHeader))
            {
                tokenRequest.Headers.TryAddWithoutValidation(header.Key, header.Value);
            }

            await gate.WaitAsync(cancellationToken);
            try
            {
                using var tokenResponse = await SendWithCookiesAsync(tokenRequest, cancellationToken);
                if (tokenResponse.IsSuccessStatusCode)
                {
                    using var document = JsonDocument.Parse(await tokenResponse.Content.ReadAsStringAsync(cancellationToken));
                    request.Headers.TryAddWithoutValidation(TokenHeader, document.RootElement.GetProperty("token").GetString());
                }
            }
            finally
            {
                gate.Release();
            }
        }

        return await SendWithCookiesAsync(request, cancellationToken);
    }

    private async Task<HttpResponseMessage> SendWithCookiesAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var uri = request.RequestUri!;
        var jar = Cookies.GetCookieHeader(uri);
        if (jar.Length > 0)
        {
            var existing = request.Headers.TryGetValues(CookieHeader, out var values) ? string.Join("; ", values) : null;
            request.Headers.Remove(CookieHeader);
            request.Headers.TryAddWithoutValidation(CookieHeader, existing is null ? jar : existing + "; " + jar);
        }

        var response = await base.SendAsync(request, cancellationToken);
        if (response.Headers.TryGetValues("Set-Cookie", out var setCookies))
        {
            foreach (var value in setCookies)
            {
                Cookies.SetCookies(uri, value);
            }
        }

        return response;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            gate.Dispose();
        }

        base.Dispose(disposing);
    }

    private static bool NeedsToken(HttpRequestMessage request) =>
        request.Method != HttpMethod.Get && request.Method != HttpMethod.Head && request.Method != HttpMethod.Options
        && request.RequestUri!.AbsolutePath.StartsWith("/api/", StringComparison.OrdinalIgnoreCase)
        && !request.Headers.Contains(TokenHeader);
}
