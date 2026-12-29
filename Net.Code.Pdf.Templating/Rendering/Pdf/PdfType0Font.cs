using System.Buffers;
using System.Globalization;
using System.Text;
using Net.Code.Pdf.Templating.IO;
using Net.Code.Pdf.Templating.Rendering.Fonts;
using Net.Code.Pdf.Templating.Rendering.Fonts.TrueType;

namespace Net.Code.Pdf.Templating.Rendering.Pdf;

/// <summary>
/// One TrueType face of a document, embedded once as a Type 0 font: Identity-H encoding (text is written as
/// two-byte glyph ids), a CIDFontType2 descendant with an identity CID-to-GID map, <c>/W</c> for the glyphs used, a
/// subset font program and a ToUnicode CMap that maps every used glyph back to its code point(s). The reference is
/// allocated up front so pages can use the font before it is written; <see cref="Write"/> writes it once, after
/// the last page, with everything <see cref="Encode"/> has seen. The output depends on the text encoded and its
/// order only through the set of glyphs (a glyph several code points share maps back to the lowest of them).
/// </summary>
internal sealed class PdfType0Font
{
    private const int FixedPitchFlag = 1 << 0;
    private const int SymbolicFlag = 1 << 2;
    private const int ItalicFlag = 1 << 6;
    private const int BfCharsPerBlock = 100;

    // PDF/A allows names of at most 127 bytes (ISO 32000-1, Annex C.2); a subset tag and '+' take 7 of them.
    private const int MaxNameLength = 127;
    private const int SubsetTagLength = 7;

    private readonly Dictionary<ushort, string> _textByGlyph = [];
    private ushort[] _ids = [];
    private double[] _kerning = [];
    private bool _written;

    public PdfType0Font(TrueTypeFile font, PdfReference reference, string displayName)
    {
        Font = font ?? throw new ArgumentNullException(nameof(font));
        Reference = reference ?? throw new ArgumentNullException(nameof(reference));
        DisplayName = displayName ?? throw new ArgumentNullException(nameof(displayName));
    }

    public TrueTypeFile Font { get; }

    /// <summary>The reference of the Type 0 font dictionary, for page resources.</summary>
    public PdfReference Reference { get; }

    public string DisplayName { get; }

    /// <summary>The number of distinct glyphs encoded so far.</summary>
    public int GlyphCount => _textByGlyph.Count;

    /// <summary>
    /// The glyph ids of shaped <paramref name="text"/>, and the kerning after each in thousandths of the font size
    /// (negative: the next glyph comes closer); records the glyphs for the subset, <c>/W</c> and ToUnicode. The result is
    /// valid until the next call.
    /// </summary>
    public EncodedGlyphs Encode(string text, IReadOnlyList<ShapedGlyph> glyphs)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(glyphs);
        if (_written)
        {
            throw new InvalidOperationException("The font has already been written.");
        }

        if (_ids.Length < glyphs.Count)
        {
            _ids = new ushort[glyphs.Count * 2];
            _kerning = new double[glyphs.Count * 2];
        }

        for (var i = 0; i < glyphs.Count; i++)
        {
            var glyph = glyphs[i];
            _ids[i] = glyph.Id;
            _kerning[i] = glyph.Kerning * 1000d;

            // A glyph several characters share (a space and a no-break space) maps back to the lowest of them, so
            // the ToUnicode CMap doesn't depend on the order the text was encoded in.
            var characters = text.AsSpan(glyph.Start, glyph.Length);
            if (!_textByGlyph.TryGetValue(glyph.Id, out var existing) || IsLower(characters, existing))
            {
                _textByGlyph[glyph.Id] = characters.ToString();
            }
        }

