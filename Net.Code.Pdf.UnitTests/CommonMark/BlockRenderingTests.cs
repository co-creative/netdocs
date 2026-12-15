using System.Globalization;
using System.Text.Json;
using Net.Code.Pdf.Templating.Assets;
using Net.Code.Pdf.Templating.Models;
using Net.Code.Pdf.Templating.Rendering;
using Net.Code.Pdf.Templating.Rendering.Archiving;
using Net.Code.Pdf.Templating.Rendering.Fonts;
using Net.Code.Pdf.Templating.Rendering.Images;
using Net.Code.Pdf.Templating.Rendering.Layout;
using Net.Code.Pdf.Templating.Services;
using UglyToad.PdfPig;

namespace Net.Code.Pdf.UnitTests.CommonMark;

/// <summary>
/// Markdown blocks through binding and layout (specs/pdf-rendering/spec.md, "Lists and block quotes"), checked on the
/// laid-out model with a fixed-width test font (every character 0.5 em wide, line height 1 em, ascent 0.8 em).
/// </summary>
public sealed class BlockRenderingTests
{
    private const double Cm = LayoutEngine.Cm;
    private const double FontSize = LayoutEngine.DefaultFontSize;
    private static readonly double Left = LayoutEngine.DefaultMarginCm * Cm;
    private static readonly double Top = LayoutEngine.DefaultMarginCm * Cm;
    private static readonly double Bottom = (29.7 - LayoutEngine.DefaultMarginCm) * Cm;

    private static DocumentTemplateSpec Bind(string body, string json = "{}") =>
        new MarkdownTemplateDocumentCompiler($"---\ndocumentTitle: T\n---\n{body}", "t.md")
            .Bind(JsonDocument.Parse(json).RootElement, new RecordReference(0, null), CultureInfo.InvariantCulture)
            .Spec;

    private static LaidOutDocument Layout(string body, string json = "{}") => Layout(Bind(body, json));

    private static LaidOutDocument Layout(DocumentTemplateSpec spec) =>
        LayoutEngine.Layout(spec, new FixedResources(), TestContext.Current.CancellationToken);

    // Body text only: the page number band is gray.
    private static TextRun[] Runs(LaidOutPage page) =>
        page.Items.OfType<TextRun>().Where(run => run.Color != RgbColor.Gray).ToArray();

    private static TextRun[] Runs(LaidOutDocument document) => document.Pages.SelectMany(Runs).ToArray();

    private static TextRun Run(LaidOutDocument document, string text) => Assert.Single(Runs(document), run => run.Text.Trim() == text);

    private static double Width(string text) => text.Length * 0.5 * FontSize;

    [Fact]
    public void NestedList_IndentsFurther_WithDashMarkers()
    {
        var document = Layout("- a\n- b\n  - c\n  - d\n- e");

        var runs = Runs(document);
        Assert.Equal(["•", "a", "•", "b", "–", "c", "–", "d", "•", "e"], runs.Select(run => run.Text.Trim()));

        // Level 1: the bullet column, then the gap; level 2 starts at level 1's content.
        var contentLeft = Left + Width("•") + (0.25 * Cm);
        Assert.Equal(Left, Run(document, "a").X - Width("•") - (0.25 * Cm), 6);
        Assert.Equal(contentLeft, Run(document, "a").X, 6);
        Assert.Equal(contentLeft, runs[4].X, 6);
        Assert.Equal(contentLeft + Width("–") + (0.25 * Cm), Run(document, "c").X, 6);
        Assert.Equal(Run(document, "c").Baseline, runs[4].Baseline, 6);
    }

    [Fact]
    public void OrderedList_FromItsStartNumber_RightAlignedInOneColumn()
    {
        var document = Layout("9. nine\n10. ten\n11. eleven");

        var markers = Runs(document).Where(run => run.Text.EndsWith('.')).ToArray();
        Assert.Equal(["9.", "10.", "11."], markers.Select(run => run.Text));
        Assert.All(markers, marker => Assert.Equal(Left + Width("10."), marker.X + marker.Width, 6));
        Assert.Equal(Run(document, "nine").X, Run(document, "eleven").X, 6);
        Assert.Equal(Left + Width("10.") + (0.25 * Cm), Run(document, "nine").X, 6);
    }

    [Fact]
    public void OrderedList_KeepsTheSourceDelimiter()
    {
        var document = Layout("3) a\n4) b\n5) c");

        Assert.Equal(["3)", "4)", "5)"], Runs(document).Where(run => run.Text.EndsWith(')')).Select(run => run.Text));
    }

