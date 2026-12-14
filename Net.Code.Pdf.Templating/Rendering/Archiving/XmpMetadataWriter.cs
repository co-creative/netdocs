using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace Net.Code.Pdf.Templating.Rendering.Archiving;

/// <summary>
/// Builds the XMP that the library adds to PdfPig's generated packet: its own entries (title as a language
/// alternative, creation, modification and metadata dates), followed by the caller's <c>rdf:Description</c>
/// elements without the properties the library writes itself. PdfPig merges the result into its packet (PDF/A
/// identification, format, PDF version, producer), dropping anything it already has, so library entries always win.
/// </summary>
internal static class XmpMetadataWriter
{
    private static readonly XNamespace XmpMeta = "adobe:ns:meta/";
    private static readonly XNamespace Rdf = "http://www.w3.org/1999/02/22-rdf-syntax-ns#";
    private static readonly XNamespace DublinCore = "http://purl.org/dc/elements/1.1/";
    private static readonly XNamespace XmpBasic = "http://ns.adobe.com/xap/1.0/";
    private static readonly XNamespace AdobePdf = "http://ns.adobe.com/pdf/1.3/";
    private static readonly XNamespace PdfAIdentification = "http://www.aiim.org/pdfa/ns/id/";

    /// <summary>Properties the library (or PdfPig on its behalf) writes; a caller's value for them is dropped.</summary>
    private static readonly HashSet<XName> LibraryProperties =
    [
        DublinCore + "title",
        DublinCore + "format",
        XmpBasic + "CreateDate",
        XmpBasic + "ModifyDate",
        XmpBasic + "MetadataDate",
        AdobePdf + "PDFVersion",
        AdobePdf + "Producer"
    ];

    /// <summary>The <c>rdf:RDF</c> element of an XMP document (its root or under <c>x:xmpmeta</c>), if any.</summary>
    public static XElement? FindRdf(XDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);

        var root = document.Root;
        if (root is null)
        {
            return null;
        }

        return root.Name == Rdf + "RDF" ? root : root.Descendants(Rdf + "RDF").FirstOrDefault();
    }

    public static XDocument Build(string title, DateTimeOffset creationDate, XDocument? callerMetadata)
    {
        ArgumentNullException.ThrowIfNull(title);

        var date = PdfDates.ToXmpDate(creationDate);
        var library = new XElement(
            Rdf + "Description",
            new XAttribute(Rdf + "about", string.Empty),
            new XAttribute(XNamespace.Xmlns + "dc", DublinCore),
            new XAttribute(XNamespace.Xmlns + "xmp", XmpBasic),
            new XElement(
                DublinCore + "title",
                new XElement(
                    Rdf + "Alt",
                    new XElement(Rdf + "li", new XAttribute(XNamespace.Xml + "lang", "x-default"), ToXmlText(title)))),
            new XElement(XmpBasic + "CreateDate", date),
            new XElement(XmpBasic + "ModifyDate", date),
            new XElement(XmpBasic + "MetadataDate", date));

        var rdf = new XElement(Rdf + "RDF", new XAttribute(XNamespace.Xmlns + "rdf", Rdf), library);
        if (callerMetadata is not null)
        {
            var callerRdf = FindRdf(callerMetadata)
                ?? throw new InvalidOperationException("XMP metadata must contain an rdf:RDF element.");

            foreach (var description in callerRdf.Elements(Rdf + "Description"))
            {
                rdf.Add(CopyWithoutLibraryProperties(description));
            }
        }

        return new XDocument(
            new XElement(XmpMeta + "xmpmeta", new XAttribute(XNamespace.Xmlns + "x", XmpMeta), rdf));
    }

    /// <summary>
    /// The text without characters XML can't hold: control characters and unpaired surrogates (a valid surrogate
    /// pair is kept), which would fail serialisation or be written as replacement characters.
    /// </summary>
    private static string ToXmlText(string text)
    {
        var result = new StringBuilder(text.Length);
        for (var index = 0; index < text.Length; index++)
        {
            var character = text[index];
            if (char.IsHighSurrogate(character) && index + 1 < text.Length && char.IsLowSurrogate(text[index + 1]))
            {
                result.Append(character).Append(text[index + 1]);
                index++;
            }
            else if (XmlConvert.IsXmlChar(character))
            {
                result.Append(character);
            }
        }

        return result.Length == text.Length ? text : result.ToString();
    }

    private static bool IsLibraryProperty(XName name)
    {
        return LibraryProperties.Contains(name) || name.Namespace == PdfAIdentification;
    }

    /// <summary>
    /// A copy of a caller's description without library properties, declaring every namespace that was in scope
    /// in the caller's document, so the caller's prefixes survive when PdfPig moves the description.
    /// </summary>
    private static XElement CopyWithoutLibraryProperties(XElement description)
    {
        var copy = new XElement(description);
        foreach (var ancestor in description.Ancestors())
        {
            foreach (var declaration in ancestor.Attributes().Where(attribute => attribute.IsNamespaceDeclaration))
            {
                // rdf and x are declared by the packet itself.
                if (copy.Attribute(declaration.Name) is null &&
                    declaration.Value != Rdf.NamespaceName &&
                    declaration.Value != XmpMeta.NamespaceName)
                {
                    copy.Add(new XAttribute(declaration));
                }
            }
        }

        foreach (var property in copy.Elements().Where(element => IsLibraryProperty(element.Name)).ToList())
        {
            property.Remove();
        }

        foreach (var attribute in copy.Attributes().Where(attribute => !attribute.IsNamespaceDeclaration && IsLibraryProperty(attribute.Name)).ToList())
        {
            attribute.Remove();
        }

        return copy;
    }
}
