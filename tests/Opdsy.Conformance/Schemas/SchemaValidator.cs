using NJsonSchema;
using NJsonSchema.References;

namespace Opdsy.Conformance.Schemas;

internal sealed class SchemaValidator(SchemaStore store)
{
    private readonly Dictionary<Uri, JsonSchema> cache = [];

    public async Task<JsonSchema> LoadAsync(Uri schemaUri, CancellationToken cancellationToken)
    {
        if (cache.TryGetValue(schemaUri, out var cached))
        {
            return cached;
        }

        var path = store.Resolve(schemaUri) ?? throw new InvalidOperationException($"{schemaUri} is not in the schema lock file.");
        var schema = await ReadAsync(path, s => new OfflineResolver(s, store), cancellationToken);
        cache[schemaUri] = schema;
        return schema;
    }

    private static async Task<JsonSchema> ReadAsync(string path, Func<JsonSchema, JsonReferenceResolver> resolver, CancellationToken cancellationToken)
    {
        var json = await File.ReadAllTextAsync(path, cancellationToken);
        json = json.Replace("\"$defs\"", "\"definitions\"", StringComparison.Ordinal).Replace("#/$defs/", "#/definitions/", StringComparison.Ordinal);
        return await JsonSchema.FromJsonAsync(json, path, resolver, cancellationToken);
    }

    private sealed class OfflineResolver(JsonSchema root, SchemaStore store)
        : JsonReferenceResolver(new JsonSchemaAppender(root, new DefaultTypeNameGenerator()))
    {
        public override async Task<IJsonReference> ResolveUrlReferenceAsync(string url, CancellationToken cancellationToken)
        {
            var path = store.Resolve(new Uri(url)) ?? throw new InvalidOperationException($"{url} is not in the schema lock file; refusing to fetch it.");
            return await ReadAsync(path, _ => this, cancellationToken);
        }

        public override async Task<IJsonReference> ResolveFileReferenceAsync(string filePath, CancellationToken cancellationToken = default) =>
            await ReadAsync(filePath, _ => this, cancellationToken);
    }
}
