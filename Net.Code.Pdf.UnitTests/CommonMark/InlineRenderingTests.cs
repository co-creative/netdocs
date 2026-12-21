using System.Globalization;
using System.Text.Json;
using Net.Code.Pdf.Templating;
using Net.Code.Pdf.Templating.Abstractions;
using Net.Code.Pdf.Templating.Assets;
using Net.Code.Pdf.Templating.Models;
using Net.Code.Pdf.Templating.Rendering;
using Net.Code.Pdf.Templating.Rendering.Archiving;
using Net.Code.Pdf.Templating.Rendering.Fonts;
using Net.Code.Pdf.Templating.Services;
using Net.Code.Pdf.Templating.Validation;
using UglyToad.PdfPig;

namespace Net.Code.Pdf.UnitTests.CommonMark;

/// <summary>
/// Inline Markdown through layout and the PDF writer (specs/pdf-rendering/spec.md, "Flowing text layout"): each piece in
/// its own face, code in the code font (<c>theme.codeFontName</c>, default Courier).
/// </summary>
public sealed class InlineRenderingTests
{
    private static DocumentTemplateSpec Bind(string frontMatter, string body, string json = "{}") =>
        new MarkdownTemplateDocumentCompiler($"---\ndocumentTitle: T\n{frontMatter}---\n{body}", "t.md")
            .Bind(JsonDocument.Parse(json).RootElement, new RecordReference(0, null), CultureInfo.InvariantCulture)
            .Spec;

    private static byte[] Render(DocumentTemplateSpec spec, IAssetProvider? assets = null) =>
        DocumentTemplateRenderer.RenderToBytes(
            spec,
            new AssetLoader(assets ?? new InMemoryAssetProvider([])),
            null,
            PdfArchiveOptions.None,
            CancellationToken.None);

    // The font of every word on page 1, by the word's text.
    private static Dictionary<string, string> WordFonts(byte[] pdfBytes)
    {
        using var pdf = PdfDocument.Open(pdfBytes);
        return pdf.GetPage(1).GetWords()
            .GroupBy(word => word.Text)
            .ToDictionary(group => group.Key, group => group.First().Letters[0].FontName ?? string.Empty);
    }

    [Test]
    public async Task MixedStyles_OneLine_EachPieceInItsFace()
    {
        var bytes = Render(Bind(string.Empty, "Total **due** in *30* days, see `ref`"));

        using (var pdf = PdfDocument.Open(bytes))
        {
            await Assert.That(pdf.GetPage(1).Text).StartsWith("Total due in 30 days, see ref1 / 1", StringComparison.Ordinal);
        }

        var fonts = WordFonts(bytes);
        await Assert.That(fonts["Total"]).EndsWith("Helvetica", StringComparison.Ordinal);
        await Assert.That(fonts["due"]).EndsWith("Helvetica-Bold", StringComparison.Ordinal);
        await Assert.That(fonts["30"]).EndsWith("Helvetica-Oblique", StringComparison.Ordinal);
        await Assert.That(fonts["ref"]).EndsWith("Courier", StringComparison.Ordinal);
    }

    [Test]
    public async Task CodeFontName_SetsTheCodeFamily_InTheParagraphsStyle()
    {
        var bytes = Render(Bind("theme:\n  codeFontName: Times\n", "**see `bold code`**"));

        var fonts = WordFonts(bytes);
        await Assert.That(fonts["see"]).EndsWith("Helvetica-Bold", StringComparison.Ordinal);
        await Assert.That(fonts["code"]).EndsWith("Times-Bold", StringComparison.Ordinal);
    }

    [Test]
    public async Task CodeFontName_Declared_IsEmbedded()
    {
        var lato = File.ReadAllBytes(TemplateRenderingIntegrationTests.ExamplePath("fonts", "Lato-Regular.ttf"));
        var spec = Bind("fonts:\n  Lato:\n    regular: Lato-Regular.ttf\ntheme:\n  codeFontName: Lato\n", "text `code`");

        var fonts = WordFonts(Render(spec, new InMemoryAssetProvider([new KeyValuePair<string, byte[]>("Lato-Regular.ttf", lato)])));

        await Assert.That(fonts["text"]).EndsWith("Helvetica", StringComparison.Ordinal);
        await Assert.That(fonts["code"]).Contains("Lato", StringComparison.Ordinal);
    }

    [Test]
    public async Task BodyAndCodeInTheSameStandardFont_AreOneFontInThePdf()
    {
        var bytes = Render(Bind("theme:\n  fontName: Courier\n", "plain `code`"));

        using var pdf = PdfDocument.Open(bytes);
        await Assert.That(pdf.GetPage(1).Letters.Select(letter => letter.FontName).Distinct()).HasSingleItem();
    }

    [Test]
    public async Task UnknownCodeFontName_FailsNamingTheKey()
    {
        var errors = DocumentTemplateSpecValidator.ValidateFonts(new DocumentThemeSpec { CodeFontName = "Nope" }, []);

        await Assert.That(errors).Contains(error => error.StartsWith("theme.codeFontName 'Nope'", StringComparison.Ordinal));
    }

