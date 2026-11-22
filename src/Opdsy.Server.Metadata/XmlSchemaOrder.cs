using System.Xml.Linq;

namespace Opdsy.Server.Metadata;

internal sealed class XmlSchemaOrder(params string[] names)
{
    public XElement Set(XElement parent, string name, object? content)
    {
        var existing = parent.Elements().Where(e => e.Name.LocalName == name).ToList();
        if (existing.Count > 0)
        {
            existing[0].ReplaceNodes(content);
            existing.Skip(1).Remove();
            return existing[0];
        }

        var element = new XElement(parent.Name.Namespace + name, content);
        Insert(parent, element);
        return element;
    }

    public static void Remove(XElement parent, string name) =>
        parent.Elements().Where(e => e.Name.LocalName == name).Remove();

    public void Insert(XElement parent, XElement element)
    {
        var rank = Rank(element.Name.LocalName);
        var after = parent.Elements().LastOrDefault(e => Rank(e.Name.LocalName) <= rank);
        if (after is not null)
        {
            after.AddAfterSelf(element);
        }
        else if (parent.Elements().FirstOrDefault() is { } first)
        {
            first.AddBeforeSelf(element);
        }
        else
        {
            parent.Add(element);
        }
    }

    private int Rank(string name)
    {
        var index = Array.IndexOf(names, name);
        return index < 0 ? names.Length : index;
    }
}
