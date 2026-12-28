using System.Globalization;
using System.Text;
using Net.Code.Pdf.Templating.Rendering.Fonts;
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
    [Test]
    public async Task SixHundredDistinctCharacters_EmbedTheFaceOnceAndExtractExactly()
    {
        var lato = TrueTypeFile.Parse(TrueTypeFileTests.Lato());
        var characters = DistinctGlyphCharacters(lato).Take(600).ToArray();
        await Assert.That(characters.Length).IsEqualTo(600);
        var lines = characters.Chunk(40).Select(chunk => string.Concat(chunk.Select(char.ConvertFromUtf32))).ToArray();

        var bytes = WriteDocument(lato, lines);

        await Assert.That(Count(bytes, "/FontFile2")).IsEqualTo(1);
        await Assert.That(Count(bytes, "/Subtype /Type0")).IsEqualTo(1);
        using var pdf = PdfDocument.Open(bytes);
        var page = pdf.GetPage(1);
        await Assert.That(page.Text).IsEqualTo(string.Concat(lines));
        foreach (var letter in page.Letters)
        {
            await Assert.That(letter.FontName).Contains("+Lato-Regular", StringComparison.Ordinal);
        }
    }

    [Test]
    public async Task CharacterOutsideTheBmp_RendersAndExtracts()
    {
        var builder = new SyntheticTrueTypeFont();
        builder.Map('A');
        var bold = builder.Map(0x1D400);
        builder.Map('B');
        var font = TrueTypeFile.Parse(builder.Build());

        var bytes = WriteDocument(font, ["A\U0001D400B"]);

        using var pdf = PdfDocument.Open(bytes);
        var page = pdf.GetPage(1);
        await Assert.That(page.Text).IsEqualTo("A\U0001D400B");
        var text = Encoding.Latin1.GetString(bytes);
        await Assert.That(Inflated(bytes)).Contains($"<{bold:X4}> <D835DC00>", StringComparison.Ordinal);
        await Assert.That(text).Contains("/CIDToGIDMap /Identity", StringComparison.Ordinal);
        await Assert.That(text).Contains("/Encoding /Identity-H", StringComparison.Ordinal);
    }

    [Test]
    public async Task Positions_FollowTheAdvanceWidths()
    {
        var lato = TrueTypeFile.Parse(TrueTypeFileTests.Lato());

        using var pdf = PdfDocument.Open(WriteDocument(lato, ["AVA Wy"]));
        var letters = pdf.GetPage(1).Letters;

        var x = 72d;
        for (var i = 0; i < letters.Count; i++)
        {
            await Assert.That(Math.Round(letters[i].StartBaseLine.X, 2)).IsEqualTo(Math.Round(x, 2));
            x += lato.GetAdvanceWidth(lato.GetGlyphId(letters[i].Value[0])) * 12d / lato.UnitsPerEm;
        }
    }

    [Test]
    public async Task FontObjects_HoldWidthsDescriptorAndSubsetName()
    {
        var lato = TrueTypeFile.Parse(TrueTypeFileTests.Lato("Lato-BoldItalic.ttf"));
        var a = lato.GetGlyphId('a');
        var b = lato.GetGlyphId('b');

        var text = Encoding.Latin1.GetString(WriteDocument(lato, ["abba"]));

        await Assert.That(text).Matches(@"/BaseFont /[A-Z]{6}\+Lato-BoldItalic");
        await Assert.That(text).Contains("/Subtype /CIDFontType2", StringComparison.Ordinal);
        await Assert.That(text).Contains("/CIDSystemInfo <</Registry (Adobe)/Ordering (Identity)/Supplement 0>>", StringComparison.Ordinal);
        var widthA = PdfNumber.Format(lato.GetAdvanceWidth(a) * 1000d / lato.UnitsPerEm);
        var widthB = PdfNumber.Format(lato.GetAdvanceWidth(b) * 1000d / lato.UnitsPerEm);
        var expectedW = b == a + 1 ? $"/W [{a} [{widthA} {widthB}]]" : $"/W [{a} [{widthA}] {b} [{widthB}]]";
        await Assert.That(text).Contains(expectedW, StringComparison.Ordinal);
        await Assert.That(text).Contains("/Flags 68", StringComparison.Ordinal);
        await Assert.That(text).Contains("/FontFile2 ", StringComparison.Ordinal);
        await Assert.That(text).Contains("/ItalicAngle -", StringComparison.Ordinal);
    }

    [Test]
    public async Task LongPostScriptName_IsShortenedToThePdfANameLimit()
    {
        var builder = new SyntheticTrueTypeFont { PostScriptName = new string('N', 200) };
        builder.Map('A');

        var text = Encoding.Latin1.GetString(WriteDocument(TrueTypeFile.Parse(builder.Build()), ["A"]));

        var names = System.Text.RegularExpressions.Regex.Matches(text, @"/(?:BaseFont|FontName) /([A-Z]{6}\+N+)")
            .Select(match => match.Groups[1].Value)
            .ToList();
        await Assert.That(names.Count).IsEqualTo(3);
        foreach (var name in names)
        {
            await Assert.That(name.Length).IsEqualTo(127);
        }
    }

    [Test]
    public async Task SameText_GivesSameBytes()
    {
        var lato = TrueTypeFile.Parse(TrueTypeFileTests.Lato());

        await Assert.That(WriteDocument(lato, ["Café – 12 €"])).IsEquivalentTo(WriteDocument(lato, ["Café – 12 €"]), CollectionOrdering.Matching);
    }

    [Test]
    [Arguments("a b\u00A0c")]
    [Arguments("a\u00A0b c")]
    public async Task AGlyphTwoCharactersShare_MapsBackToTheLowest_WhateverTheOrder(string text)
    {
        var face = TrueTypeFile.Parse(TrueTypeFileTests.Lato());
        using var pdf = PdfDocument.Open(WriteDocument(face, [text]));

        await Assert.That(face.GetGlyphId('\u00A0')).IsEqualTo(face.GetGlyphId(' '));
        await Assert.That(string.Concat(pdf.GetPage(1).Letters.Select(letter => letter.Value))).IsEqualTo("a b c");
    }

    [Test]
    public async Task AGlyphForTwoCharacters_MapsBackToBoth()
    {
        var face = TrueTypeFile.Parse(TrueTypeFileTests.Lato());
        var glyph = face.GetGlyphId('\uFB01');
        var bytes = MinimalPdf.Write((writer, resources) =>
        {
            var font = new PdfType0Font(face, writer.Allocate(), "Test");
            resources["Font"] = new PdfDictionary { ["F1"] = font.Reference };
            var content = new PdfContentBuilder().BeginText().SetFont("F1", 12).MoveText(72, 780);
            content.ShowGlyphs(font.Encode("fin", [new ShapedGlyph(glyph, 0, 2, 0.5, 0), new ShapedGlyph(face.GetGlyphId('n'), 2, 1, 0.5, 0)]).Ids).EndText();
            font.Write(writer);
            return content;
        });

        using var pdf = PdfDocument.Open(bytes);
        await Assert.That(pdf.GetPage(1).Letters.Select(letter => letter.Value)).IsEquivalentTo(["fi", "n"], CollectionOrdering.Matching);
    }

    private static List<ShapedGlyph> Glyphs(TrueTypeFile face, string text)
    {
        var glyphs = new List<ShapedGlyph>();
        new TrueTypeFontMetrics(face.Data.ToArray(), "Test").Shape(text, glyphs);
        return glyphs;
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

                content.ShowGlyphs(font.Encode(lines[i], Glyphs(face, lines[i])).Ids);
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
