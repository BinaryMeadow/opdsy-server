using System.Xml;
using System.Xml.Linq;

namespace Opdsy.Server.Metadata.FictionBook;

public sealed class Fb2BookReader(FormatLimits limits) : IBookReader
{
    public Fb2BookReader()
        : this(FormatLimits.Default)
    {
    }

    public IReadOnlyCollection<string> Extensions { get; } = [".fb2"];

    public string GetMediaType(string path) => MediaTypes.FictionBook;

    public Task<BookReadResult> ReadAsync(string path, CancellationToken cancellationToken) =>
        Task.Run(() => Read(path, cancellationToken), cancellationToken);

    public async Task<byte[]?> ReadCoverAsync(string path, CancellationToken cancellationToken) =>
        (await ReadAsync(path, cancellationToken)).Cover;

    private BookReadResult Read(string path, CancellationToken cancellationToken)
    {
        try
        {
            using var stream = BookFiles.OpenSync(path);
            if (stream.Length > limits.MaxEntryBytes)
            {
                throw new InvalidBookException("The FictionBook document exceeds the size limit.");
            }

            var settings = SecureXml.CreateSettings();
            settings.MaxCharactersInDocument = limits.MaxEntryBytes;
            using var reader = XmlReader.Create(stream, settings);
            if (reader.MoveToContent() != XmlNodeType.Element || reader.LocalName != "FictionBook")
            {
                throw new InvalidBookException("The file is not a FictionBook document.");
            }

            var description = ReadDescription(reader);
            var metadata = Fb2MetadataMapper.Map(description);
            var coverId = Fb2MetadataMapper.CoverId(description);
            var cover = coverId is null ? null : ReadBinary(reader, coverId, cancellationToken);
            return new BookReadResult(metadata, cover);
        }
        catch (XmlException ex)
        {
            throw new InvalidBookException("The FictionBook document is malformed or uses a DTD.", ex);
        }
        catch (Exception ex) when (ex is FormatException or IOException)
        {
            throw new InvalidBookException("The FictionBook document could not be read.", ex);
        }
    }

    private XElement ReadDescription(XmlReader reader)
    {
        while (reader.Read())
        {
            if (reader.NodeType == XmlNodeType.Element && reader.LocalName == "description" && reader.Depth == 1)
            {
                using var subtree = reader.ReadSubtree();
                var element = XElement.Load(subtree);
                if (element.ToString(SaveOptions.DisableFormatting).Length > limits.MaxMetadataBytes)
                {
                    throw new InvalidBookException("The FictionBook description is too large.");
                }

                return element;
            }
        }

        throw new InvalidBookException("The FictionBook document has no description.");
    }

    private byte[]? ReadBinary(XmlReader reader, string id, CancellationToken cancellationToken)
    {
        while (reader.Read())
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (reader.NodeType != XmlNodeType.Element || reader.LocalName != "binary" || reader.GetAttribute("id") != id)
            {
                continue;
            }

            using var buffer = new MemoryStream();
            var chunk = new byte[81920];
            int read;
            while ((read = reader.ReadElementContentAsBase64(chunk, 0, chunk.Length)) > 0)
            {
                buffer.Write(chunk, 0, read);
                if (buffer.Length > limits.MaxCoverBytes)
                {
                    return null;
                }
            }

            return buffer.Length == 0 ? null : buffer.ToArray();
        }

        return null;
    }
}
