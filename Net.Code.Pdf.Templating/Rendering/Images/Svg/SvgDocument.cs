using System.Text;
using System.Xml;

namespace Net.Code.Pdf.Templating.Rendering.Images.Svg;

/// <summary>An SVG element of the supported subset: its attributes (the <c>style</c> declarations merged in), children and line.</summary>
internal sealed class SvgElement(string name, int line)
{
    public string Name { get; } = name;

    public int Line { get; } = line;

    public Dictionary<string, string> Attributes { get; } = new(StringComparer.Ordinal);

    public List<SvgElement> Children { get; } = [];

    /// <summary>
    /// The characters of a <see cref="Characters"/> element, as written (whitespace not yet collapsed); null elsewhere.
    /// </summary>
    public string? Text { get; init; }

    /// <summary>The name of the elements that hold the characters of a <c>text</c> or <c>tspan</c>, between its <c>tspan</c>s.</summary>
    public const string Characters = "#text";

    public string? this[string attribute] => Attributes.TryGetValue(attribute, out var value) ? value : null;
}

/// <summary>
/// Reads an SVG file into <see cref="SvgElement"/>s, safely: a DOCTYPE is skipped without being processed (no
/// entities, no external files), and size and nesting are limited. Elements outside the supported subset fail,
/// except metadata, content in foreign namespaces (editor data) and unsupported definitions in <c>defs</c> that
/// nothing uses (a reference to one fails where it's made).
/// </summary>
internal sealed class SvgDocument
{
    public const string Namespace = "http://www.w3.org/2000/svg";
    private const string XLinkNamespace = "http://www.w3.org/1999/xlink";

    private static readonly HashSet<string> Supported =
    [
        "svg", "g", "defs", "use", "path", "rect", "circle", "ellipse", "line", "polyline", "polygon",
        "linearGradient", "radialGradient", "stop", "text", "tspan",
    ];

    private static readonly HashSet<string> Metadata = ["title", "desc", "metadata"];

    private SvgDocument(SvgElement root, Dictionary<string, SvgElement> ids)
    {
        Root = root;
        Ids = ids;
    }

    public SvgElement Root { get; }

    /// <summary>Elements by <c>id</c>, the first one when an id repeats.</summary>
    public IReadOnlyDictionary<string, SvgElement> Ids { get; }

    /// <summary>Whether the drawing has a <c>text</c> element: then it needs the document's fonts.</summary>
    public bool HasText { get; private init; }

    /// <summary>Whether the bytes look like an SVG file: an XML declaration, a comment, a DOCTYPE or <c>&lt;svg</c> first.</summary>
    public static bool LooksLikeSvg(ReadOnlySpan<byte> bytes)
    {
        if (bytes.StartsWith("\xEF\xBB\xBF"u8))
        {
            bytes = bytes[3..];
        }

        var start = 0;
        while (start < bytes.Length && bytes[start] is (byte)' ' or (byte)'\t' or (byte)'\r' or (byte)'\n')
        {
            start++;
        }

        var head = bytes[start..];
        return head.StartsWith("<?xml"u8) || head.StartsWith("<svg"u8) || head.StartsWith("<!--"u8) || head.StartsWith("<!DOCTYPE"u8);
    }

    public static SvgDocument Parse(byte[] bytes)
    {
        if (bytes.Length > SvgBudget.MaxBytes)
        {
            throw new SvgException($"the file is {bytes.Length} bytes; SVG images may have at most {SvgBudget.MaxBytes} bytes");
        }

        var settings = new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Ignore,
            XmlResolver = null,
            IgnoreComments = true,
            IgnoreProcessingInstructions = true,
            // The space between two <tspan>s is part of the text.
            IgnoreWhitespace = false,
        };

