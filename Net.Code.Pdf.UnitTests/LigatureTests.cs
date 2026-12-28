using System.Buffers.Binary;
using Net.Code.Pdf.Templating;
using Net.Code.Pdf.Templating.Rendering.Fonts;
using Net.Code.Pdf.Templating.Rendering.Fonts.TrueType;
using Net.Code.Pdf.Templating.Rendering.Layout;
using UglyToad.PdfPig;

namespace Net.Code.Pdf.UnitTests;

/// <summary>
/// Ligatures (openspec ligatures-and-standard-kerning): read from the font, and the same when a line is measured, in the PDF
/// and in the SVG pages. The expected glyphs are what HarfBuzz gives for the same fonts.
/// </summary>
public sealed class LigatureTests
{
    private static byte[] FontBytes(string path) =>
        File.ReadAllBytes(TemplateRenderingIntegrationTests.ExamplePath("fonts", Path.Combine(path.Split('/'))));

    private static TrueTypeFontMetrics Face(string path) => new TrueTypeFontMetrics(FontBytes(path), path).WithLigatures();

    private static List<ShapedGlyph> Shape(IFontMetrics metrics, string text)
    {
        var glyphs = new List<ShapedGlyph>();
        metrics.Shape(text, glyphs);
        return glyphs;
    }

    // "glyph:first character:advance with kerning", in font units, as the HarfBuzz reference writes it.
    private static string Describe(TrueTypeFontMetrics metrics, string text) => string.Join(' ', Shape(metrics, text)
        .Select(glyph => $"{glyph.Id}:{glyph.Start}:{Math.Round((glyph.Advance + glyph.Kerning) * metrics.Font.UnitsPerEm)}"));

    private static DocumentTemplate Template(string theme, string body) => DocumentTemplate.Parse(
        $"---\nfonts:\n  Lato:\n    regular: Lato-Regular.ttf\ntheme:\n  fontName: Lato\n  fontSize: 20\n{theme}---\n{body}\n",
        new TemplateOptions { Assets = new InMemoryAssetProvider(new Dictionary<string, byte[]> { ["Lato-Regular.ttf"] = FontBytes("Lato-Regular.ttf") }) });

    [Test]
    [Arguments("Lato-Regular.ttf", "office", "111:0:1112 76:1:1775 49:4:937 59:5:1056")]
    [Arguments("Lato-Regular.ttf", "fffi", "61:0:701 76:1:1775")]
    [Arguments("Lato-Regular.ttf", "AVfiV.", "3:0:1246 40:1:1300 67:2:1145 40:4:1207 314:5:472")]
    [Arguments("DMSerifDisplay/DMSerifDisplay-Regular.ttf", "office", "160:0:545 207:1:728 137:3:280 115:4:488 123:5:507")]
    [Arguments("DMSerifDisplay/DMSerifDisplay-Regular.ttf", "fffi", "207:0:687 209:2:582")]
    [Arguments("Fraunces/Fraunces9pt-Regular.ttf", "AVfiV.", "3:0:1355 24:1:1407 476:2:1343 24:4:1257 66:5:489")]
    [Arguments("IBMPlexSans/IBMPlexSans-Regular.ttf", "fffi", "10:0:324 10:1:324 223:2:567")]
    [Arguments("SourceSans3/SourceSans3-Regular.ttf", "office", "42:0:542 687:1:577 36:3:246 30:4:435 32:5:496")]
    public async Task Shaping_GivesTheGlyphsOfHarfBuzz(string font, string text, string expected)
    {
        await Assert.That(Describe(Face(font), text)).IsEqualTo(expected);
    }

    [Test]
    public async Task FixedPitchFonts_HaveNoLigatures()
    {
        await Assert.That(Face("JetBrainsMono/JetBrainsMono-Regular.ttf").Ligatures).IsNull();
    }

