using System.Buffers.Binary;
using Net.Code.Pdf.Templating;
using Net.Code.Pdf.Templating.Rendering.Fonts;
using Net.Code.Pdf.Templating.Rendering.Fonts.TrueType;
using Net.Code.Pdf.Templating.Rendering.Layout;
using UglyToad.PdfPig;

namespace Net.Code.Pdf.UnitTests;

/// <summary>
/// Pair kerning (openspec add-kerning): read from the font, and the same when a line is measured, in the PDF and in the
/// SVG pages. The expected values are what HarfBuzz gives for the same fonts.
/// </summary>
public sealed class KerningTests
{
    private static byte[] FontBytes(params string[] path) =>
        File.ReadAllBytes(TemplateRenderingIntegrationTests.ExamplePath("fonts", Path.Combine(path)));

    [Test]
    [Arguments("A", "V", -108)]
    [Arguments("T", "o", -244)]
    [Arguments("H", "H", 0)]
    [Arguments("\u0413", "\u0434", -390)]
    [Arguments("\u03A4", "\u03BF", -244)]
    public async Task Lato_HasThePairsOfItsGposTable(string left, string right, int expected)
    {
        var font = TrueTypeFile.Parse(FontBytes("Lato-Regular.ttf"));

        await Assert.That((int)font.GetKerning(left[0], right[0])).IsEqualTo(expected);
    }

    [Test]
    public async Task Space_AndFixedPitchFonts_HaveNoKerning()
    {
        var lato = TrueTypeFile.Parse(FontBytes("Lato-Regular.ttf"));
        var mono = TrueTypeFile.Parse(FontBytes("JetBrainsMono", "JetBrainsMono-Regular.ttf"));

        await Assert.That((int)lato.GetKerning('T', ' ')).IsEqualTo(0);
        await Assert.That((int)lato.GetKerning(' ', 'T')).IsEqualTo(0);
        await Assert.That((int)mono.GetKerning('A', 'V')).IsEqualTo(0);
    }

    [Test]
    public async Task DamagedGposTable_GivesNoKerning_AndTheFontStillWorks()
    {
        var bytes = FontBytes("Lato-Regular.ttf");
        int count = BinaryPrimitives.ReadUInt16BigEndian(bytes.AsSpan(4));
        for (var i = 0; i < count; i++)
        {
            var record = bytes.AsSpan(12 + (i * 16), 16);
            if (record[..4].SequenceEqual("GPOS"u8))
            {
                var offset = (int)BinaryPrimitives.ReadUInt32BigEndian(record[8..]);
                bytes.AsSpan(offset + 4, 6).Fill(0xFF);
            }
        }

        var font = new TrueTypeFontMetrics(bytes, "Damaged");

        await Assert.That(font.GetKerning('A', 'V')).IsEqualTo(0d);
        await Assert.That(font.MeasureWidth("AV", 10)).IsGreaterThan(0d);
    }

    [Test]
    public async Task WebFontSubset_HasTheSameKerning_InAKernTable()
    {
        const string characters = "AVTo. \u00e9";
        var font = TrueTypeFile.Parse(FontBytes("Lato-Regular.ttf"));

        var subset = TrueTypeFile.Parse(WebFontSubsetter.Subset(font, characters.Select(character => (int)character), "f1"));

        await Assert.That(subset.TryGetTable("GPOS", out _)).IsFalse();
        await Assert.That(subset.TryGetTable("kern", out _)).IsTrue();
        foreach (var left in characters)
        {
            foreach (var right in characters)
            {
                await Assert.That((int)subset.GetKerning(left, right)).IsEqualTo(font.GetKerning(left, right)).Because($"{left}{right}");
            }
        }
    }

    [Test]
    public async Task Pdf_SetsKernedLettersCloser_AndKeepsTheText()
    {
        var template = DocumentTemplate.Parse(
            "---\nfonts:\n  Lato:\n    regular: Lato-Regular.ttf\ntheme:\n  fontName: Lato\n  fontSize: 20\n---\nAVATAR To {{ name }}\n",
            new TemplateOptions { Assets = new InMemoryAssetProvider(new Dictionary<string, byte[]> { ["Lato-Regular.ttf"] = FontBytes("Lato-Regular.ttf") }) });

        using var pdf = PdfDocument.Open(template.Render(new { name = "Tove" }));

        var page = pdf.GetPage(1);
        await Assert.That(page.Text).Contains("AVATAR To Tove", StringComparison.Ordinal);
        var metrics = new TrueTypeFontMetrics(FontBytes("Lato-Regular.ttf"), "Lato");
        var letters = page.Letters.Take("AVATAR To Tove".Length).ToArray();
        await Assert.That(letters[^1].EndBaseLine.X - letters[0].StartBaseLine.X)
            .IsEqualTo(metrics.MeasureWidth("AVATAR To Tove", 20)).Within(0.02);
        await Assert.That(letters[1].StartBaseLine.X - letters[0].EndBaseLine.X)
            .IsEqualTo(metrics.GetKerning('A', 'V') * 20).Within(0.01);
        await Assert.That(metrics.GetKerning('A', 'V')).IsLessThan(0d);
    }

    [Test]
    public async Task LineBreaking_UsesTheKernedWidth_AcrossPiecesInOneFace()
    {
        var metrics = new TrueTypeFontMetrics(FontBytes("Lato-Regular.ttf"), "Lato");
        var width = metrics.MeasureWidth("AVAVAV", 10);
        StyledText[] pieces = [new("AVA", FontStyle.Regular), new("VAV", FontStyle.Regular)];

        var fits = TextLayouter.Layout(pieces, _ => metrics, 10, width, TextAlignment.Left);
        var broken = TextLayouter.Layout("AVAVAVAVAV", metrics, 10, width, TextAlignment.Left);

        var line = await Assert.That(fits).HasSingleItem();
        await Assert.That(line!.Overflow).IsFalse();
        await Assert.That(broken[0].Segments[0].Text).IsEqualTo("AVAVAV");
        await Assert.That(broken[0].Segments[0].Width).IsEqualTo(width).Within(1e-9);
    }
}