        var ids = new Dictionary<string, SvgElement>(StringComparer.Ordinal);
        try
        {
            using var reader = XmlReader.Create(new MemoryStream(bytes, writable: false), settings);
            var info = (IXmlLineInfo)reader;
            reader.MoveToContent();
            if (reader.NodeType != XmlNodeType.Element || reader.LocalName != "svg" || !IsSvg(reader.NamespaceURI))
            {
                throw new SvgException("the root element must be <svg>", info.LineNumber);
            }

            var count = 0;
            var root = ReadElement(reader, info, ids, depth: 0, inDefs: false, ref count)!;
            return new SvgDocument(root, ids) { HasText = ContainsText(root) };
        }
        catch (XmlException ex)
        {
            throw new SvgException($"the XML is not valid: {ex.Message}", ex.LineNumber);
        }
    }

    private static bool ContainsText(SvgElement element) => element.Name == "text" || element.Children.Any(ContainsText);

    private static bool IsSvg(string ns) => ns.Length == 0 || ns == Namespace;

    // Reads the element the reader is on and its subtree; returns null for content that is skipped.
    private static SvgElement? ReadElement(XmlReader reader, IXmlLineInfo info, Dictionary<string, SvgElement> ids, int depth, bool inDefs, ref int count)
    {
        var line = info.LineNumber;
        var name = reader.LocalName;
        if (depth > SvgBudget.MaxDepth)
        {
            throw new SvgException($"elements are nested more than {SvgBudget.MaxDepth} deep", line);
        }

        if (!IsSvg(reader.NamespaceURI) || Metadata.Contains(name))
        {
            reader.Skip();
            return null;
        }

        if (!Supported.Contains(name) || (name == "svg" && depth > 0))
        {
            if (inDefs && name is not ("style" or "script"))
            {
                reader.Skip();
                return null;
            }

            throw new SvgException(Unsupported(name), line);
        }

        if (++count > SvgBudget.MaxElements)
        {
            throw new SvgException($"the file has more than {SvgBudget.MaxElements} elements", line);
        }

        var element = new SvgElement(name, line);
        string? style = null;
        if (reader.MoveToFirstAttribute())
        {
            do
            {
                if (reader.NamespaceURI == XLinkNamespace && reader.LocalName == "href")
                {
                    element.Attributes.TryAdd("href", reader.Value);
                }
                else if (reader.NamespaceURI.Length == 0)
                {
                    if (reader.LocalName == "style")
                    {
                        style = reader.Value;
                    }
                    else
                    {
                        element.Attributes[reader.LocalName] = reader.Value;
                    }
                }
            }
            while (reader.MoveToNextAttribute());

            reader.MoveToElement();
        }

        // CSS declarations in style="" override presentation attributes.
        if (style is not null)
        {
            foreach (var declaration in style.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                var colon = declaration.IndexOf(':', StringComparison.Ordinal);
                if (colon > 0)
                {
                    var value = declaration[(colon + 1)..].Replace("!important", string.Empty, StringComparison.OrdinalIgnoreCase).Trim();
                    element.Attributes[declaration[..colon].Trim()] = value;
                }
            }
        }

        if (element["id"] is { Length: > 0 } id)
        {
            ids.TryAdd(id, element);
        }

        if (reader.IsEmptyElement)
        {
            reader.Read();
            return element;
        }

        reader.Read();
        while (reader.NodeType != XmlNodeType.EndElement && !reader.EOF)
        {
            if (reader.NodeType == XmlNodeType.Element)
            {
                var child = ReadElement(reader, info, ids, depth + 1, inDefs || name == "defs", ref count);
                if (child is not null)
                {
                    if (child.Name == "tspan" && name is not ("text" or "tspan"))
                    {
                        throw new SvgException("a <tspan> goes inside a <text>", child.Line);
                    }

                    element.Children.Add(child);
                }
            }
            else if (name is "text" or "tspan" && reader.NodeType is XmlNodeType.Text or XmlNodeType.CDATA or XmlNodeType.SignificantWhitespace or XmlNodeType.Whitespace)
            {
                element.Children.Add(new SvgElement(SvgElement.Characters, info.LineNumber) { Text = reader.Value });
                reader.Read();
            }
            else
            {
                // Text outside <text> and CDATA: not drawn.
                reader.Read();
            }
        }

        reader.Read();
        return element;
    }

    private static string Unsupported(string name)
    {
        var hint = name switch
        {
            "textPath" => ": text along a path isn't drawn; use <text> with a transform",
            "style" => ": save the SVG with presentation attributes or inline styles instead of a style sheet",
            "image" => ": SVG images can't contain raster images; place the PNG or JPEG as its own image block",
            "clipPath" or "mask" => ": clipping and masks aren't supported yet",
            "svg" => ": nested <svg> elements aren't supported; use a <g> with a transform",
            "script" or "animate" or "animateTransform" or "animateMotion" or "set" => ": only static drawings are supported",
            _ => string.Empty,
        };

        return new StringBuilder("the element <").Append(name).Append("> isn't supported").Append(hint).ToString();
    }
}
