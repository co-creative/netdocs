using System.Globalization;
using System.Text;
using Net.Code.Pdf.Templating.Markdown;

namespace Net.Code.Pdf.UnitTests.CommonMark;

/// <summary>
/// Writes a <see cref="MdNode"/> tree as HTML the way the CommonMark reference renderer (and cmark-gfm for tables)
/// does, so the specifications' examples can be compared with their expected output. Test code only: the library
/// renders PDF, never HTML.
/// </summary>
internal sealed class CommonMarkHtml
{
    private readonly StringBuilder _output = new();
    private string _lastOut = "\n";
    private int _disableTags;

    public static string Render(MdNode document)
    {
        var html = new CommonMarkHtml();
        html.Children(document);
        return html._output.ToString();
    }

    private void Children(MdNode node)
    {
        for (var child = node.FirstChild; child is not null; child = child.Next)
        {
            Node(child);
        }
    }

    private void Node(MdNode node)
    {
        switch (node.Kind)
        {
            case MdKind.Text:
                Out(node.Literal!);
                break;
            case MdKind.SoftBreak:
                Lit("\n");
                break;
            case MdKind.LineBreak:
                Tag("br", selfClosing: true);
                Cr();
                break;
            case MdKind.Emphasis:
                Tag("em");
                Children(node);
                Tag("/em");
                break;
            case MdKind.Strong:
                Tag("strong");
                Children(node);
                Tag("/strong");
                break;
            case MdKind.Code:
                Tag("code");
                Out(node.Literal!);
                Tag("/code");
                break;
            case MdKind.HtmlInline:
                Lit(node.Literal!);
                break;
            case MdKind.Link:
                Tag("a" + Attribute("href", MdText.EncodeUri(node.Destination!)) + (string.IsNullOrEmpty(node.Title) ? string.Empty : Attribute("title", node.Title)));
                Children(node);
                Tag("/a");
                break;
            case MdKind.Image:
                if (_disableTags == 0)
                {
                    Lit("<img src=\"" + Escape(MdText.EncodeUri(node.Destination!)) + "\" alt=\"");
                }

                _disableTags++;
                Children(node);
                _disableTags--;
                if (_disableTags == 0)
                {
                    if (!string.IsNullOrEmpty(node.Title))
                    {
                        Lit("\" title=\"" + Escape(node.Title));
                    }

                    Lit("\" />");
                }

                break;
            case MdKind.Paragraph:
                if (node.Parent?.Parent is { Kind: MdKind.List, ListData.Tight: true })
                {
                    Children(node);
                    break;
                }

                Cr();
                Tag("p");
                Children(node);
                Tag("/p");
                Cr();
                break;
            case MdKind.Heading:
                Cr();
                Tag("h" + node.Level.ToString(CultureInfo.InvariantCulture));
                Children(node);
                Tag("/h" + node.Level.ToString(CultureInfo.InvariantCulture));
                Cr();
                break;
            case MdKind.CodeBlock:
                {
                    var language = node.Info?.Split([' ', '\t', '\n', '\r', '\f', '\v'], 2)[0];
                    Cr();
                    Tag("pre");
                    Tag("code" + (string.IsNullOrEmpty(language) ? string.Empty : Attribute("class", "language-" + language)));
                    Out(node.Literal!);
                    Tag("/code");
                    Tag("/pre");
                    Cr();
                    break;
                }

            case MdKind.ThematicBreak:
                Cr();
                Tag("hr", selfClosing: true);
                Cr();
                break;
            case MdKind.BlockQuote:
                Cr();
                Tag("blockquote");
                Cr();
                Children(node);
                Cr();
                Tag("/blockquote");
                Cr();
                break;
            case MdKind.List:
                {
                    var data = node.ListData!;
                    var name = data.Ordered ? "ol" : "ul";
                    Cr();
                    Tag(name + (data.Ordered && data.Start != 1 ? Attribute("start", data.Start.ToString(CultureInfo.InvariantCulture)) : string.Empty));
                    Cr();
                    Children(node);
                    Cr();
                    Tag("/" + name);
                    Cr();
                    break;
                }

            case MdKind.Item:
                Tag("li");
                Children(node);
                Tag("/li");
                Cr();
                break;
            case MdKind.HtmlBlock:
                Cr();
                Lit(node.Literal!);
                Cr();
                break;
            case MdKind.Table:
                Table(node);
                break;
            default:
                throw new InvalidOperationException($"Unexpected node {node.Kind}.");
        }
    }

    private void Table(MdNode table)
    {
        Cr();
        Tag("table");
        Cr();
        var header = table.FirstChild!;
        Tag("thead");
        Cr();
        Row(header, "th");
        Tag("/thead");
        Cr();
        if (header.Next is not null)
        {
            Tag("tbody");
            Cr();
            for (var row = header.Next; row is not null; row = row.Next)
            {
                Row(row, "td");
            }

            Tag("/tbody");
            Cr();
        }

        Tag("/table");
        Cr();
    }

    private void Row(MdNode row, string cellTag)
    {
        Tag("tr");
        Cr();
        foreach (var cell in row.Children)
        {
            var align = cell.Alignment switch
            {
                MdAlignment.Left => Attribute("align", "left"),
                MdAlignment.Center => Attribute("align", "center"),
                MdAlignment.Right => Attribute("align", "right"),
                _ => string.Empty,
            };
            Tag(cellTag + align);
            Children(cell);
            Tag("/" + cellTag);
            Cr();
        }

        Tag("/tr");
        Cr();
    }

    private static string Attribute(string name, string value) => $" {name}=\"{Escape(value)}\"";

    private void Tag(string tag, bool selfClosing = false)
    {
        if (_disableTags > 0)
        {
            return;
        }

        _output.Append('<').Append(tag).Append(selfClosing ? " />" : ">");
        _lastOut = ">";
    }

    private void Cr()
    {
        if (_lastOut != "\n")
        {
            Lit("\n");
        }
    }

    private void Out(string text) => Lit(Escape(text));

    private void Lit(string text)
    {
        _output.Append(text);
        if (text.Length > 0)
        {
            _lastOut = text;
        }
    }

    private static string Escape(string text) => text
        .Replace("&", "&amp;", StringComparison.Ordinal)
        .Replace("<", "&lt;", StringComparison.Ordinal)
        .Replace(">", "&gt;", StringComparison.Ordinal)
        .Replace("\"", "&quot;", StringComparison.Ordinal);
}
