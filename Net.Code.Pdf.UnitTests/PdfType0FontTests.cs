using System.Globalization;
using System.Text;
using Net.Code.Pdf.Templating.Rendering.Fonts.TrueType;
using Net.Code.Pdf.Templating.Rendering.Pdf;
using UglyToad.PdfPig;

namespace Net.Code.Pdf.UnitTests;

/// <summary>
/// TrueType faces written as Type 0 fonts: any number of distinct characters, characters outside the BMP, one
/// embedded subset per face, text extracted back through ToUnicode.
/// </summary>
public sealed class PdfType0FontTests
{
    [Fact]
    public void SixHundredDistinctCharacters_EmbedTheFaceOnceAndExtractExactly()
    {
        var lato = TrueTypeFile.Parse(TrueTypeFileTests.Lato());
        var characters = DistinctGlyphCharacters(lato).Take(600).ToArray();
        Assert.Equal(600, characters.Length);
        var lines = characters.Chunk(40).Select(chunk => string.Concat(chunk.Select(char.ConvertFromUtf32))).ToArray();

        var bytes = WriteDocument(lato, lines);

        Assert.Equal(1, Count(bytes, "/FontFile2"));
        Assert.Equal(1, Count(bytes, "/Subtype /Type0"));
        using var pdf = PdfDocument.Open(bytes);
        var page = pdf.GetPage(1);
        Assert.Equal(string.Concat(lines), page.Text);
        Assert.All(page.Letters, letter => Assert.Contains("+Lato-Regular", letter.FontName, StringComparison.Ordinal));
    }

    [Fact]
    public void CharacterOutsideTheBmp_RendersAndExtracts()
    {
        var builder = new SyntheticTrueTypeFont();
        builder.Map('A');
        var bold = builder.Map(0x1D400);
        builder.Map('B');
        var font = TrueTypeFile.Parse(builder.Build());

        var bytes = WriteDocument(font, ["A\U0001D400B"]);

        using var pdf = PdfDocument.Open(bytes);
        var page = pdf.GetPage(1);
        Assert.Equal("A\U0001D400B", page.Text);
        var text = Encoding.Latin1.GetString(bytes);
        Assert.Contains($"<{bold:X4}> <D835DC00>", Inflated(bytes), StringComparison.Ordinal);
        Assert.Contains("/CIDToGIDMap /Identity", text, StringComparison.Ordinal);
        Assert.Contains("/Encoding /Identity-H", text, StringComparison.Ordinal);
    }

    [Fact]
    public void Positions_FollowTheAdvanceWidths()
    {
        var lato = TrueTypeFile.Parse(TrueTypeFileTests.Lato());

        using var pdf = PdfDocument.Open(WriteDocument(lato, ["AVA Wy"]));
        var letters = pdf.GetPage(1).Letters;

        var x = 72d;
        for (var i = 0; i < letters.Count; i++)
        {
            Assert.Equal(x, letters[i].StartBaseLine.X, 2);
            x += lato.GetAdvanceWidth(lato.GetGlyphId(letters[i].Value[0])) * 12d / lato.UnitsPerEm;
        }
    }

    [Fact]
    public void FontObjects_HoldWidthsDescriptorAndSubsetName()
    {
        var lato = TrueTypeFile.Parse(TrueTypeFileTests.Lato("Lato-BoldItalic.ttf"));
        var a = lato.GetGlyphId('a');
        var b = lato.GetGlyphId('b');

        var text = Encoding.Latin1.GetString(WriteDocument(lato, ["abba"]));

        Assert.Matches(@"/BaseFont /[A-Z]{6}\+Lato-BoldItalic", text);
        Assert.Contains("/Subtype /CIDFontType2", text, StringComparison.Ordinal);
        Assert.Contains("/CIDSystemInfo <</Registry (Adobe)/Ordering (Identity)/Supplement 0>>", text, StringComparison.Ordinal);
        var widthA = PdfNumber.Format(lato.GetAdvanceWidth(a) * 1000d / lato.UnitsPerEm);
        var widthB = PdfNumber.Format(lato.GetAdvanceWidth(b) * 1000d / lato.UnitsPerEm);
        var expectedW = b == a + 1 ? $"/W [{a} [{widthA} {widthB}]]" : $"/W [{a} [{widthA}] {b} [{widthB}]]";
        Assert.Contains(expectedW, text, StringComparison.Ordinal);
        Assert.Contains("/Flags 68", text, StringComparison.Ordinal);
        Assert.Contains("/FontFile2 ", text, StringComparison.Ordinal);
        Assert.Contains("/ItalicAngle -", text, StringComparison.Ordinal);
    }

