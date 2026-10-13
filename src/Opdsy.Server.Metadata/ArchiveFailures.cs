using System.Text;
using System.Text.Json;
using System.Xml;

namespace Opdsy.Server.Metadata;

internal static class ArchiveFailures
{
    public static bool IsReadFailure(Exception exception) =>
        exception is SharpCompress.Common.SharpCompressException or InvalidOperationException or InvalidDataException
            or IOException or ArgumentException or NotSupportedException or IndexOutOfRangeException or OverflowException
            or FormatException or XmlException or UglyToad.PdfPig.Core.PdfDocumentFormatException or PDFtoImage.Exceptions.PdfException or JsonException or NullReferenceException or DecoderFallbackException;
}
