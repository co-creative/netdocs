using System.Text;
using System.Xml;
using System.Xml.Linq;
using Net.Code.Pdf.Templating.Abstractions;

namespace Net.Code.Pdf.Templating.Rendering.Archiving;

/// <summary>
/// Builds the XMP packet of a PDF/A document: the library's entries (title as a language alternative, format,
/// creation, modification and metadata dates, producer, PDF version), the PDF/A identification, then the caller's
/// <c>rdf:Description</c> elements without the properties the library writes itself, so library entries always win,
/// and with the packet's empty <c>rdf:about</c>.
/// </summary>
internal static class XmpMetadataWriter
{
    private static readonly XNamespace XmpMeta = "adobe:ns:meta/";
    private static readonly XNamespace Rdf = "http://www.w3.org/1999/02/22-rdf-syntax-ns#";
    private static readonly XNamespace DublinCore = "http://purl.org/dc/elements/1.1/";
    private static readonly XNamespace XmpBasic = "http://ns.adobe.com/xap/1.0/";
    private static readonly XNamespace AdobePdf = "http://ns.adobe.com/pdf/1.3/";
    private static readonly XNamespace PdfAIdentification = "http://www.aiim.org/pdfa/ns/id/";
    private static readonly XNamespace PdfUAIdentification = "http://www.aiim.org/pdfua/ns/id/";
    private static readonly XNamespace PdfAExtension = "http://www.aiim.org/pdfa/ns/extension/";
    private static readonly XNamespace PdfASchema = "http://www.aiim.org/pdfa/ns/schema#";
    private static readonly XNamespace PdfAProperty = "http://www.aiim.org/pdfa/ns/property#";

    /// <summary>Properties the library writes; a caller's value for them is dropped.</summary>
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
    /// The complete XMP packet of a PDF/A or PDF/UA document, as UTF-8 bytes: the library's description
    /// (<see cref="Build"/>'s entries plus <c>dc:format</c>, <c>pdf:Producer</c> and <c>pdf:PDFVersion</c>), the PDF/A
    /// identification (<c>pdfaid:part</c>, <c>pdfaid:conformance</c>) in a description of its own, the PDF/UA
    /// identification (<c>pdfuaid:part</c>) in another (declared in a PDF/A extension schema when both apply), then the
    /// caller's descriptions; wrapped in an <c>xpacket</c> header and trailer, with <c>\n</c> line ends on every OS.
    /// </summary>
    public static byte[] BuildPacket(
        string title,
        DateTimeOffset creationDate,
        PdfConformance conformance,
        string producer,
        XDocument? callerMetadata,
        PdfAccessibility accessibility = PdfAccessibility.None)
    {
        ArgumentNullException.ThrowIfNull(producer);

        int? part = conformance switch
        {
            PdfConformance.PdfA2B => 2,
            PdfConformance.PdfA3B => 3,
            PdfConformance.None when accessibility != PdfAccessibility.None => null,
            _ => throw new ArgumentOutOfRangeException(nameof(conformance), conformance, "An XMP packet needs a PDF/A level or PDF/UA.")
        };

        var document = Build(title, creationDate, callerMetadata);
        var rdf = FindRdf(document)!;
        var library = rdf.Element(Rdf + "Description")!;
        library.Add(new XAttribute(XNamespace.Xmlns + "pdf", AdobePdf));
        library.Element(DublinCore + "title")!.AddAfterSelf(new XElement(DublinCore + "format", "application/pdf"));
        library.Add(
            new XElement(AdobePdf + "Producer", producer),
            new XElement(AdobePdf + "PDFVersion", "1.7"));
        var last = library;
        if (part is not null)
        {
            last.AddAfterSelf(new XElement(
                Rdf + "Description",
                new XAttribute(Rdf + "about", string.Empty),
                new XAttribute(XNamespace.Xmlns + "pdfaid", PdfAIdentification),
                new XElement(PdfAIdentification + "part", part),
                new XElement(PdfAIdentification + "conformance", "B")));
            last = (XElement)last.NextNode!;
        }

        if (accessibility == PdfAccessibility.PdfUA1)
        {
            last.AddAfterSelf(new XElement(
                Rdf + "Description",
                new XAttribute(Rdf + "about", string.Empty),
                new XAttribute(XNamespace.Xmlns + "pdfuaid", PdfUAIdentification),
                new XElement(PdfUAIdentification + "part", 1)));
            last = (XElement)last.NextNode!;

            // PDF/A allows only its predefined schemas unless a PDF/A extension schema declares the others.
            if (part is not null)
            {
                DeclarePdfUAIdentification(rdf, last);
            }
        }

        var xml = document.ToString(SaveOptions.None).Replace("\r\n", "\n", StringComparison.Ordinal);
        return Encoding.UTF8.GetBytes(
            "<?xpacket begin=\"\uFEFF\" id=\"W5M0MpCehiHzreSzNTczkc9d\"?>\n" + xml + "\n<?xpacket end=\"r\"?>");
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
        return LibraryProperties.Contains(name) || name.Namespace == PdfAIdentification || name.Namespace == PdfUAIdentification;
    }

