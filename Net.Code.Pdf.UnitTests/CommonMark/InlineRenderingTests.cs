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
        new MarkdownTemplateDocumentCompiler($"---\ndocumentTitle: T\n{frontMatter}---\n{body}", "t.md", commonMarkBody: true)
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

    [Fact]
    public void MixedStyles_OneLine_EachPieceInItsFace()
    {
        var bytes = Render(Bind(string.Empty, "Total **due** in *30* days, see `ref`"));

        using (var pdf = PdfDocument.Open(bytes))
        {
            Assert.StartsWith("Total due in 30 days, see ref1 / 1", pdf.GetPage(1).Text, StringComparison.Ordinal);
        }

        var fonts = WordFonts(bytes);
        Assert.EndsWith("Helvetica", fonts["Total"], StringComparison.Ordinal);
        Assert.EndsWith("Helvetica-Bold", fonts["due"], StringComparison.Ordinal);
        Assert.EndsWith("Helvetica-Oblique", fonts["30"], StringComparison.Ordinal);
        Assert.EndsWith("Courier", fonts["ref"], StringComparison.Ordinal);
    }

    [Fact]
    public void CodeFontName_SetsTheCodeFamily_InTheParagraphsStyle()
    {
        var bytes = Render(Bind("theme:\n  codeFontName: Times\n", "**see `bold code`**"));

        var fonts = WordFonts(bytes);
        Assert.EndsWith("Helvetica-Bold", fonts["see"], StringComparison.Ordinal);
        Assert.EndsWith("Times-Bold", fonts["code"], StringComparison.Ordinal);
    }

    [Fact]
    public void CodeFontName_Declared_IsEmbedded()
    {
        var lato = File.ReadAllBytes(TemplateRenderingIntegrationTests.ExamplePath("fonts", "Lato-Regular.ttf"));
        var spec = Bind("fonts:\n  Lato:\n    regular: Lato-Regular.ttf\ntheme:\n  codeFontName: Lato\n", "text `code`");

        var fonts = WordFonts(Render(spec, new InMemoryAssetProvider([new KeyValuePair<string, byte[]>("Lato-Regular.ttf", lato)])));

        Assert.EndsWith("Helvetica", fonts["text"], StringComparison.Ordinal);
        Assert.Contains("Lato", fonts["code"], StringComparison.Ordinal);
    }

    [Fact]
    public void BodyAndCodeInTheSameStandardFont_AreOneFontInThePdf()
    {
        var bytes = Render(Bind("theme:\n  fontName: Courier\n", "plain `code`"));

        using var pdf = PdfDocument.Open(bytes);
        Assert.Single(pdf.GetPage(1).Letters.Select(letter => letter.FontName).Distinct());
    }

    [Fact]
    public void UnknownCodeFontName_FailsNamingTheKey()
    {
        var errors = DocumentTemplateSpecValidator.ValidateFonts(new DocumentThemeSpec { CodeFontName = "Nope" }, []);

        Assert.Contains(errors, error => error.StartsWith("theme.codeFontName 'Nope'", StringComparison.Ordinal));
    }

    [Fact]
    public void CodeText_IsCheckedAgainstTheCodeFamily()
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

        var error = Assert.Single(DocumentTemplateSpecValidator.ValidateRecord(spec));

        Assert.Contains("U+0141", error, StringComparison.Ordinal);
        Assert.Contains("theme.codeFontName", error, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(true, null, true)]
    [InlineData(true, "Lato", false)]
    [InlineData(false, null, false)]
    public void Archiving_CodeInAStandardCodeFont_Fails(bool usesCode, string? codeFontName, bool fails)
    {
        var fonts = new[] { new DocumentFontFamilySpec { Name = "Lato", Regular = "Lato-Regular.ttf" } };
        var theme = new DocumentThemeSpec { FontName = "Lato", CodeFontName = codeFontName };

        var errors = ArchivingValidator.ValidateFonts(PdfConformance.PdfA2B, theme, fonts, usesCode);

        Assert.Equal(fails, errors.Count == 1);
        Assert.All(errors, error => Assert.Contains("theme.codeFontName", error, StringComparison.Ordinal));
    }

    [Fact]
    public void LinkAcrossALineBreak_OneAnnotationPerLine_SameUri_InTheAccentColour()
    {
        var words = string.Join(' ', Enumerable.Repeat("terms", 20));
        var bytes = Render(Bind(string.Empty, $"Read [the {words}](https://example.com/terms?a=1&b=2) now."));

        using var pdf = PdfDocument.Open(bytes);
        var page = pdf.GetPage(1);
        var links = page.GetHyperlinks();
        Assert.Equal(2, links.Count);
        Assert.All(links, link => Assert.Equal("https://example.com/terms?a=1&b=2", link.Uri));
        Assert.True(links[0].Bounds.Bottom > links[1].Bounds.Top - 0.01, "The second link part is below the first.");
        Assert.All(links, link => Assert.Equal(4, (int)link.Annotation.Flags));
        Assert.StartsWith("the terms", links[0].Text, StringComparison.Ordinal);

        var read = page.GetWords().First(word => word.Text == "Read").Letters[0].Color.ToRGBValues();
        var the = page.GetWords().First(word => word.Text == "the").Letters[0].Color.ToRGBValues();
        Assert.Equal((0d, 0d, 0d), (read.r, read.g, read.b));
        Assert.Equal((17 / 255d, 85 / 255d, 143 / 255d), (Math.Round(the.r, 3), Math.Round(the.g, 3), Math.Round(the.b, 3)), new RoundedTupleComparer());
    }

    [Fact]
    public void LinkWithNonAsciiCharacters_IsWrittenAsAPercentEncodedAsciiUri()
    {
        var bytes = Render(Bind(string.Empty, "[café]({{ url }})", """{ "url": "https://example.com/café menu" }"""));

        using var pdf = PdfDocument.Open(bytes);
        Assert.Equal("https://example.com/caf%C3%A9%20menu", Assert.Single(pdf.GetPage(1).GetHyperlinks()).Uri);
    }

    [Fact]
    public void LinkLongerThanTheLimit_FailsNamingTheRecord()
    {
        var url = "https://example.com/" + new string('a', MarkdownTemplateDocumentCompiler.MaxLinkLength);

        var error = Assert.Throws<DocumentTemplateException>(() => Bind(string.Empty, "[x]({{ url }})", JsonSerializer.Serialize(new { url })));

        Assert.Contains("at most", error.Message, StringComparison.Ordinal);
        Assert.Equal("1", error.Record);
    }

    private sealed class RoundedTupleComparer : IEqualityComparer<(double, double, double)>
    {
        public bool Equals((double, double, double) x, (double, double, double) y) =>
            Math.Abs(x.Item1 - y.Item1) < 0.005 && Math.Abs(x.Item2 - y.Item2) < 0.005 && Math.Abs(x.Item3 - y.Item3) < 0.005;

        public int GetHashCode((double, double, double) obj) => 0;
    }
}
