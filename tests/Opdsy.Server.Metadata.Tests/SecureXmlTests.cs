using System.Text;
using System.Xml;

namespace Opdsy.Server.Metadata.Tests;

public sealed class SecureXmlTests
{
    [Fact]
    public void Settings_prohibit_dtds_and_resolution()
    {
        var settings = SecureXml.CreateSettings();

        Assert.Equal(DtdProcessing.Prohibit, settings.DtdProcessing);
        Assert.Equal(0, settings.MaxCharactersFromEntities);
    }

    [Fact]
    public void Document_type_declaration_is_rejected()
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes("<!DOCTYPE a [<!ENTITY b \"c\">]><a>&b;</a>"));

        Assert.Throws<InvalidBookException>(() => SecureXml.Load(stream));
    }

    [Fact]
    public void Plain_document_loads()
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes("<a><b>c</b></a>"));

        Assert.Equal("c", SecureXml.Load(stream).Root?.Value);
    }
}
