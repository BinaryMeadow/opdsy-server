using System.Text;

namespace Opdsy.Server.Testing;

public static class TextBooks
{
    public static string Fb2(string title = "A FictionBook", string annotation = "<p>An <emphasis>exciting</emphasis> story.</p>", byte[]? cover = null) => $"""
        <?xml version="1.0" encoding="UTF-8"?>
        <FictionBook xmlns="http://www.gribuser.ru/xml/fictionbook/2.0" xmlns:l="http://www.w3.org/1999/xlink">
          <description>
            <title-info>
              <genre>sf_fantasy</genre>
              <author><first-name>Ivan</first-name><middle-name>P</middle-name><last-name>Petrov</last-name></author>
              <book-title>{title}</book-title>
              <annotation>{annotation}</annotation>
              <keywords>magic, quest</keywords>
              <date value="2018-04-01">2018</date>
              {(cover is null ? "" : "<coverpage><image l:href=\"#cover.png\"/></coverpage>")}
              <lang>ru</lang>
              <translator><first-name>Tess</first-name><last-name>Lator</last-name></translator>
              <sequence name="Northern Tales" number="3"/>
            </title-info>
            <publish-info>
              <publisher>Steppe Books</publisher>
              <isbn>978-0-00-000000-2</isbn>
            </publish-info>
          </description>
          <body><section><p>Once upon a time.</p></section></body>
          {(cover is null ? "" : $"<binary id=\"cover.png\" content-type=\"image/png\">{Convert.ToBase64String(cover)}</binary>")}
        </FictionBook>
        """;

    public static string Markdown(string title = "Notes on Gardening") => $"""
        ---
        title: {title}
        author:
          - Mary Markdown
          - Sam Second
        description: A short guide.
        date: 2022-07-08
        language: en
        tags: [gardening, plants]
        series: Green Fingers
        series_index: 2
        ---

        # Ignored Heading

        Some text.
        """;

    public static string PlainText(string title = "The Gutenberg Tale") => $"""
        The Project Gutenberg eBook of {title}

        Title: {title}

        Author: Gus Gutenberg

        Translator: Tina Translator

        Release Date: January 5, 2004 [EBook #12345]

        Language: English

        *** START OF THE PROJECT GUTENBERG EBOOK ***

        Chapter one.
        """;

    public static string WriteTo(string path, string content)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        File.WriteAllText(path, content, new UTF8Encoding(false));
        return path;
    }
}