    [Test]
    public async Task DamagedGsubTable_GivesNoLigatures_AndTheFontStillWorks()
    {
        var original = FontBytes("Lato-Regular.ttf");
        int count = BinaryPrimitives.ReadUInt16BigEndian(original.AsSpan(4));
        var (offset, length) = Enumerable.Range(0, count)
            .Select(index => original.AsMemory(12 + (index * 16), 16))
            .Where(record => record.Span[..4].SequenceEqual("GSUB"u8))
            .Select(record => ((int)BinaryPrimitives.ReadUInt32BigEndian(record.Span[8..]), (int)BinaryPrimitives.ReadUInt32BigEndian(record.Span[12..])))
            .Single();
        var random = new Random(7);
        for (var round = 0; round < 200; round++)
        {
            var bytes = (byte[])original.Clone();
            for (var i = 0; i < 40; i++)
            {
                bytes[offset + random.Next(round % 2 == 0 ? 40 : length)] = (byte)random.Next(256);
            }

            var glyphs = Shape(new TrueTypeFontMetrics(bytes, "Damaged").WithLigatures(), "office");

            // Every character is there, in order, whatever the table says.
            await Assert.That(glyphs.Sum(glyph => glyph.Length)).IsEqualTo("office".Length);
        }

        original.AsSpan(offset + 4, 6).Fill(0xFF);
        await Assert.That(new TrueTypeFontMetrics(original, "Damaged").WithLigatures().Ligatures).IsNull();
    }

    [Test]
    public async Task Pdf_DrawsOneGlyph_AndKeepsTheLetters()
    {
        using var with = PdfDocument.Open(Template("  ligatures: true\n", "office").Render(new { }));
        using var without = PdfDocument.Open(Template(string.Empty, "office").Render(new { }));

        await Assert.That(with.GetPage(1).Letters.Take(4).Select(letter => letter.Value)).IsEquivalentTo(["o", "ffi", "c", "e"], CollectionOrdering.Matching);
        await Assert.That(with.GetPage(1).Text).StartsWith("office", StringComparison.Ordinal);
        await Assert.That(without.GetPage(1).Letters.Take(6).Select(letter => letter.Value)).IsEquivalentTo(["o", "f", "f", "i", "c", "e"], CollectionOrdering.Matching);
        var letters = with.GetPage(1).Letters;
        await Assert.That(letters[3].EndBaseLine.X - letters[0].StartBaseLine.X).IsEqualTo(Face("Lato-Regular.ttf").MeasureWidth("office", 20)).Within(0.02);
    }

    [Test]
    public async Task LettersInTwoStyles_AndCodeInTheSameFont_AreNotJoined_AndTheFontIsEmbeddedOnce()
    {
        var bytes = Template("  codeFontName: Lato\n  ligatures: true\n", "of*fi*ce `office` fi").Render(new { });
        using var pdf = PdfDocument.Open(bytes);

        var values = pdf.GetPage(1).Letters.Select(letter => letter.Value).Where(value => value.Length > 1).ToArray();

        // The emphasized "fi" and the last one; not "f" and "fi" together, and not the code.
        await Assert.That(values).IsEquivalentTo(["fi", "fi"], CollectionOrdering.Matching);
        await Assert.That(System.Text.Encoding.Latin1.GetString(bytes).Split("/Subtype /Type0").Length - 1).IsEqualTo(1);
    }

    [Test]
    public async Task ABreakInside_LeavesTheLettersOfEachLine()
    {
        var face = Face("Lato-Regular.ttf");
        StyledText[] word = [new("of\u00ADfice", FontStyle.Regular)];

        var whole = TextLayouter.Layout(word, _ => face, 10, 100, TextAlignment.Left);
        var broken = TextLayouter.Layout(word, _ => face, 10, face.MeasureWidth("office", 10) - 1, TextAlignment.Left);

        await Assert.That(whole.Single().Segments.Single().Width).IsEqualTo(face.MeasureWidth("office", 10)).Within(1e-9);
        await Assert.That(broken.Select(line => line.Segments.Single().Text)).IsEquivalentTo(["of-", "fice"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task WebFontSubset_ShapesAsTheFont()
    {
        var face = Face("Lato-Regular.ttf");
        const string text = "office AVfiV fjord ffb";
        var subset = WebFontSubsetter.Subset(face.Font, text.Select(character => (int)character), "f1", face.Ligatures);
        var plain = TrueTypeFile.Parse(WebFontSubsetter.Subset(face.Font, text.Select(character => (int)character), "f1"));

        var shaped = Shape(new TrueTypeFontMetrics(subset, "subset").WithLigatures(), text);

        await Assert.That(shaped.Select(glyph => (glyph.Start, glyph.Length, glyph.Advance, glyph.Kerning)))
            .IsEquivalentTo(Shape(face, text).Select(glyph => (glyph.Start, glyph.Length, glyph.Advance, glyph.Kerning)), CollectionOrdering.Matching);
        await Assert.That(plain.TryGetTable("GSUB", out _)).IsFalse();
    }
}
