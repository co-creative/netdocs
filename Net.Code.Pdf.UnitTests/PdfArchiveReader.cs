using System.Text;
using System.Xml.Linq;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Tokens;

namespace Net.Code.Pdf.UnitTests;

/// <summary>
/// Reads the archival structure of a rendered PDF with PdfPig: the XMP packet, the output intent, the fonts, the
/// attachment list (<c>/Names /EmbeddedFiles</c>), the associated files (<c>/AF</c>) and the trailer identifiers.
/// The local stand-in for veraPDF, which runs in CI.
/// </summary>
internal sealed class PdfArchiveReader : IDisposable
{
    private static readonly XNamespace Rdf = "http://www.w3.org/1999/02/22-rdf-syntax-ns#";
    private static readonly XNamespace PdfAId = "http://www.aiim.org/pdfa/ns/id/";

    private readonly byte[] _bytes;
    private readonly PdfDocument _document;

    public PdfArchiveReader(byte[] bytes)
    {
        _bytes = bytes;
        _document = PdfDocument.Open(bytes);
    }

    public PdfDocument Document => _document;

    public DictionaryToken Catalog => _document.Structure.Catalog.CatalogDictionary;

    /// <summary>The XMP packet, or null when the PDF has none; parsed as UTF-8 (PdfPig's GetXDocument isn't).</summary>
    public XDocument? Xmp => _document.TryGetXmpMetadata(out var metadata)
        ? XDocument.Load(new MemoryStream(metadata.GetXmlBytes().ToArray()))
        : null;

    /// <summary>The XMP packet as text (empty when the PDF has none).</summary>
    public string XmpText => _document.TryGetXmpMetadata(out var metadata)
        ? Encoding.UTF8.GetString(metadata.GetXmlBytes())
        : string.Empty;

    /// <summary>pdfaid:part and pdfaid:conformance, e.g. "3B"; null without PDF/A identification.</summary>
    public string? PdfAIdentification
    {
        get
        {
            var xmp = Xmp;
            var part = xmp?.Descendants(PdfAId + "part").SingleOrDefault()?.Value;
            var conformance = xmp?.Descendants(PdfAId + "conformance").SingleOrDefault()?.Value;
            return part is null ? null : part + conformance;
        }
    }

    /// <summary>The x-default dc:title of the XMP packet.</summary>
    public string? XmpTitle => Xmp?
        .Descendants(XName.Get("title", "http://purl.org/dc/elements/1.1/"))
        .SelectMany(title => title.Descendants(Rdf + "li"))
        .SingleOrDefault()?.Value;

    public DictionaryToken? OutputIntent
    {
        get
        {
            if (!Catalog.TryGet(NameToken.OutputIntents, out var token))
            {
                return null;
            }

            var array = (ArrayToken)Resolve(token);
            return (DictionaryToken)Resolve(array.Data.Single());
        }
    }

    /// <summary>
    /// Every font of every page: its base font name and whether it has an embedded font program (for a Type 0 font,
    /// in its descendant font's descriptor).
    /// </summary>
    public IReadOnlyList<(string Name, bool Embedded)> Fonts
    {
        get
        {
            var fonts = new List<(string, bool)>();
            for (var number = 1; number <= _document.NumberOfPages; number++)
            {
                var page = _document.GetPage(number);
                var resources = (DictionaryToken)Resolve(page.Dictionary.Data["Resources"]);
                if (!resources.TryGet(NameToken.Font, out var fontToken))
                {
                    continue;
                }

                foreach (var (_, value) in ((DictionaryToken)Resolve(fontToken)).Data)
                {
                    var font = (DictionaryToken)Resolve(value);
                    var name = ((NameToken)Resolve(font.Data["BaseFont"])).Data;
                    if (font.TryGet(NameToken.DescendantFonts, out var descendants))
                    {
                        font = (DictionaryToken)Resolve(((ArrayToken)Resolve(descendants)).Data.Single());
                    }

                    var embedded = font.TryGet(NameToken.FontDescriptor, out var descriptorToken) &&
                        ((DictionaryToken)Resolve(descriptorToken)).Data.Keys
                            .Any(key => key is "FontFile" or "FontFile2" or "FontFile3");
                    fonts.Add((name, embedded));
                }
            }

            return fonts;
        }
    }

    /// <summary>The attachment list: file name and embedded bytes, as a PDF reader extracts them.</summary>
    public IReadOnlyList<(string Name, byte[] Bytes)> EmbeddedFiles =>
        _document.Advanced.TryGetEmbeddedFiles(out var files)
            ? files.Select(file => (file.Name, file.Bytes.ToArray())).ToArray()
            : [];

    /// <summary>The file specifications of the catalog's /AF array, in order.</summary>
    public IReadOnlyList<DictionaryToken> AssociatedFiles =>
        Catalog.TryGet(NameToken.Create("AF"), out var token)
            ? ((ArrayToken)Resolve(token)).Data.Select(item => (DictionaryToken)Resolve(item)).ToArray()
            : [];

    /// <summary>The names of the /Names /EmbeddedFiles name tree, in order.</summary>
    public IReadOnlyList<string> NameTreeKeys
    {
        get
        {
            var names = (DictionaryToken)Resolve(Catalog.Data["Names"]);
            var embedded = (DictionaryToken)Resolve(names.Data["EmbeddedFiles"]);
            var array = (ArrayToken)Resolve(embedded.Data["Names"]);
            return array.Data.Where((_, index) => index % 2 == 0).Select(TextOf).ToArray();
        }
    }

    /// <summary>The embedded file stream of a file specification.</summary>
    public StreamToken EmbeddedFileOf(DictionaryToken specification)
    {
        var ef = (DictionaryToken)Resolve(specification.Data["EF"]);
        return (StreamToken)Resolve(ef.Data["F"]);
    }

    /// <summary>The decoded bytes of a stream.</summary>
    public byte[] Decode(StreamToken stream)
    {
        return stream.Decode(_document.Structure.FilterProvider, _document.Structure.TokenScanner).ToArray();
    }

    public IToken Resolve(IToken token)
    {
        return token is IndirectReferenceToken reference ? _document.Structure.GetObject(reference.Data).Data : token;
    }

    /// <summary>The text of a string or hex string token.</summary>
    public static string TextOf(IToken token)
    {
        return token switch
        {
            StringToken text => text.Data,
            HexToken hex => DecodeTextBytes(hex.Bytes.ToArray()),
            NameToken name => name.Data,
            _ => throw new InvalidOperationException($"{token} is not text.")
        };
    }

    /// <summary>The /ID strings of every trailer, from the last section back.</summary>
    public IReadOnlyList<string> TrailerIdentifiers()
    {
        var text = Encoding.Latin1.GetString(_bytes);
        var identifiers = new List<string>();
        var position = 0;
        while ((position = text.IndexOf("trailer", position, StringComparison.Ordinal)) >= 0)
        {
            var id = text.IndexOf("/ID", position, StringComparison.Ordinal);
            var start = text.IndexOf('<', id) + 1;
            identifiers.Add(text[start..text.IndexOf('>', start)]);
            position = start;
        }

        return identifiers;
    }

    public int TrailerCount => Encoding.Latin1.GetString(_bytes).Split("trailer").Length - 1;

    public void Dispose() => _document.Dispose();

    private static string DecodeTextBytes(byte[] bytes)
    {
        return bytes is [0xFE, 0xFF, ..]
            ? Encoding.BigEndianUnicode.GetString(bytes, 2, bytes.Length - 2)
            : Encoding.Latin1.GetString(bytes);
    }
}