    [Fact]
    public void TightList_HasNoGapBetweenItems_LooseList_HasTheParagraphGap()
    {
        var tight = Layout("- a\n- b\n\nafter");
        var loose = Layout("- a\n\n- b\n\nafter");

        Assert.Equal(FontSize, Run(tight, "b").Baseline - Run(tight, "a").Baseline, 6);
        Assert.Equal(FontSize + LayoutBlockMapper.ParagraphSpaceAfter, Run(loose, "b").Baseline - Run(loose, "a").Baseline, 6);

        // Both lists end with the paragraph gap.
        Assert.Equal(FontSize + LayoutBlockMapper.ParagraphSpaceAfter, Run(tight, "after").Baseline - Run(tight, "b").Baseline, 6);
        Assert.Equal(FontSize + LayoutBlockMapper.ParagraphSpaceAfter, Run(loose, "after").Baseline - Run(loose, "b").Baseline, 6);
    }

    [Fact]
    public void TightItem_WithANestedList_HasNoGapsInside_ButTheOuterListEndsWithOne()
    {
        var document = Layout("- a\n  - b\n  - c\n- d\n\nafter");

        Assert.Equal(FontSize, Run(document, "b").Baseline - Run(document, "a").Baseline, 6);
        Assert.Equal(FontSize, Run(document, "d").Baseline - Run(document, "c").Baseline, 6);
        Assert.Equal(FontSize + LayoutBlockMapper.ParagraphSpaceAfter, Run(document, "after").Baseline - Run(document, "d").Baseline, 6);
    }

    [Fact]
    public void EmptyItem_ShowsItsMarker_OnALineOfItsOwn()
    {
        var document = Layout("-\n- b");

        var bullets = Runs(document).Where(run => run.Text == "•").ToArray();
        Assert.Equal(2, bullets.Length);
        Assert.Equal(FontSize, bullets[1].Baseline - bullets[0].Baseline, 6);
    }

    [Fact]
    public void ItemWhoseContentBindsToNothing_StillShowsItsMarker()
    {
        var document = Layout("- {{ empty }}\n- b", """{ "empty": "" }""");

        Assert.Equal(2, Runs(document).Count(run => run.Text == "•"));
    }

    [Fact]
    public void ItemStartingWithANestedList_ShowsBothMarkersOnTheFirstLine()
    {
        var document = Layout("- - a");

        var runs = Runs(document);
        Assert.Equal(["•", "–", "a"], runs.Select(run => run.Text.Trim()));
        Assert.All(runs, run => Assert.Equal(runs[0].Baseline, run.Baseline, 6));
    }

    [Fact]
    public void BlockQuote_IsIndented_WithAnAccentRuleOverItsContent()
    {
        var document = Layout("before\n\n> one\n>\n> two\n\nafter");

        Assert.Equal(Left, Run(document, "before").X, 6);
        Assert.Equal(Left + (0.6 * Cm), Run(document, "one").X, 6);
        Assert.Equal(Left + (0.6 * Cm), Run(document, "two").X, 6);
        Assert.Equal(Left, Run(document, "after").X, 6);

        var rule = Assert.Single(document.Pages[0].Items.OfType<LineItem>());
        Assert.Equal(LayoutEngine.QuoteRuleWidth, rule.Thickness);
        Assert.Equal(RgbColor.DefaultAccent, rule.Color);
        Assert.Equal(Left + (LayoutEngine.QuoteRuleWidth / 2), rule.X1, 6);
        Assert.Equal(rule.X1, rule.X2, 6);
        Assert.Equal(Run(document, "one").Baseline - (0.8 * FontSize), rule.Y1, 6);
        Assert.Equal(Run(document, "two").Baseline + (0.2 * FontSize), rule.Y2, 6);
    }

    [Fact]
    public void NestedQuotes_EachHaveTheirRule()
    {
        var document = Layout("> outer\n>> inner");

        var rules = document.Pages[0].Items.OfType<LineItem>().OrderBy(rule => rule.X1).ToArray();
        Assert.Equal(2, rules.Length);
        Assert.Equal(Left + (0.6 * Cm) + (LayoutEngine.QuoteRuleWidth / 2), rules[1].X1, 6);
        Assert.Equal(Left + (1.2 * Cm), Run(document, "inner").X, 6);
        Assert.True(rules[0].Y1 < rules[1].Y1);
    }

