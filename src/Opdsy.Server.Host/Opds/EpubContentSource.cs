using Opdsy.Server.Metadata;
using Opdsy.Server.Metadata.Epub;
using Opdsy.Server.Opds;

namespace Opdsy.Server.Host.Opds;

internal sealed class EpubContentSource : IEpubContentSource
{
    private readonly EpubContentReader reader = new();

    public Task<EpubBookStructure?> StructureAsync(string fullPath, CancellationToken cancellationToken) =>
        Task.Run(() => Read(() =>
        {
            var structure = reader.ReadStructure(fullPath);
            return new EpubBookStructure(
                structure.Title,
                structure.Direction,
                [.. structure.Spine.Select(s => new EpubBookSpineItem(s.Href, s.MediaType, s.Linear))],
                [.. structure.Toc.Select(t => new EpubBookTocEntry(t.Label, t.Href, t.Depth))]);
        }), cancellationToken);

    public Task<EpubBookResource?> ResourceAsync(string fullPath, string entryPath, CancellationToken cancellationToken) =>
        Task.Run(() => Read(() => reader.ReadResource(fullPath, entryPath) is { } resource ? new EpubBookResource(resource.Content, resource.MediaType) : null), cancellationToken);

    private static T? Read<T>(Func<T?> action)
        where T : class
    {
        try
        {
            return action();
        }
        catch (Exception ex) when (ex is InvalidBookException or IOException or InvalidDataException or UnauthorizedAccessException or System.Xml.XmlException)
        {
            return null;
        }
    }
}