        return new EncodedGlyphs(_ids.AsSpan(0, glyphs.Count), _kerning.AsSpan(0, glyphs.Count));
    }

    internal readonly ref struct EncodedGlyphs(ReadOnlySpan<ushort> ids, ReadOnlySpan<double> kerning)
    {
        public ReadOnlySpan<ushort> Ids { get; } = ids;

        public ReadOnlySpan<double> Kerning { get; } = kerning;
    }

    // By code point, not by UTF-16 unit: a character outside the BMP comes after every other.
    private static bool IsLower(ReadOnlySpan<char> text, string other)
    {
        if (text.SequenceEqual(other))
        {
            return false;
        }

        Rune.DecodeFromUtf16(text, out var first, out _);
        Rune.DecodeFromUtf16(other, out var second, out _);
        return first == second ? text.SequenceCompareTo(other) < 0 : first < second;
    }

    /// <summary>Writes the font program, descriptor, descendant font, ToUnicode CMap and the Type 0 dictionary.</summary>
    public void Write(PdfWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        if (_written)
        {
            throw new InvalidOperationException("The font has already been written.");
        }

        _written = true;
        var used = _textByGlyph.Keys.Order().ToArray();
        // A font whose licence forbids subsetting (OS/2 fsType 0x0100) is embedded whole, without a subset tag.
        using var subset = new ReusedBuffer();
        ReadOnlyMemory<byte> program;
        string baseFont;
        if (Font.IsCff)
        {
            // CFF outlines: an OpenType font under a CIDFontType0 whose CIDs are the glyph ids.
            WriteCff(writer, used);
            return;
        }

        if (Font.AllowsSubsetting)
        {
            TrueTypeSubsetter.Subset(Font, used, subset);
            program = subset.WrittenMemory;
            baseFont = $"{TrueTypeSubsetter.SubsetTag(program.Span)}+{PostScriptName(MaxNameLength - SubsetTagLength)}";
        }
        else
        {
            program = Font.Data;
            baseFont = PostScriptName(MaxNameLength);
        }

        var fontFile = writer.Add(new PdfStream(new PdfDictionary { ["Length1"] = program.Length }, program));
        var descriptor = writer.Add(Descriptor(baseFont, fontFile));
        var toUnicode = WriteToUnicode(writer, used);
        var descendant = writer.Add(new PdfDictionary
        {
            ["Type"] = PdfName.Of("Font"),
            ["Subtype"] = PdfName.Of("CIDFontType2"),
            ["BaseFont"] = PdfName.Of(baseFont),
            ["CIDSystemInfo"] = new PdfDictionary
            {
                ["Registry"] = PdfString.FromText("Adobe"),
                ["Ordering"] = PdfString.FromText("Identity"),
                ["Supplement"] = 0,
            },
            ["FontDescriptor"] = descriptor,
            ["W"] = Widths(used),
            ["CIDToGIDMap"] = PdfName.Of("Identity"),
        });

        writer.Write(Reference, new PdfDictionary
        {
            ["Type"] = PdfName.Of("Font"),
            ["Subtype"] = PdfName.Of("Type0"),
            ["BaseFont"] = PdfName.Of(baseFont),
            ["Encoding"] = PdfName.Of("Identity-H"),
            ["DescendantFonts"] = PdfArray.Of(descendant),
            ["ToUnicode"] = toUnicode,
        });
    }

    // An OpenType font with (name-keyed) CFF outlines: a subset as FontFile3 /OpenType (PDF 1.6), or the whole font when it
    // forbids subsetting or can't be subset (CffSubsetter); a CIDFontType0
    // descendant with Identity-H, so a CID is a glyph id; widths and ToUnicode as for TrueType.
    private void WriteCff(PdfWriter writer, ushort[] used)
    {
        var subset = Font.AllowsSubsetting ? CffSubsetter.Subset(Font, used) : null;
        var baseFont = subset is null
            ? PostScriptName(MaxNameLength)
            : $"{TrueTypeSubsetter.SubsetTag(subset)}+{PostScriptName(MaxNameLength - SubsetTagLength)}";
        var fontFile = writer.Add(new PdfStream(new PdfDictionary { ["Subtype"] = PdfName.Of("OpenType") }, subset ?? Font.Data));
        var descriptor = Descriptor(baseFont, fontFile);
        descriptor.Remove("FontFile2");
        descriptor["FontFile3"] = fontFile;
        var descriptorReference = writer.Add(descriptor);
        var toUnicode = WriteToUnicode(writer, used);
        var descendant = writer.Add(new PdfDictionary
        {
            ["Type"] = PdfName.Of("Font"),
            ["Subtype"] = PdfName.Of("CIDFontType0"),
            ["BaseFont"] = PdfName.Of(baseFont),
            ["CIDSystemInfo"] = new PdfDictionary
            {
                ["Registry"] = PdfString.FromText("Adobe"),
                ["Ordering"] = PdfString.FromText("Identity"),
                ["Supplement"] = 0,
            },
            ["FontDescriptor"] = descriptorReference,
            ["W"] = Widths(used),
        });

        writer.Write(Reference, new PdfDictionary
        {
            ["Type"] = PdfName.Of("Font"),
            ["Subtype"] = PdfName.Of("Type0"),
            ["BaseFont"] = PdfName.Of(baseFont),
            ["Encoding"] = PdfName.Of("Identity-H"),
            ["DescendantFonts"] = PdfArray.Of(descendant),
            ["ToUnicode"] = toUnicode,
        });
    }

    /// <summary>
    /// The PostScript name without characters a font name must not hold (PDF 9.6.2.1), shortened to
    /// <paramref name="maxLength"/> so that the name (with its subset tag) fits the PDF/A limit of 127 bytes.
    /// </summary>
    private string PostScriptName(int maxLength)
    {
        var builder = new StringBuilder();
        foreach (var character in Font.PostScriptName ?? string.Empty)
        {
            if (character is > ' ' and <= '~' && !PdfSyntax.IsDelimiter((byte)character) && builder.Length < maxLength)
            {
                builder.Append(character);
            }
        }

        return builder.Length == 0 ? "TrueTypeFont" : builder.ToString();
    }

    private PdfDictionary Descriptor(string baseFont, PdfReference fontFile)
    {
        var italic = Font.ItalicAngle != 0 || (Font.MacStyle & 0x2) != 0;
        var flags = SymbolicFlag | (Font.IsFixedPitch ? FixedPitchFlag : 0) | (italic ? ItalicFlag : 0);
        var weight = Font.WeightClass == 0 ? 400 : Font.WeightClass;

        return new PdfDictionary
        {
            ["Type"] = PdfName.Of("FontDescriptor"),
            ["FontName"] = PdfName.Of(baseFont),
            ["Flags"] = flags,
            ["FontBBox"] = PdfArray.Of(Scale(Font.XMin), Scale(Font.YMin), Scale(Font.XMax), Scale(Font.YMax)),
            ["ItalicAngle"] = Font.ItalicAngle,
            ["Ascent"] = Scale(Font.Ascender),
            ["Descent"] = Scale(Font.Descender),
            ["CapHeight"] = Scale(Font.CapHeight ?? Font.Ascender),

            // No stem width in TrueType; the usual estimate from the weight class.
            ["StemV"] = Math.Round(10 + (220 * (Math.Max(weight, 50) - 50) / 900d)),
            ["FontFile2"] = fontFile,
        };
    }

    private PdfArray Widths(ushort[] sortedGlyphs)
    {
        var widths = new PdfArray();
        var index = 0;
        while (index < sortedGlyphs.Length)
        {
            var first = sortedGlyphs[index];
            var run = new PdfArray();
            do
            {
                run.Add(Scale(Font.GetAdvanceWidth(sortedGlyphs[index])));
                index++;
            }
            while (index < sortedGlyphs.Length && sortedGlyphs[index] == sortedGlyphs[index - 1] + 1);

            widths.Add((int)first);
            widths.Add(run);
        }

        return widths;
    }

    private PdfReference WriteToUnicode(PdfWriter writer, ushort[] sortedGlyphs)
    {
        using var cmap = new ReusedBuffer();
        cmap.Write("/CIDInit /ProcSet findresource begin\n12 dict begin\nbegincmap\n"u8);
        cmap.Write("/CIDSystemInfo << /Registry (Adobe) /Ordering (UCS) /Supplement 0 >> def\n"u8);
        cmap.Write("/CMapName /Adobe-Identity-UCS def\n/CMapType 2 def\n"u8);
        cmap.Write("1 begincodespacerange\n<0000> <FFFF>\nendcodespacerange\n"u8);

        Span<char> characters = stackalloc char[2];
        for (var start = 0; start < sortedGlyphs.Length; start += BfCharsPerBlock)
        {
            var block = sortedGlyphs.AsSpan(start, Math.Min(BfCharsPerBlock, sortedGlyphs.Length - start));
            PdfNumber.Write(cmap, block.Length);
            cmap.Write(" beginbfchar\n"u8);
            foreach (var glyph in block)
            {
                cmap.Write("<"u8);
                PdfSyntax.WriteHex(cmap, glyph);
                cmap.Write("> <"u8);

                // UTF-16BE; by rune, so half of a surrogate pair is written as U+FFFD.
                foreach (var rune in _textByGlyph[glyph].EnumerateRunes())
                {
                    foreach (var character in characters[..rune.EncodeToUtf16(characters)])
                    {
                        PdfSyntax.WriteHex(cmap, character);
                    }
                }

                cmap.Write(">\n"u8);
            }

            cmap.Write("endbfchar\n"u8);
        }

        cmap.Write("endcmap\nCMapName currentdict /CMap defineresource pop\nend\nend\n"u8);
        return writer.Add(new PdfStream(new PdfDictionary(), cmap.WrittenMemory));
    }

    private double Scale(int fontUnits) => fontUnits * 1000d / Font.UnitsPerEm;
}
