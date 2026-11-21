using System.Collections.Concurrent;
using System.Net;
using System.Text;

namespace Opdsy.Server.Testing;

public sealed class FakeHttpHandler : HttpMessageHandler
{
    private readonly List<(Func<HttpRequestMessage, bool> Match, Func<HttpRequestMessage, HttpResponseMessage> Respond)> routes = [];
    private static readonly HttpRequestOptionsKey<string> BodyKey = new("opdsy.test.body");
    private readonly Lock gate = new();

    public ConcurrentQueue<Uri> Requests { get; } = new();

    public ConcurrentQueue<Uri> Unmatched { get; } = new();

    public ConcurrentQueue<string> Bodies { get; } = new();

    public ConcurrentQueue<string> AuthorizationHeaders { get; } = new();

    public FakeHttpHandler OnJson(string urlContains, string json, HttpStatusCode status = HttpStatusCode.OK) =>
        On(r => r.RequestUri!.AbsoluteUri.Contains(urlContains, StringComparison.Ordinal), _ => Json(json, status));

    public FakeHttpHandler OnBytes(string urlContains, byte[] data, string mediaType) =>
        On(r => r.RequestUri!.AbsoluteUri.Contains(urlContains, StringComparison.Ordinal), _ => Bytes(data, mediaType));

    public FakeHttpHandler On(Func<HttpRequestMessage, bool> match, Func<HttpRequestMessage, HttpResponseMessage> respond)
    {
        lock (gate)
        {
            routes.Add((match, respond));
        }

        return this;
    }

    public FakeHttpHandler OnBody(string bodyContains, string json) =>
        On(r => r.Options.TryGetValue(BodyKey, out var body) && body.Contains(bodyContains, StringComparison.Ordinal), _ => Json(json));

    public int Count(string urlContains) => Requests.Count(u => u.AbsoluteUri.Contains(urlContains, StringComparison.Ordinal));

    public static HttpResponseMessage Json(string json, HttpStatusCode status = HttpStatusCode.OK) =>
        new(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    public static HttpResponseMessage Bytes(byte[] data, string mediaType)
    {
        var content = new ByteArrayContent(data);
        content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue(mediaType);
        return new HttpResponseMessage(HttpStatusCode.OK) { Content = content };
    }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        Requests.Enqueue(request.RequestUri!);
        if (request.Content is not null)
        {
            var body = await request.Content.ReadAsStringAsync(cancellationToken);
            Bodies.Enqueue(body);
            request.Options.Set(BodyKey, body);
        }

        if (request.Headers.Authorization is { } authorization)
        {
            AuthorizationHeaders.Enqueue(authorization.ToString());
        }

        Func<HttpRequestMessage, HttpResponseMessage>? respond;
        lock (gate)
        {
            respond = routes.FirstOrDefault(r => r.Match(request)).Respond;
        }

        if (respond is null)
        {
            Unmatched.Enqueue(request.RequestUri!);
            return Json("{}", HttpStatusCode.NotFound);
        }

        var response = respond(request);
        response.RequestMessage = request;
        return response;
    }
}
