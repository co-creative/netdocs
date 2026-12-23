using System.Globalization;
using System.Text.Json;
using Net.Code.Pdf.Templating;
using Net.Code.Pdf.Templating.Abstractions;
using Net.Code.Pdf.Templating.Assets;
using Net.Code.Pdf.Templating.Rendering.Fonts;
using Net.Code.Pdf.Templating.Rendering.Images;
using Net.Code.Pdf.Templating.Rendering.Layout;
using Net.Code.Pdf.Templating.Services;

namespace Net.Code.Pdf.UnitTests;

/// <summary>
/// Book page furniture (issue #4, openspec add-book-page-furniture): running headers, pages without bands, facing
/// pages and right-hand chapter openings.
/// </summary>
public sealed class BookPageFurnitureTests
{
    private const double Cm = 72d / 2.54d;

    private const string PageBreak = "\n\n:::pageBreak\n:::\n\n";

    private static LaidOutDocument Layout(string body, string frontMatter = "documentTitle: T")
    {
        var spec = new MarkdownTemplateDocumentCompiler($"---\n{frontMatter}\n---\n{body}", "t.md")
            .Bind(JsonDocument.Parse("{}").RootElement, new RecordReference(0, null), CultureInfo.InvariantCulture)
            .Spec;
        return LayoutEngine.Layout(spec, new FixedResources(), TestContext.Current!.Execution.CancellationToken);
    }

    // The text of a page's header or footer band ("" when it has none).
    private static string Band(LaidOutPage page, LayoutBlockKind kind) =>
        string.Join(" | ", page.Blocks.Where(block => block.Kind == kind).SelectMany(block => block.Items).OfType<TextRun>().Select(run => run.Text));

    private static string Header(LaidOutPage page) => Band(page, LayoutBlockKind.Header);

    private static string Footer(LaidOutPage page) => Band(page, LayoutBlockKind.Footer);

    private static TextRun[] BodyRuns(LaidOutPage page) =>
        page.Items.OfType<TextRun>().Where(run => Math.Abs(run.FontSize - LayoutEngine.BandFontSize) > 1e-6).ToArray();

    // --- Running headers -----------------------------------------------------------------------------------------

