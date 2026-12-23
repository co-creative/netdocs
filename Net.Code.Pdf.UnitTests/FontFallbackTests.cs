using Net.Code.Pdf.Templating;
using Net.Code.Pdf.Templating.Abstractions;
using Net.Code.Pdf.Templating.Assets;
using Net.Code.Pdf.Templating.Rendering.Fonts;
using Net.Code.Pdf.Templating.Rendering.Layout;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Content;

namespace Net.Code.Pdf.UnitTests;

/// <summary>
/// Font fallback (issue #4, openspec add-font-fallback): a character the face of its text lacks is set in the first
/// family of <c>theme.fallbackFonts</c> that has it. Fraunces has no subscript digits and no arrows; IBM Plex Sans has.
/// </summary>
public sealed class FontFallbackTests
{
    private const string Fonts = """
        fonts:
          Fraunces:
            regular: Fraunces/Fraunces9pt-Regular.ttf
            italic: Fraunces/Fraunces9pt-Italic.ttf
            bold: Fraunces/Fraunces9pt-SemiBold.ttf
          IBM Plex Sans:
            regular: IBMPlexSans/IBMPlexSans-Regular.ttf
            italic: IBMPlexSans/IBMPlexSans-Italic.ttf
            bold: IBMPlexSans/IBMPlexSans-SemiBold.ttf
        """;

    private static readonly TemplateOptions Options = new()
    {
        Assets = new DirectoryAssetProvider(Path.Combine(Path.GetDirectoryName(TemplateRenderingIntegrationTests.ExamplePath("x"))!, "fonts")),
    };

    private static string Template(string body, string theme = "  fontName: Fraunces\n  fallbackFonts: [IBM Plex Sans]") =>
        $"---\n{Fonts}\ntheme:\n{theme}\n---\n{body}\n";

    private static byte[] Render(string template, object? data = null) =>
        DocumentTemplate.Parse(template, Options).Render(data ?? new { });

    private static List<Letter> Letters(byte[] pdf)
    {
        using var document = PdfDocument.Open(pdf);
        return [.. document.GetPages().SelectMany(page => page.Letters)];
    }

    private static string FontOf(IEnumerable<Letter> letters, string value) =>
        letters.First(letter => letter.Value == value).FontName ?? string.Empty;

    [Test]
    public async Task MissingCharacter_IsSetInTheFallbackFont()
    {
        var pdf = Render(Template("Emissions of CO\u2082 \u2248 3 t \u2192 less."));

        using var document = PdfDocument.Open(pdf);
        var page = document.GetPage(1);
        await Assert.That(page.Text).Contains("CO\u2082 \u2248 3 t \u2192 less.", StringComparison.Ordinal);
        await Assert.That(FontOf(page.Letters, "\u2082")).Contains("IBMPlexSans", StringComparison.Ordinal);
        await Assert.That(FontOf(page.Letters, "\u2192")).Contains("IBMPlexSans", StringComparison.Ordinal);
        // Fraunces has ≈: it stays in the body font, and so do the other characters.
        await Assert.That(FontOf(page.Letters, "\u2248")).Contains("Fraunces", StringComparison.Ordinal);
        await Assert.That(FontOf(page.Letters, "O")).Contains("Fraunces", StringComparison.Ordinal);
    }

    [Test]
    public async Task Fallback_KeepsBoldAndItalic()
    {
        var letters = Letters(Render(Template("**CO\u2082** and *H\u2082O*")));

        var subscripts = letters.Where(letter => letter.Value == "\u2082").Select(letter => letter.FontName).ToArray();
        await Assert.That(subscripts[0]).Contains("IBMPlexSans-SmBld", StringComparison.Ordinal);
        await Assert.That(subscripts[1]).Contains("IBMPlexSans-Italic", StringComparison.Ordinal);
    }

    [Test]
    public async Task Fallback_HoldsForHeadingsTheTableOfContentsTheHeaderTablesAndCode()
    {
        var template = Template(
            ":::toc\n:::\n\n# Cutting CO\u2082\n\nText.\n\n| Gas | Share |\n|---|---|\n| CO\u2082 | 76 % |\n\n```\nin \u2192 out\n```",
            "  fontName: Fraunces\n  fallbackFonts: [IBM Plex Sans]\n  headerText: \"{h1}\"");

        var pdf = Render(template);

        using var document = PdfDocument.Open(pdf);
        var text = string.Join("\n", document.GetPages().Select(page => page.Text));
        // The table of contents, the heading, the header (twice: one page) and the table cell all have the subscript.
        await Assert.That(text.Split('\u2082').Length - 1).IsGreaterThanOrEqualTo(4);
        await Assert.That(text).Contains("in \u2192 out", StringComparison.Ordinal);
        var plex = document.GetPages().SelectMany(page => page.Letters).Where(letter => letter.Value is "\u2082" or "\u2192");
        await Assert.That(plex.All(letter => (letter.FontName ?? string.Empty).Contains("IBMPlexSans", StringComparison.Ordinal))).IsTrue();
    }

