using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;

namespace Opdsy.Server.Auth.Http;

public sealed record AuthenticationLabels(string Login, string Password);

public sealed record AuthenticationFlow(string Type, AuthenticationLabels Labels);

public sealed record AuthenticationDocument(string Id, string Title, string Description, IReadOnlyList<AuthenticationFlow> Authentication);

[JsonSourceGenerationOptions(JsonSerializerDefaults.Web, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(AuthenticationDocument))]
internal sealed partial class AuthJsonContext : JsonSerializerContext
{
    private static readonly AuthJsonContext Relaxed = new(new JsonSerializerOptions(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    });

    public static byte[] Serialise(AuthenticationDocument document) => JsonSerializer.SerializeToUtf8Bytes(document, Relaxed.AuthenticationDocument);
}

internal sealed class AuthenticationDocumentWriter(IOptions<AuthenticationDocumentOptions> options)
{
    public const string Description = "Sign in with your user name and password, or with an app password created for this device.";

    public string Title => options.Value.Title;

    public static string DocumentUrl(HttpRequest request) =>
        $"{request.Scheme}://{request.Host.Value}{request.PathBase.Value}{AuthConstants.AuthenticationDocumentPath}";

    public AuthenticationDocument Create(HttpRequest request) =>
        new(
            DocumentUrl(request),
            options.Value.Title,
            Description,
            [new AuthenticationFlow(AuthConstants.BasicAuthenticationType, new AuthenticationLabels("User name", "Password"))]);

    public byte[] Serialise(HttpRequest request) => AuthJsonContext.Serialise(Create(request));

    public void ApplyHeaders(HttpResponse response)
    {
        var printable = new string([.. options.Value.Title.Select(c => c is >= ' ' and <= '~' ? c : '?')]);
        var realm = printable.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("\"", "\\\"", StringComparison.Ordinal);
        response.Headers.WWWAuthenticate = $"Basic realm=\"{realm}\", charset=\"UTF-8\"";
        response.Headers.Link = $"<{DocumentUrl(response.HttpContext.Request)}>; rel=\"{AuthConstants.AuthenticationDocumentRel}\"; type=\"{AuthConstants.AuthenticationDocumentMediaType}\"";
        response.Headers.CacheControl = "no-store";
    }

    public async Task WriteChallengeAsync(HttpContext context)
    {
        var body = Serialise(context.Request);
        var response = context.Response;
        response.StatusCode = StatusCodes.Status401Unauthorized;
        ApplyHeaders(response);
        response.ContentType = AuthConstants.AuthenticationDocumentMediaType;
        response.ContentLength = body.Length;
        if (!HttpMethods.IsHead(context.Request.Method))
        {
            await response.Body.WriteAsync(body, context.RequestAborted);
        }
    }
}