    [Fact]
    public void QuoteAcrossAPageBreak_BothPartsAreIndented_AndHaveTheRule()
    {
        var lines = Enumerable.Range(1, 120).Select(i => $"> line{i}\n>");
        var document = Layout(string.Join('\n', lines));

        Assert.True(document.Pages.Count >= 2);
        foreach (var page in document.Pages)
        {
            var runs = Runs(page);
            Assert.All(runs, run => Assert.Equal(Left + (0.6 * Cm), run.X, 6));
            var rule = Assert.Single(page.Items.OfType<LineItem>());
            Assert.Equal(runs.Min(run => run.Baseline) - (0.8 * FontSize), rule.Y1, 6);
            Assert.Equal(runs.Max(run => run.Baseline) + (0.2 * FontSize), rule.Y2, 6);
            Assert.True(rule.Y2 <= Bottom + 1e-6);
        }
    }

    [Fact]
    public void ListItemAcrossAPageBreak_KeepsItsMarkerWithTheFirstLine()
    {
        // A paragraph that fills page 1 but for less than a line (after its gap).
        var lineCount = (int)Math.Floor((Bottom - Top) / FontSize);
        var filler = string.Join("  \n", Enumerable.Range(1, lineCount).Select(i => $"f{i}"));
        var document = Layout($"{filler}\n\n- first\n- second");

        var page1 = Runs(document.Pages[0]);
        var page2 = Runs(document.Pages[1]);
        Assert.DoesNotContain(page1, run => run.Text is "•" or "first");
        Assert.Equal(["•", "first", "•", "second"], page2.Select(run => run.Text.Trim()));
    }

    [Fact]
    public void HeadingInsideAListItem_MovesWithTheNextBlock()
    {
        var item = new DocumentContainerSpec
        {
            Kind = DocumentContainerKind.ListItem,
            Marker = "•",
            List = new DocumentListSpec { Tight = false, Markers = ["•"] }
        };
        var room = (FontSize * 1.8) + 2;
        var spec = new DocumentTemplateSpec
        {
            Blocks =
            [
                new DocumentBlockSpec { Type = DocumentBlockTypes.Spacer, SpacingCm = (Bottom - Top - room) / Cm },
                new DocumentBlockSpec { Type = DocumentBlockTypes.Heading, Text = "Title", Level = 1, Containers = [item] },
                new DocumentBlockSpec { Type = DocumentBlockTypes.Paragraph, Text = "body", Containers = [item] },
            ]
        };

        var document = Layout(spec);

        Assert.Empty(Runs(document.Pages[0]));
        Assert.Equal(["•", "Title", "body"], Runs(document.Pages[1]).Select(run => run.Text.Trim()));
    }

    [Fact]
    public void ContainersIndentingAwayTheBodyWidth_FailNamingTheBlock()
    {
        var body = string.Concat(Enumerable.Repeat(">", 40)) + " deep";

        var exception = Assert.Throws<InvalidOperationException>(() => Layout(body));

        Assert.Contains("blocks[0] is indented", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void NestedList_RendersToPdf_WithItsTextInOrder()
    {
        var bytes = DocumentTemplateRenderer.RenderToBytes(
            Bind("1. **First** item\n2. Second item\n   - nested *one*\n   - nested two\n\n> quoted"),
            new AssetLoader(new InMemoryAssetProvider([])),
            null,
            PdfArchiveOptions.None,
            CancellationToken.None);

        using var pdf = PdfDocument.Open(bytes);
        var words = pdf.GetPage(1).GetWords().Select(word => word.Text).ToArray();
        Assert.Equal(
            ["1.", "First", "item", "2.", "Second", "item", "–", "nested", "one", "–", "nested", "two", "quoted", "1", "/", "1"],
            words);
    }

    private sealed class FixedResources : ILayoutResources
    {
        public IFontMetrics GetFont(FontStyle style) => new FixedWidthFont();

        public ImageInfo GetImage(string imagePath) => new(ImageFormat.Png, 200, 100, 3);
    }

    private sealed class FixedWidthFont : IFontMetrics
    {
        public string DisplayName => "Fixed";

        public double Ascent => 0.8;

        public double Descent => -0.2;

        public double LineGap => 0;

        public bool CanRender(int codePoint) => true;

        public double GetAdvanceWidth(int codePoint) => 0.5;
    }
}
