using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Opdsy.Server.Opds.Models;

[JsonSourceGenerationOptions(JsonSerializerDefaults.Web, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(OpdsFeed))]
[JsonSerializable(typeof(OpdsPublication))]
[JsonSerializable(typeof(DivinaManifest))]
[JsonSerializable(typeof(AudiobookManifest))]
internal sealed partial class OpdsJsonContext : JsonSerializerContext
{
    private static readonly OpdsJsonContext Relaxed = new(new JsonSerializerOptions(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    });

    public static byte[] Serialise(OpdsFeed feed) => JsonSerializer.SerializeToUtf8Bytes(feed, Relaxed.OpdsFeed);

    public static byte[] Serialise(OpdsPublication publication) => JsonSerializer.SerializeToUtf8Bytes(publication, Relaxed.OpdsPublication);

    public static byte[] Serialise(DivinaManifest manifest) => JsonSerializer.SerializeToUtf8Bytes(manifest, Relaxed.DivinaManifest);

    public static byte[] Serialise(AudiobookManifest manifest) => JsonSerializer.SerializeToUtf8Bytes(manifest, Relaxed.AudiobookManifest);
}