    [Test]
    public async Task HeaderH1_ShowsTheChapterOfEachPage()
    {
        var document = Layout(
            "# Paper\n\nOne." + PageBreak + "Two.\n\n# Ink\n\nThree." + PageBreak + "Four.",
            "theme:\n  headerText: \"{h1}\"");

        // A page shows the first chapter that starts on it, else the chapter it continues.
        await Assert.That(document.Pages.Select(Header)).IsEquivalentTo(["Paper", "Ink", "Ink"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task HeaderH2_IsClearedByANewChapter()
    {
        var document = Layout(
            "# One\n\n## Woodblocks\n\nText." + PageBreak + "More." + PageBreak + "# Two\n\nNo section yet.",
            "theme:\n  headerText: \"{h1} - {h2}\"");

        await Assert.That(document.Pages.Select(Header)).IsEquivalentTo(["One - Woodblocks", "One - Woodblocks", "Two -"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task PageNumber_CanMoveToTheHeader()
    {
        var document = Layout(
            "# Paper\n\nOne." + PageBreak + "Two.",
            "theme:\n  headerText: \"{h1} · {page} of {pages}\"\n  pageNumberText: \"\"");

        await Assert.That(document.Pages.Select(Header)).IsEquivalentTo(["Paper · 1 of 2", "Paper · 2 of 2"], CollectionOrdering.Matching);
        await Assert.That(document.Pages.Select(Footer)).IsEquivalentTo(["", ""], CollectionOrdering.Matching);
    }

    [Test]
    public async Task RunningHeader_ShortensALongTitle_SoTheBodyKeepsItsTop()
    {
        var longTitle = string.Join(' ', Enumerable.Repeat("A very long chapter title", 8));
        var plain = Layout("Text.", "theme:\n  headerText: \"Fixed\"");
        var document = Layout($"# {longTitle}\n\nText." + PageBreak + "# Short\n\nText.", "theme:\n  headerText: \"{h1}\"");

        // One header line, as for a fixed one-line header: the body starts at the same height.
        var top = BodyRuns(plain.Pages[0]).Min(run => run.LineTop);
        foreach (var page in document.Pages)
        {
            await Assert.That(Math.Round(BodyRuns(page).Min(run => run.LineTop), 4)).IsEqualTo(Math.Round(top, 4));
        }

        var header = Header(document.Pages[0]);
        await Assert.That(header).EndsWith("\u2026");
        await Assert.That(longTitle).StartsWith(header.TrimEnd('\u2026'));
        await Assert.That(Header(document.Pages[1])).IsEqualTo("Short");
    }

    [Test]
    public async Task HeaderWithoutTokens_IsUnchanged()
    {
        var document = Layout("# Paper\n\nOne.", "theme:\n  headerText: \"Paper, Ink and Type\"");

        await Assert.That(Header(document.Pages[0])).IsEqualTo("Paper, Ink and Type");
    }

    // --- Pages without bands -------------------------------------------------------------------------------------

    [Test]
    public async Task PageDirective_FooterFalse_LeavesThePageNumberOutAndKeepsCounting()
    {
        var document = Layout(":::page footer=false\n:::\n\n# Title" + PageBreak + "Text.", "theme:\n  footerText: \"A book\"");

        await Assert.That(Footer(document.Pages[0])).IsEqualTo(string.Empty);
        await Assert.That(Footer(document.Pages[1])).IsEqualTo("A book | 2 / 2");
    }

    [Test]
    public async Task PageDirective_PageNumberFalse_KeepsTheFooterText()
    {
        var document = Layout("Text.\n\n:::page pageNumber=false\n:::", "theme:\n  footerText: \"A book\"");

        await Assert.That(Footer(document.Pages[0])).IsEqualTo("A book");
    }

    [Test]
    public async Task PageDirective_HeaderFalse_AppliesToThePageItIsOn()
    {
        var document = Layout(
            "# One\n\nText." + PageBreak + ":::page header=false\n:::\n\n# Two\n\nText.",
            "theme:\n  headerText: \"{h1}\"");

        await Assert.That(document.Pages.Select(Header)).IsEquivalentTo(["One", ""], CollectionOrdering.Matching);
    }

    [Test]
    public async Task PageDirective_DoesNotSeparateAHeadingFromItsParagraph()
    {
        // Wherever the heading falls near the bottom of page 1, the paragraph after the :::page stays with it.
        for (var space = 22.0; space < 26; space += 0.1)
        {
            var spacer = $":::spacer spacingCm={space.ToString("0.0", CultureInfo.InvariantCulture)}\n:::\n\n";
            var document = Layout(spacer + "## Kept\n\n:::page header=false\n:::\n\nThe paragraph.");

            int PageOf(string text) => document.Pages.Single(page => page.Items.OfType<TextRun>().Any(run => run.Text.StartsWith(text, StringComparison.Ordinal))).Number;
            await Assert.That(PageOf("Kept")).IsEqualTo(PageOf("The"));
        }
    }

    // --- Facing pages --------------------------------------------------------------------------------------------

    private const string Facing = "page:\n  facingPages: true\n  marginLeftCm: 2.5\n  marginRightCm: 1.5";

    [Test]
    public async Task FacingPages_MirrorTheMarginsOnEvenPages()
    {
        var document = Layout("One." + PageBreak + "Two." + PageBreak + "Three.", Facing);

        var lefts = document.Pages.Select(page => Math.Round(BodyRuns(page).Min(run => run.X) / Cm, 4)).ToArray();
        await Assert.That(lefts).IsEquivalentTo([2.5, 1.5, 2.5], CollectionOrdering.Matching);

        // The page number stays centred on the text block.
        var numbers = document.Pages.Select(page => page.Items.OfType<TextRun>().Single(run => run.FontSize == LayoutEngine.BandFontSize)).ToArray();
        await Assert.That(Math.Round((numbers[0].X - numbers[1].X) / Cm, 4)).IsEqualTo(1);
    }

    [Test]
    public async Task FacingPages_MoveABlockSplitOverTwoPages_AndItsReportBoxes()
    {
        var text = string.Join(' ', Enumerable.Repeat("A line of text that goes on and on.", 200));
        var document = Layout($"> {text}", Facing + "\nstyles:\n  quote: { background: \"#EEEEEE\" }");

        await Assert.That(document.Pages.Count).IsGreaterThan(1);
        var boxes = document.Pages.Take(2).Select(page => page.Items.OfType<RectangleItem>().Single()).ToArray();
        await Assert.That(Math.Round((boxes[0].X - boxes[1].X) / Cm, 4)).IsEqualTo(1);
        var parts = document.Pages.Take(2).Select(page => page.Blocks.Single(block => block.Kind == LayoutBlockKind.Quote)).ToArray();
        await Assert.That(Math.Round((parts[0].Box.X - parts[1].Box.X) / Cm, 4)).IsEqualTo(1);
        var runs = document.Pages.Take(2).Select(page => BodyRuns(page).Min(run => run.X)).ToArray();
        await Assert.That(Math.Round((runs[0] - runs[1]) / Cm, 4)).IsEqualTo(1);
    }

    [Test]
    public async Task FacingPages_KeepPositionedBlocksInPageCoordinates()
    {
        var document = Layout("One." + PageBreak + ":::paragraph left=1 top=5\nStamp\n:::\n\nTwo.", Facing);

        var stamp = document.Pages[1].Items.OfType<TextRun>().Single(run => run.Text == "Stamp");
        await Assert.That(Math.Round(stamp.X / Cm, 4)).IsEqualTo(1);
    }

    [Test]
    public async Task FacingPages_Off_KeepTheSameMarginsOnEveryPage()
    {
        var document = Layout("One." + PageBreak + "Two.", "page:\n  marginLeftCm: 2.5\n  marginRightCm: 1.5");

        await Assert.That(document.Pages.Select(page => Math.Round(BodyRuns(page).Min(run => run.X) / Cm, 4)).Distinct()).HasSingleItem();
    }

    // --- Right-hand chapters -------------------------------------------------------------------------------------

    [Test]
    public async Task PageBreakSideRight_AddsABlankPageWhenTheNextPageIsEven()
    {
        var document = Layout("Title.\n\n:::pageBreak side=right\n:::\n\n# One\n\nText.", "theme:\n  headerText: \"A book\"");

        await Assert.That(document.Pages.Count).IsEqualTo(3);
        await Assert.That(document.Pages[1].Items).IsEmpty();
        await Assert.That(document.Pages[2].Items.OfType<TextRun>().Any(run => run.Text == "One")).IsTrue();
        await Assert.That(Footer(document.Pages[2])).IsEqualTo("3 / 3");
    }

    [Test]
    public async Task PageBreakSideRight_OnAnEvenPage_StartsTheNextPageOnly()
    {
        var document = Layout("One." + PageBreak + "Two.\n\n:::pageBreak side=right\n:::\n\nThree.");

        await Assert.That(document.Pages.Count).IsEqualTo(3);
        await Assert.That(document.Pages[2].Items.OfType<TextRun>().Any(run => run.Text == "Three.")).IsTrue();
    }

    [Test]
    public async Task PageBreakSideLeft_StartsOnAnEvenPage()
    {
        var document = Layout("One." + PageBreak + "Two.\n\n:::pageBreak side=left\n:::\n\nFour.");

        await Assert.That(document.Pages.Count).IsEqualTo(4);
        await Assert.That(document.Pages[2].Items).IsEmpty();
    }

    [Test]
    public async Task BlankPage_LeavesOutRepeatedBlocks()
    {
        var document = Layout(":::paragraph left=1 top=1 pages=all\nDraft\n:::\n\nTitle.\n\n:::pageBreak side=right\n:::\n\nText.");

        await Assert.That(document.Pages[1].Items).IsEmpty();
        await Assert.That(document.Pages[2].Items.OfType<TextRun>().Any(run => run.Text == "Draft")).IsTrue();
    }

    // --- Template errors -----------------------------------------------------------------------------------------

    [Test]
    [Arguments(":::pageBreak side=up\n:::", "attribute 'side' takes right or left, not 'up'")]
    [Arguments(":::page header=no\n:::", "attribute 'header' must be true or false")]
    [Arguments(":::page footer=false\nText\n:::", "Directive 'page' does not accept body content")]
    [Arguments(":::page margin=1\n:::", "margin")]
    public async Task PageDirectives_WithBadAttributes_FailWithTheLine(string body, string expected)
    {
        var exception = Assert.ThrowsExactly<DocumentTemplateException>(() => DocumentTemplate.Parse($"---\ndocumentTitle: T\n---\n{body}\n"));

        await Assert.That(exception.Message).Contains(expected, StringComparison.Ordinal);
        await Assert.That(exception.Message).Contains("line", StringComparison.Ordinal);
    }

    [Test]
    public async Task FacingPages_TakesTrueOrFalse()
    {
        var exception = Assert.ThrowsExactly<DocumentTemplateException>(() => DocumentTemplate.Parse("---\npage:\n  facingPages: yes\n---\nText\n"));

        await Assert.That(exception.Message).Contains("page.facingPages takes 'true' or 'false', not 'yes'", StringComparison.Ordinal);
    }

    [Test]
    public async Task HeadingInTheHeader_IsCheckedAgainstTheBandFont()
    {
        // The heading has a declared font, the header the standard body font: "Łódź" can't be written there.
        var fonts = Path.Combine(Path.GetDirectoryName(TemplateRenderingIntegrationTests.ExamplePath("x"))!, "fonts");
        var options = new TemplateOptions { Assets = new DirectoryAssetProvider(fonts) };
        var template = "---\nfonts:\n  Test:\n    regular: Lato-Regular.ttf\nstyles:\n  heading: { fontName: Test, bold: false }\n" +
            "theme:\n  headerText: \"{h1}\"\n---\n# \u0141\u00f3d\u017a\n\nText\n";

        var exception = Assert.ThrowsExactly<DocumentTemplateException>(() => DocumentTemplate.Parse(template, options).Render(new { }));

        await Assert.That(exception.Message).Contains("in the header or footer through {h1}", StringComparison.Ordinal);

        // Without {h1} in a band the heading renders.
        var plain = template.Replace("  headerText: \"{h1}\"\n", "  headerText: \"A book\"\n", StringComparison.Ordinal);
        await Assert.That(DocumentTemplate.Parse(plain, options).Render(new { }).Length).IsGreaterThan(0);
    }

    private sealed class FixedResources : ILayoutResources
    {
        public IFontMetrics GetFont(FontStyle style) => new FixedFont();

        public ImageInfo GetImage(string imagePath) => new(ImageFormat.Png, 400, 200, 3);
    }

    private sealed class FixedFont : IFontMetrics
    {
        public string DisplayName => "Fixed";

        public double Ascent => 0.8;

        public double Descent => -0.2;

        public double LineGap => 0;

        public bool CanRender(int codePoint) => true;

        public double GetAdvanceWidth(int codePoint) => 0.5;
    }
}