    [Fact]
    public void LongPostScriptName_IsShortenedToThePdfANameLimit()
    {
        var builder = new SyntheticTrueTypeFont { PostScriptName = new string('N', 200) };
        builder.Map('A');

        var text = Encoding.Latin1.GetString(WriteDocument(TrueTypeFile.Parse(builder.Build()), ["A"]));

        var names = System.Text.RegularExpressions.Regex.Matches(text, @"/(?:BaseFont|FontName) /([A-Z]{6}\+N+)")
            .Select(match => match.Groups[1].Value)
            .ToList();
        Assert.Equal(3, names.Count);
        Assert.All(names, name => Assert.Equal(127, name.Length));
    }

    [Fact]
    public void SameText_GivesSameBytes()
    {
        var lato = TrueTypeFile.Parse(TrueTypeFileTests.Lato());

        Assert.Equal(WriteDocument(lato, ["Café – 12 €"]), WriteDocument(lato, ["Café – 12 €"]));
    }

    [Fact]
    public void MissingGlyph_IsRejected()
    {
        var font = new PdfType0Font(TrueTypeFile.Parse(new SyntheticTrueTypeFont().Build()), MinimalReference(), "Synthetic");

        var error = Assert.Throws<InvalidOperationException>(() => font.Encode("x"));
        Assert.Equal("Font Synthetic has no glyph for 'x' (U+0078).", error.Message);
    }

    /// <summary>Code points of the font with distinct, non-blank glyphs (one glyph maps back to one character).</summary>
    internal static IEnumerable<int> DistinctGlyphCharacters(TrueTypeFile font)
    {
        var seen = new HashSet<ushort>();
        for (var code = 0x21; code <= 0xFFFF; code++)
        {
            if (char.IsSurrogate((char)code) || char.IsWhiteSpace((char)code) || char.IsControl((char)code) ||
                CharUnicodeInfo.GetUnicodeCategory(code) is UnicodeCategory.Format or UnicodeCategory.NonSpacingMark
                    or UnicodeCategory.EnclosingMark or UnicodeCategory.SpacingCombiningMark or UnicodeCategory.PrivateUse)
            {
                continue;
            }

            var glyph = font.GetGlyphId(code);
            if (glyph != 0 && font.GetGlyph(glyph).Length > 0 && seen.Add(glyph))
            {
                yield return code;
            }
        }
    }

    internal static byte[] WriteDocument(TrueTypeFile face, string[] lines)
    {
        return MinimalPdf.Write((writer, resources) =>
        {
            var font = new PdfType0Font(face, writer.Allocate(), "Test");
            resources["Font"] = new PdfDictionary { ["F1"] = font.Reference };
            var content = new PdfContentBuilder().BeginText().SetFont("F1", 12).MoveText(72, 780);
            for (var i = 0; i < lines.Length; i++)
            {
                if (i > 0)
                {
                    content.MoveText(0, -18);
                }

                content.ShowGlyphs(font.Encode(lines[i]));
            }

            content.EndText();
            font.Write(writer);
            return content;
        });
    }

    private static PdfReference MinimalReference() => new PdfWriter(new MemoryStream()).Allocate();

    private static int Count(byte[] bytes, string text)
    {
        var count = 0;
        var pattern = Encoding.ASCII.GetBytes(text);
        var span = bytes.AsSpan();
        for (var index = span.IndexOf(pattern); index >= 0; index = span.IndexOf(pattern))
        {
            count++;
            span = span[(index + pattern.Length)..];
        }

        return count;
    }

    /// <summary>All Flate streams of the file, inflated and concatenated, for checks on stream contents.</summary>
    internal static string Inflated(byte[] pdf)
    {
        var result = new StringBuilder();
        var span = pdf.AsSpan();
        var position = 0;
        while (true)
        {
            var start = span[position..].IndexOf(">>\nstream\n"u8);
            if (start < 0)
            {
                return result.ToString();
            }

            start += position + 10;
            var end = span[start..].IndexOf("\nendstream"u8) + start;
            try
            {
                using var zlib = new System.IO.Compression.ZLibStream(new MemoryStream(pdf, start, end - start), System.IO.Compression.CompressionMode.Decompress);
                using var inflated = new MemoryStream();
                zlib.CopyTo(inflated);
                result.Append(Encoding.Latin1.GetString(inflated.ToArray()));
            }
            catch (InvalidDataException)
            {
            }

            position = end + 10;
        }
    }
}
