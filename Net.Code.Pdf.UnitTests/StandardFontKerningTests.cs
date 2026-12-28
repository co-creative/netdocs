using System.Globalization;
using Net.Code.Pdf.Templating;
using Net.Code.Pdf.Templating.Rendering.Fonts;
using Net.Code.Pdf.Templating.Rendering.Fonts.Standard14;
using UglyToad.PdfPig;

namespace Net.Code.Pdf.UnitTests;

/// <summary>Kerning of Helvetica and Times with Adobe's pairs (openspec ligatures-and-standard-kerning).</summary>
public sealed class StandardFontKerningTests
{
    // The AFM files are embedded in PdfPig, which reads them too.
    private static string[] AfmLines(StandardFont font)
    {
        var assembly = System.Reflection.Assembly.Load("UglyToad.PdfPig.Fonts");
        var name = Standard14Metrics.Get(font).PostScriptName;
        using var stream = assembly.GetManifestResourceStream($"UglyToad.PdfPig.Fonts.Resources.AdobeFontMetrics.{name}.afm")!;
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd().Split('\n', StringSplitOptions.TrimEntries);
    }

    private static double Kerning(StandardFontMetrics metrics, string pair)
    {
        var glyphs = new List<ShapedGlyph>();
        metrics.Shape(pair, glyphs);
        return glyphs[0].Kerning;
    }

    [Test]
    [Arguments(StandardFont.Helvetica)]
    [Arguments(StandardFont.HelveticaBold)]
    [Arguments(StandardFont.HelveticaOblique)]
    [Arguments(StandardFont.HelveticaBoldOblique)]
    [Arguments(StandardFont.TimesRoman)]
    [Arguments(StandardFont.TimesBold)]
    [Arguments(StandardFont.TimesItalic)]
    [Arguments(StandardFont.TimesBoldItalic)]
    internal async Task EveryPairOfLetters_HasTheValueOfTheAfmFile(StandardFont font)
    {
        var expected = AfmLines(font)
            .Where(line => line.StartsWith("KPX ", StringComparison.Ordinal))
            .Select(line => line.Split(' '))
            .Where(fields => fields[1].Length == 1 && fields[2].Length == 1)
            .ToDictionary(fields => fields[1] + fields[2], fields => double.Parse(fields[3], CultureInfo.InvariantCulture) / 1000);
        var metrics = new StandardFontMetrics(font, kerned: true);
        const string letters = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz";

        await Assert.That(expected.Count > 100).IsTrue();
        var wrong = (from left in letters from right in letters let pair = $"{left}{right}" where Kerning(metrics, pair) != expected.GetValueOrDefault(pair) select pair).ToArray();
        await Assert.That(wrong).IsEmpty();
    }

    [Test]
    public async Task Punctuation_Accents_AndSpaces()
    {
        var helvetica = new StandardFontMetrics(StandardFont.Helvetica, kerned: true);

        await Assert.That(Kerning(helvetica, "T.")).IsEqualTo(-0.12);
        await Assert.That(Kerning(helvetica, "Té")).IsEqualTo(-0.12);
        await Assert.That(Kerning(helvetica, "A ")).IsEqualTo(0d);
        await Assert.That(Kerning(helvetica, " T")).IsEqualTo(0d);
        await Assert.That(Kerning(new StandardFontMetrics(StandardFont.Helvetica), "AV")).IsEqualTo(0d);
        await Assert.That(Kerning(new StandardFontMetrics(StandardFont.Courier, kerned: true), "AV")).IsEqualTo(0d);
    }

    [Test]
    [Arguments("Helvetica")]
    [Arguments("Times")]
    public async Task Pdf_SetsKernedLettersCloser_AndKeepsTheText(string fontName)
    {
        byte[] Render(string theme) => DocumentTemplate.Parse($"---\ntheme:\n  fontName: {fontName}\n  fontSize: 20\n{theme}---\nAVATAR (To)\n").Render(new { });
        using var kerned = PdfDocument.Open(Render("  kernStandardFonts: true\n"));
        using var plain = PdfDocument.Open(Render(string.Empty));
        var font = fontName == "Times" ? StandardFont.TimesRoman : StandardFont.Helvetica;

        const string text = "AVATAR (To)";
        static double Width(PdfDocument pdf) => pdf.GetPage(1).Letters[text.Length - 1].EndBaseLine.X - pdf.GetPage(1).Letters[0].StartBaseLine.X;

        await Assert.That(kerned.GetPage(1).Text).StartsWith(text, StringComparison.Ordinal);
        await Assert.That(Width(kerned)).IsEqualTo(new StandardFontMetrics(font, kerned: true).MeasureWidth(text, 20)).Within(0.02);
        await Assert.That(Width(plain)).IsEqualTo(new StandardFontMetrics(font).MeasureWidth(text, 20)).Within(0.02);
        await Assert.That(Width(kerned) < Width(plain) - 3).IsTrue();
        await Assert.That(Render("  kernStandardFonts: false\n").SequenceEqual(Render(string.Empty))).IsTrue();
    }
}