    /// <summary>
    /// Declares the PDF/UA identification schema (<c>pdfuaid:part</c>) as a PDF/A extension schema: in the caller's
    /// <c>pdfaExtension:schemas</c> bag when it has one (a packet has one such property), else in a description of its
    /// own after <paramref name="after"/>.
    /// </summary>
    private static void DeclarePdfUAIdentification(XElement rdf, XElement after)
    {
        var schema = new XElement(
            Rdf + "li",
            new XAttribute(Rdf + "parseType", "Resource"),
            new XElement(PdfASchema + "schema", "PDF/UA Universal Accessibility Schema"),
            new XElement(PdfASchema + "namespaceURI", PdfUAIdentification.NamespaceName),
            new XElement(PdfASchema + "prefix", "pdfuaid"),
            new XElement(
                PdfASchema + "property",
                new XElement(
                    Rdf + "Seq",
                    new XElement(
                        Rdf + "li",
                        new XAttribute(Rdf + "parseType", "Resource"),
                        new XElement(PdfAProperty + "name", "part"),
                        new XElement(PdfAProperty + "valueType", "Integer"),
                        new XElement(PdfAProperty + "category", "internal"),
                        new XElement(PdfAProperty + "description", "Indicates, which part of ISO 14289 standard is followed")))));

        var bag = rdf.Elements(Rdf + "Description")
            .Elements(PdfAExtension + "schemas")
            .Elements(Rdf + "Bag")
            .FirstOrDefault();
        if (bag is not null)
        {
            schema.Add(
                new XAttribute(XNamespace.Xmlns + "pdfaSchema", PdfASchema),
                new XAttribute(XNamespace.Xmlns + "pdfaProperty", PdfAProperty));
            bag.Add(schema);
            return;
        }

        after.AddAfterSelf(new XElement(
            Rdf + "Description",
            new XAttribute(Rdf + "about", string.Empty),
            new XAttribute(XNamespace.Xmlns + "pdfaExtension", PdfAExtension),
            new XAttribute(XNamespace.Xmlns + "pdfaSchema", PdfASchema),
            new XAttribute(XNamespace.Xmlns + "pdfaProperty", PdfAProperty),
            new XElement(PdfAExtension + "schemas", new XElement(Rdf + "Bag", schema))));
    }

    /// <summary>
    /// A copy of a caller's description without library properties, declaring every namespace that was in scope
    /// in the caller's document, so the caller's prefixes survive when the description moves into the packet. Its
    /// <c>rdf:about</c> becomes <c>""</c>, as XMP requires every description in a packet to share the same one.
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

        var others = copy.Attributes().Where(attribute => attribute.Name != Rdf + "about").ToList();
        copy.ReplaceAttributes(others.Prepend(new XAttribute(Rdf + "about", string.Empty)));
        return copy;
    }
}