    [Test]
    public async Task StandardBodyFont_WithFallbacks_AcceptsCharactersOutsideWinAnsi()
    {
        var template = Template("About \u2248 3 and \u0141\u00f3d\u017a.", "  fallbackFonts: [IBM Plex Sans]");

        var letters = Letters(Render(template));

        await Assert.That(FontOf(letters, "\u2248")).Contains("IBMPlexSans", StringComparison.Ordinal);
        await Assert.That(FontOf(letters, "\u0141")).Contains("IBMPlexSans", StringComparison.Ordinal);
        await Assert.That(FontOf(letters, "A")).Contains("Helvetica", StringComparison.Ordinal);

        // Without fallbacks the standard font's limit is still checked before rendering.
        var plain = Template("About \u2248 3.", "  fontSize: 10");
        var exception = Assert.ThrowsExactly<DocumentTemplateException>(() => Render(plain));
        await Assert.That(exception.Message).Contains("standard font", StringComparison.Ordinal);
    }

    [Test]
    public async Task CharacterNoFontHas_FailsWithTheLineAndTheDataPath()
    {
        var template = Template("Name: {{ name }}");

        var exception = Assert.ThrowsExactly<DocumentTemplateException>(() => Render(template, new { name = "\u4e2d" }));

        await Assert.That(exception.Message).Contains("'name'", StringComparison.Ordinal);
        await Assert.That(exception.Message).Contains("line 15", StringComparison.Ordinal);
        await Assert.That(exception.Message).Contains("theme.fallbackFonts", StringComparison.Ordinal);
    }

    [Test]
    public async Task WithoutFallbacks_AMissingCharacterStillFails()
    {
        var template = Template("CO\u2082", "  fontName: Fraunces");

        var exception = Assert.ThrowsExactly<DocumentTemplateException>(() => Render(template));

        await Assert.That(exception.Message).Contains("has no glyph for '\u2082'", StringComparison.Ordinal);
    }

    [Test]
    public async Task FallbackGlyph_DoesNotMoveTheLines()
    {
        static double[] Baselines(byte[] pdf, string word) =>
            [.. Letters(pdf).Where(letter => letter.Value == word).Select(letter => Math.Round(letter.StartBaseLine.Y, 3))];

        var words = string.Join(' ', Enumerable.Repeat("word", 40));
        var with = Render(Template($"CO\u2082 {words} Z"));
        var without = Render(Template($"CO2 {words} Z"));

        await Assert.That(Baselines(with, "Z")).IsEquivalentTo(Baselines(without, "Z"), CollectionOrdering.Matching);
    }

    [Test]
    public async Task SplitByFace_KeepsSpacesAndSoftHyphensInTheirFace()
    {
        // The face writes letters only; everything else would come from the fallback, but invisible characters stay.
        var pieces = TextLayouter.SplitByFace(
            [new StyledText("a\u00AD b\u2082 c", FontStyle.Regular)],
            _ => new LettersOnly(),
            (style, _) => style with { Fallback = 1 });

        await Assert.That(pieces.Select(piece => (piece.Text, piece.Style.Fallback))).IsEquivalentTo(
            [("a\u00AD b", 0), ("\u2082", 1), (" c", 0)],
            CollectionOrdering.Matching);
    }

    private sealed class LettersOnly : IFontMetrics
    {
        public string DisplayName => "Letters";

        public double Ascent => 0.8;

        public double Descent => -0.2;

        public double LineGap => 0;

        public bool CanRender(int codePoint) => codePoint is >= 'a' and <= 'z';

        public double GetAdvanceWidth(int codePoint) => 0.5;
    }

    [Test]
    public async Task Rendering_IsDeterministic()
    {
        var template = Template("CO\u2082 \u2192 H\u2082O");

        await Assert.That(Render(template)).IsEquivalentTo(Render(template), CollectionOrdering.Matching);
    }

    [Test]
    public async Task SvgPages_WriteTheFallbackFace()
    {
        var pages = await DocumentTemplate.Parse(Template("CO\u2082"), Options).RenderSvgPagesAsync(new { }, cancellationToken: TestContext.Current!.Execution.CancellationToken);

        await Assert.That(pages[0].Split("@font-face", StringSplitOptions.None).Length - 1).IsEqualTo(2);
        await Assert.That(pages[0]).Contains(">\u2082</text>", StringComparison.Ordinal);
    }

    [Test]
    [Arguments("[Missing]", "theme.fallbackFonts[0] 'Missing'")]
    [Arguments("[IBM Plex Sans, Times]", "theme.fallbackFonts[1] 'Times'")]
    public async Task FallbackThatIsNotDeclared_FailsValidation(string list, string expected)
    {
        var template = Template("Text", $"  fallbackFonts: {list}");

        var exception = Assert.ThrowsExactly<DocumentTemplateException>(() => DocumentTemplate.Parse(template, Options));

        await Assert.That(exception.Message).Contains(expected, StringComparison.Ordinal);
    }

    [Test]
    [Arguments("IBM Plex Sans")]
    [Arguments("[\"IBM Plex Sans\"]")]
    [Arguments("['IBM Plex Sans', Fraunces]")]
    public async Task FallbackList_TakesOneNameOrAList(string list)
    {
        var letters = Letters(Render(Template("CO\u2082", $"  fallbackFonts: {list}")));

        await Assert.That(FontOf(letters, "\u2082")).Contains("IBMPlexSans", StringComparison.Ordinal);
    }

    [Test]
    public async Task EmptyNameInTheList_FailsParsing()
    {
        var exception = Assert.ThrowsExactly<DocumentTemplateException>(() => DocumentTemplate.Parse(Template("Text", "  fallbackFonts: [A, ]"), Options));

        await Assert.That(exception.Message).Contains("theme.fallbackFonts takes a list of font family names", StringComparison.Ordinal);
    }
}
