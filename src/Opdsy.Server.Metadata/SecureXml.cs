using System.Xml;
using System.Xml.Linq;

namespace Opdsy.Server.Metadata;

public static class SecureXml
{
    public const long MaxDocumentCharacters = 16 * 1024 * 1024;

    public static XmlReaderSettings CreateSettings() => new()
    {
        DtdProcessing = DtdProcessing.Prohibit,
        XmlResolver = null,
        MaxCharactersFromEntities = 0,
        MaxCharactersInDocument = MaxDocumentCharacters,
        IgnoreProcessingInstructions = true,
        CloseInput = false,
    };

    public static XDocument Load(Stream stream) => Load(stream, LoadOptions.None);

    public static XDocument Load(Stream stream, LoadOptions options)
    {
        ArgumentNullException.ThrowIfNull(stream);
        try
        {
            using var reader = XmlReader.Create(stream, CreateSettings());
            return XDocument.Load(reader, options);
        }
        catch (XmlException ex)
        {
            throw new InvalidBookException("The XML document is malformed or uses a DTD.", ex);
        }
    }
}