    [Test]
    public async Task CodeText_IsCheckedAgainstTheCodeFamily()
    {
        var spec = new DocumentTemplateSpec
        {
            Fonts = [new DocumentFontFamilySpec { Name = "Lato", Regular = "Lato-Regular.ttf" }],
            Theme = new DocumentThemeSpec { FontName = "Lato" },
            Blocks =
            [
                new DocumentBlockSpec
                {
                    Type = DocumentBlockTypes.Paragraph,
                    Text = "ok Ł",
                    Spans = [new DocumentSpanSpec { Text = "ok " }, new DocumentSpanSpec { Text = "Ł", Code = true }]
                }
            ]
        };

        var error = await Assert.That(DocumentTemplateSpecValidator.ValidateRecord(spec)).HasSingleItem();

        await Assert.That(error).Contains("U+0141", StringComparison.Ordinal);
        await Assert.That(error).Contains("theme.codeFontName", StringComparison.Ordinal);
    }

    [Test]
    [Arguments(true, null, true)]
    [Arguments(true, "Lato", false)]
    [Arguments(false, null, false)]
    public async Task Archiving_CodeInAStandardCodeFont_Fails(bool usesCode, string? codeFontName, bool fails)
    {
        var fonts = new[] { new DocumentFontFamilySpec { Name = "Lato", Regular = "Lato-Regular.ttf" } };
        var theme = new DocumentThemeSpec { FontName = "Lato", CodeFontName = codeFontName };

        var errors = ArchivingValidator.ValidateFonts(PdfConformance.PdfA2B, theme, fonts, usesCode);

        await Assert.That(errors.Count == 1).IsEqualTo(fails);
        foreach (var error in errors)
        {
            await Assert.That(error).Contains("theme.codeFontName", StringComparison.Ordinal);
        }
    }

    [Test]
    public async Task LinkAcrossALineBreak_OneAnnotationPerLine_SameUri_InTheAccentColour()
    {
        var words = string.Join(' ', Enumerable.Repeat("terms", 20));
        var bytes = Render(Bind(string.Empty, $"Read [the {words}](https://example.com/terms?a=1&b=2) now."));

        using var pdf = PdfDocument.Open(bytes);
        var page = pdf.GetPage(1);
        var links = page.GetHyperlinks();
        await Assert.That(links.Count).IsEqualTo(2);
        foreach (var link in links)
        {
            await Assert.That(link.Uri).IsEqualTo("https://example.com/terms?a=1&b=2");
        }
        await Assert.That(links[0].Bounds.Bottom > links[1].Bounds.Top - 0.01).IsTrue().Because("The second link part is below the first.");
        foreach (var link in links)
        {
            await Assert.That((int)link.Annotation.Flags).IsEqualTo(4);
        }
        await Assert.That(links[0].Text).StartsWith("the terms", StringComparison.Ordinal);

        var read = page.GetWords().First(word => word.Text == "Read").Letters[0].Color.ToRGBValues();
        var the = page.GetWords().First(word => word.Text == "the").Letters[0].Color.ToRGBValues();
        await Assert.That((read.r, read.g, read.b)).IsEqualTo((0d, 0d, 0d));
        await Assert.That((Math.Round(the.r, 3), Math.Round(the.g, 3), Math.Round(the.b, 3))).IsEqualTo((17 / 255d, 85 / 255d, 143 / 255d), new RoundedTupleComparer());
    }

    [Test]
    public async Task LinkWithNonAsciiCharacters_IsWrittenAsAPercentEncodedAsciiUri()
    {
        var bytes = Render(Bind(string.Empty, "[café]({{ url }})", """{ "url": "https://example.com/café menu" }"""));

        using var pdf = PdfDocument.Open(bytes);
        await Assert.That((await Assert.That(pdf.GetPage(1).GetHyperlinks()).HasSingleItem()).Uri).IsEqualTo("https://example.com/caf%C3%A9%20menu");
    }

    [Test]
    public async Task LinkLongerThanTheLimit_FailsNamingTheRecord()
    {
        var url = "https://example.com/" + new string('a', MarkdownTemplateDocumentCompiler.MaxLinkLength);

        var error = Assert.ThrowsExactly<DocumentTemplateException>(() => Bind(string.Empty, "[x]({{ url }})", JsonSerializer.Serialize(new { url })));

        await Assert.That(error.Message).Contains("at most", StringComparison.Ordinal);
        await Assert.That(error.Record).IsEqualTo("1");
    }

    private sealed class RoundedTupleComparer : IEqualityComparer<(double, double, double)>
    {
        public bool Equals((double, double, double) x, (double, double, double) y) =>
            Math.Abs(x.Item1 - y.Item1) < 0.005 && Math.Abs(x.Item2 - y.Item2) < 0.005 && Math.Abs(x.Item3 - y.Item3) < 0.005;

        public int GetHashCode((double, double, double) obj) => 0;
    }
}
