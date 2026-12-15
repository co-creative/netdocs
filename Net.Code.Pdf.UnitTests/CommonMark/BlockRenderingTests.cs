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
    private static readonly double Right = (21.0 - LayoutEngine.DefaultMarginCm) * Cm;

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

    [Fact]
    public void CodeBlock_KeepsSpacesAndLines_OnABackgroundDrawnFirst()
    {
        var document = Layout("```\na   b\n\tc\n\nd\n```\n\nafter");

        var items = document.Pages[0].Items;
        var background = Assert.Single(items.OfType<RectangleItem>());
        Assert.Equal(LayoutEngine.CodeBackground, background.Fill);
        var code = Runs(document).Where(run => run.Style.Code).ToArray();
        Assert.Equal(["a   b", "    c", "d"], code.Select(run => run.Text));
        Assert.True(items.ToList().IndexOf(background) < items.ToList().IndexOf(code[0]));
        Assert.All(code, run => Assert.Equal(Left + LayoutEngine.CodePadding, run.X, 6));

        // Four lines (the empty one included) inside the padding.
        Assert.Equal(Left, background.X, 6);
        Assert.Equal(Right - Left, background.Width, 6);
        Assert.Equal((2 * LayoutEngine.CodePadding) + (4 * FontSize), background.Height, 6);
        Assert.Equal(3 * FontSize, code[2].Baseline - code[0].Baseline, 6);
        Assert.Equal(background.Top + background.Height + LayoutBlockMapper.ParagraphSpaceAfter + (0.8 * FontSize), Run(document, "after").Baseline, 6);
    }

    [Fact]
    public void CodeBlock_LineTooLong_BreaksAtTheCharacterThatNoLongerFits()
    {
        var document = Layout("```\n" + new string('x', 200) + "\n```");

        var code = Runs(document).Where(run => run.Style.Code).ToArray();
        var perLine = (int)Math.Floor((Right - Left - (2 * LayoutEngine.CodePadding)) / Width("x"));
        Assert.Equal(perLine, code[0].Text.Length);
        Assert.Equal(200, code.Sum(run => run.Text.Length));
        Assert.All(code, run => Assert.True(run.X + run.Width <= Right - LayoutEngine.CodePadding + 1e-6));
    }

    [Fact]
    public void CodeBlock_BindsPlaceholdersAsLiteralText()
    {
        var document = Layout("```\nvalue: {{ v }}\n```", """{ "v": "**x**\nnext" }""");

        Assert.Equal(["value: **x**", "next"], Runs(document).Where(run => run.Style.Code).Select(run => run.Text));
    }

    [Fact]
    public void CodeBlockAcrossAPageBreak_EachPartHasItsBackground()
    {
        var lines = string.Join('\n', Enumerable.Range(1, 120).Select(i => $"line {i}"));
        var document = Layout($"```\n{lines}\n```");

        Assert.Equal(2, document.Pages.Count);
        var total = 0;
        foreach (var page in document.Pages)
        {
            var background = Assert.Single(page.Items.OfType<RectangleItem>());
            var runs = Runs(page).Where(run => run.Style.Code).ToArray();
            Assert.Equal((2 * LayoutEngine.CodePadding) + (runs.Length * FontSize), background.Height, 6);
            Assert.True(background.Top + background.Height <= Bottom + 1e-6);
            total += runs.Length;
        }

        Assert.Equal(120, total);
    }

    [Fact]
    public void CodeBlockInAListItem_SitsInTheItemsFrame_WithTheMarkerOnItsFirstLine()
    {
        var document = Layout("- ```\n  code\n  ```");

        var marker = Run(document, "•");
        var background = Assert.Single(document.Pages[0].Items.OfType<RectangleItem>());
        var code = Run(document, "code");
        Assert.Equal(Left + Width("•") + (0.25 * Cm), background.X, 6);
        Assert.Equal(code.Baseline, marker.Baseline, 6);
    }

    [Fact]
    public void CodeBlock_RendersToPdf_InTheCodeFont_WithItsSpaces()
    {
        var bytes = DocumentTemplateRenderer.RenderToBytes(
            Bind("```\na   b\n```"),
            new AssetLoader(new InMemoryAssetProvider([])),
            null,
            PdfArchiveOptions.None,
            CancellationToken.None);

        using var pdf = PdfDocument.Open(bytes);
        var page = pdf.GetPage(1);
        Assert.StartsWith("a   b", page.Text, StringComparison.Ordinal);
        Assert.All(page.Letters.Where(letter => letter.Value is "a" or "b"), letter => Assert.EndsWith("Courier", letter.FontName, StringComparison.Ordinal));
    }

    [Fact]
    public void CodeBlock_UsesTheCodeFont_ForArchivingAndCharacterChecks()
    {
        var compiler = new MarkdownTemplateDocumentCompiler("---\ndocumentTitle: T\n---\n```\nŁ\n```", "t.md");
        Assert.True(compiler.UsesCodeFont);

        var spec = compiler.Bind(JsonDocument.Parse("{}").RootElement, new RecordReference(0, null), CultureInfo.InvariantCulture).Spec;
        var error = Assert.Single(Net.Code.Pdf.Templating.Validation.DocumentTemplateSpecValidator.ValidateRecord(spec));
        Assert.Contains("theme.codeFontName", error, StringComparison.Ordinal);
    }

    [Fact]
    public void ThematicBreak_IsADividerAcrossItsFrame()
    {
        var document = Layout("a\n\n---\n\n> b\n>\n> ***");

        var dividers = document.Pages[0].Items.OfType<LineItem>().Where(line => line.Thickness == LayoutEngine.DividerThickness).ToArray();
        Assert.Equal(2, dividers.Length);
        Assert.Equal(Left, dividers[0].X1, 6);
        Assert.Equal(Right, dividers[0].X2, 6);
        Assert.Equal(Left + (0.6 * Cm), dividers[1].X1, 6);
        Assert.Equal(Right, dividers[1].X2, 6);
        Assert.True(dividers[0].Y1 > Run(document, "a").Baseline && dividers[0].Y1 < Run(document, "b").Baseline);
    }

    [Theory]
    [InlineData("Title\n=====", 18)]
    [InlineData("Title\n-----", 14)]
    public void SetextHeading_IsSetAsAHeadingOfItsLevel(string markdown, double fontSize)
    {
        var title = Run(Layout(markdown + "\n\ntext"), "Title");

        Assert.Equal(fontSize, title.FontSize);
        Assert.True(title.Style.Bold);
    }

    [Fact]
    public void ImageParagraph_IsAFlowImage_AtItsNaturalSize_LeftAligned()
    {
        var document = Layout("![Logo](logo.png)\n\n- ![]({{ mark }})", """{ "mark": "mark.png" }""");

        var images = document.Pages[0].Items.OfType<ImageItem>().ToArray();
        Assert.Equal(["logo.png", "mark.png"], images.Select(image => image.ImagePath));
        Assert.Equal((Left, Top, 200d, 100d), (images[0].X, images[0].Top, images[0].Width, images[0].Height));
        Assert.Equal(Left + Width("•") + (0.25 * Cm), images[1].X, 6);
        Assert.Equal(images[1].Top + (0.8 * FontSize), Run(document, "•").Baseline, 6);
    }

    [Fact]
    public void ImageParagraph_RendersTheImage_AndAMissingOneFailsAtItsLine()
    {
        var logo = File.ReadAllBytes(TemplateRenderingIntegrationTests.ExamplePath("invoices", "assets", "logo.png"));
        var template = Net.Code.Pdf.Templating.DocumentTemplate.Parse(
            "Intro\n\n![Logo](logo.png)\n\n![]({{ other }})\n",
            new Net.Code.Pdf.Templating.Abstractions.TemplateOptions
            {
                Name = "doc.md",
                Assets = new InMemoryAssetProvider([new KeyValuePair<string, byte[]>("logo.png", logo)])
            });

        using (var pdf = PdfDocument.Open(template.Render(new { other = "logo.png" })))
        {
            Assert.Equal(2, pdf.GetPage(1).GetImages().Count());
        }

        var exception = Assert.Throws<Net.Code.Pdf.Templating.DocumentTemplateException>(() => template.Render(new { other = "missing.png" }));
        Assert.Equal(5, exception.Line);
        Assert.Contains("missing.png", exception.Message, StringComparison.Ordinal);
    }

    // A marker fails as a missing glyph in the text does: naming the font, the character and the record.
    [Theory]
    [InlineData("Intro\n\n- item\n")]
    [InlineData("Intro\n\nitem\u2022\n")]
    public void DeclaredFontWithoutTheBullet_FailsAsAMissingGlyphInTheText(string body)
    {
        var font = new SyntheticTrueTypeFont();
        foreach (var character in "Intro item ".Distinct().Order())
        {
            font.Map(character);
        }

        var template = Net.Code.Pdf.Templating.DocumentTemplate.Parse(
            $"---\nfonts:\n  Plain:\n    regular: plain.ttf\ntheme:\n  fontName: Plain\n  headerText: \"\"\n  pageNumberText: \"\"\n---\n{body}",
            new Net.Code.Pdf.Templating.Abstractions.TemplateOptions
            {
                Name = "doc.md",
                Assets = new InMemoryAssetProvider([new KeyValuePair<string, byte[]>("plain.ttf", font.Build())])
            });

        var exception = Assert.Throws<Net.Code.Pdf.Templating.DocumentTemplateException>(() => template.Render(new { }));

        Assert.Contains("Font Plain (plain.ttf) has no glyph for '\u2022' (U+2022)", exception.Message, StringComparison.Ordinal);
        Assert.Contains("for record 1", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void CodeBlock_WithCarriageReturns_StartsNewLinesInsteadOfPrintingThem()
    {
        var document = Layout("```\r\nfirst\r\n{{ v }}\r\n```\r\n", """{ "v": "a\r\nb\rc" }""");

        Assert.Equal(["first", "a", "b", "c"], Runs(document).Where(run => run.Style.Code).Select(run => run.Text));
    }

    [Fact]
    public void PipeTable_HasAHeaderRowAndItsRows_WithTheDelimiterRowsAlignment()
    {
        var document = Layout("| Item | Amount |\n|------|-------:|\n| a | 1 |\n| b | 22 |\n| c | 333 |");

        var runs = Runs(document);
        Assert.Equal(["Item", "Amount", "a", "1", "b", "22", "c", "333"], runs.Select(run => run.Text.Trim()));
        Assert.All(runs.Take(2), run => Assert.Equal(new FontStyle(Bold: true, Italic: false), run.Style));
        Assert.All(runs.Take(2), run => Assert.Equal(RgbColor.White, run.Color));
        Assert.All(runs.Skip(2), run => Assert.Equal(FontStyle.Regular, run.Style));

        // Two columns share the width; the second is right-aligned, the first (no colon) left-aligned.
        var amountsRight = Right - LayoutEngine.CellHorizontalPadding;
        Assert.All(new[] { "1", "22", "333" }, text => Assert.Equal(amountsRight, Run(document, text).X + Run(document, text).Width, 6));
        Assert.All(new[] { "a", "b", "c" }, text => Assert.Equal(Left + LayoutEngine.CellHorizontalPadding, Run(document, text).X, 6));
        Assert.Equal(4, document.Pages[0].Items.OfType<RectangleItem>().Count(rectangle => rectangle.Stroke is not null && rectangle.X == Left));
    }

    [Fact]
    public void PipeTableCells_HoldInlineMarkdown_EscapedPipes_AndFilters()
    {
        var document = Layout(
            "| **Total** *due* | Link |\n|---|---|\n| a \\| b `c` | [pay](https://pay.example/{{ id }}) {{ amount | currency:EUR }} |",
            """{ "id": 7, "amount": 1234.5 }""");

        var runs = Runs(document);
        Assert.Equal(new FontStyle(Bold: true, Italic: false), Run(document, "Total").Style);
        Assert.Equal(new FontStyle(Bold: true, Italic: true), Run(document, "due").Style);
        Assert.Equal(FontStyle.Regular, Assert.Single(runs, run => run.Text.StartsWith("a | b", StringComparison.Ordinal)).Style);
        Assert.Equal(new FontStyle(false, false, Code: true), Run(document, "c").Style);
        Assert.Contains(runs, run => run.Text.Contains("1,234.50", StringComparison.Ordinal));

        // A link in a body cell is in the accent colour (the header row's fill) and clickable.
        var accent = document.Pages[0].Items.OfType<RectangleItem>().First(rectangle => rectangle.Fill is not null).Fill;
        Assert.Equal(accent, Run(document, "pay").Color);
        var link = Assert.Single(document.Pages[0].Items.OfType<LinkItem>());
        Assert.Equal("https://pay.example/7", link.Uri);
        Assert.Equal(Run(document, "pay").X, link.X, 6);
    }

    [Fact]
    public void LinkInTheHeaderRow_StaysWhite()
    {
        var document = Layout("| [Docs](https://example.com) |\n|---|\n| a |");

        Assert.Equal(RgbColor.White, Run(document, "Docs").Color);
        Assert.Single(document.Pages[0].Items.OfType<LinkItem>());
    }

    [Fact]
    public void PipeTableInAListItem_SitsInTheItemsFrame()
    {
        var document = Layout("- item\n\n  | a |\n  |---|\n  | 1 |");

        var contentLeft = Left + Width("•") + (0.25 * Cm);
        Assert.Equal(contentLeft + LayoutEngine.CellHorizontalPadding, Run(document, "a").X, 6);
        Assert.All(
            document.Pages[0].Items.OfType<RectangleItem>(),
            rectangle => Assert.Equal((contentLeft, Right - contentLeft), (rectangle.X, rectangle.Width)));
    }

    [Fact]
    public void PipeTable_RendersToPdf_WithItsTextInOrder()
    {
        var bytes = DocumentTemplateRenderer.RenderToBytes(
            Bind("| Item | Amount |\n|---|---:|\n| **Coffee** | 3 |\n| Tea *green* | 2 |"),
            new AssetLoader(new InMemoryAssetProvider([])),
            null,
            PdfArchiveOptions.None,
            CancellationToken.None);

        using var pdf = PdfDocument.Open(bytes);
        var words = pdf.GetPage(1).GetWords().Select(word => word.Text).ToArray();
        Assert.Equal(["Item", "Amount", "Coffee", "3", "Tea", "green", "2", "1", "/", "1"], words);
    }

    [Fact]
    public void PipeTable_ThroughThePublicApi_AlignsLeftCentreAndRight()
    {
        var template = Net.Code.Pdf.Templating.DocumentTemplate.Parse(
            "| Left | Centre | Right |\n|:---|:---:|---:|\n| a | b | {{ amount | currency:EUR }} |\n",
            new Net.Code.Pdf.Templating.Abstractions.TemplateOptions { Name = "doc.md" });

        using var pdf = PdfDocument.Open(template.Render(new { amount = 1234.5 }));
        var page = pdf.GetPage(1);
        var words = page.GetWords().ToArray();
        Assert.Equal(["Left", "Centre", "Right", "a", "b"], words.Take(5).Select(word => word.Text));

        // Three equal columns: "a" starts near the left edge, "b" is centred, the amount ends near the right edge.
        var left = Left;
        var third = (Right - Left) / 3;
        var b = words[4].BoundingBox;
        Assert.InRange(words[3].BoundingBox.Left - left, 0, 0.2 * Cm);
        Assert.Equal(left + (1.5 * third), (b.Left + b.Right) / 2, 0);
        var amountRight = words.Where(word => word.Text.Contains("234", StringComparison.Ordinal)).Max(word => word.BoundingBox.Right);
        Assert.InRange(Right - amountRight, 0, 0.2 * Cm);
    }

    [Fact]
    public void CodeInAPipeTableCell_UsesTheCodeFont_ForArchivingAndCharacterChecks()
    {
        var compiler = new MarkdownTemplateDocumentCompiler("---\ndocumentTitle: T\n---\n| a |\n|---|\n| `Ł` |", "t.md");
        Assert.True(compiler.UsesCodeFont);

        var spec = compiler.Bind(JsonDocument.Parse("{}").RootElement, new RecordReference(0, null), CultureInfo.InvariantCulture).Spec;
        var error = Assert.Single(Net.Code.Pdf.Templating.Validation.DocumentTemplateSpecValidator.ValidateRecord(spec));
        Assert.Contains("theme.codeFontName", error, StringComparison.Ordinal);
        Assert.Contains("rows[0][0]", error, StringComparison.Ordinal);
    }

    [Fact]
    public void CharacterOutsideWinAnsi_InAPipeTableHeader_FailsForTheBodyFont()
    {
        var spec = Bind("| Ł |\n|---|\n| a |");

        var error = Assert.Single(Net.Code.Pdf.Templating.Validation.DocumentTemplateSpecValidator.ValidateRecord(spec));
        Assert.Contains("columns[0].header", error, StringComparison.Ordinal);
        Assert.Contains("theme.fontName", error, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Intro\n\n| a |  |\n|---|---|\n| 1 | 2 |\n", "header cells can't be empty")]
    [InlineData("Intro\n\n| a | b |\n|---|---|\n", "at least one row")]
    public void PipeTable_WithAnEmptyHeaderCellOrNoRows_FailsAtItsLine(string body, string message)
    {
        var exception = Assert.Throws<Net.Code.Pdf.Templating.DocumentTemplateException>(
            () => Net.Code.Pdf.Templating.DocumentTemplate.Parse(body, new Net.Code.Pdf.Templating.Abstractions.TemplateOptions { Name = "doc.md" }));

        Assert.Equal(3, exception.Line);
        Assert.Contains(message, exception.Message, StringComparison.Ordinal);
    }

    private static Net.Code.Pdf.Templating.DocumentTemplateException ParseFails(string body) =>
        Assert.Throws<Net.Code.Pdf.Templating.DocumentTemplateException>(
            () => Net.Code.Pdf.Templating.DocumentTemplate.Parse(body, new Net.Code.Pdf.Templating.Abstractions.TemplateOptions { Name = "doc.md" }));

    [Fact]
    public void TableDirective_WithRowsFrom_RepeatsItsBodyRowPerItem_ItemFirstThenRecord()
    {
        var document = Layout(
            ":::table rowsFrom=lines\n| {{ label }} | Amount |\n|---|---:|\n| {{ name }} *{{ unit }}* | **{{ amount | currency:EUR }}** |\n:::",
            """{ "label": "Item", "unit": "pc", "lines": [ { "name": "a", "amount": 1 }, { "name": "b", "amount": 22, "unit": "kg" } ] }""");

        var runs = Runs(document);
        Assert.Equal(["Item", "Amount", "a", "pc", "€1.00", "b", "kg", "€22.00"], runs.Select(run => run.Text.Trim()));
        Assert.Equal(new FontStyle(Bold: false, Italic: true), Run(document, "pc").Style);
        Assert.Equal(new FontStyle(Bold: true, Italic: false), Run(document, "€22.00").Style);
        Assert.Equal(Right - LayoutEngine.CellHorizontalPadding, Run(document, "€22.00").X + Run(document, "€22.00").Width, 6);
    }

    [Fact]
    public void TableDirective_WithoutRowsFrom_KeepsItsRowsStatic_WithZebraAndBorders()
    {
        var document = Layout(":::table zebra=true borders=none\n| a |\n|---|\n| {{ x }} |\n| 2 |\n:::", """{ "x": 1 }""");

        Assert.Equal(["a", "1", "2"], Runs(document).Select(run => run.Text.Trim()));
        var rectangles = document.Pages[0].Items.OfType<RectangleItem>().ToArray();
        Assert.DoesNotContain(rectangles, rectangle => rectangle.Stroke is not null);
        Assert.Contains(rectangles, rectangle => rectangle.Fill == LayoutEngine.ZebraColor);
    }

    [Fact]
    public void TableDirective_WithHeaderFalse_HidesTheHeaderRow_WhoseCellsMayBeEmpty()
    {
        var document = Layout(":::table header=false\n|  |  |\n|---|---|\n| a | b |\n:::");

        Assert.Equal(["a", "b"], Runs(document).Select(run => run.Text.Trim()));
        var rectangles = document.Pages[0].Items.OfType<RectangleItem>().ToArray();
        Assert.DoesNotContain(rectangles, rectangle => rectangle.Fill is not null);
        Assert.Equal(Top, rectangles.Min(rectangle => rectangle.Top), 6);
    }

    [Fact]
    public void TableDirective_Widths_SetColumnsInCm_AndStarsShareTheRest()
    {
        var document = Layout(":::table widths=\"2 * 3\"\n| a | b | c |\n|---|---|---|\n| 1 | 2 | 3 |\n:::");

        var widths = document.Pages[0].Items.OfType<RectangleItem>()
            .Where(rectangle => rectangle.Stroke is not null)
            .GroupBy(rectangle => rectangle.X)
            .OrderBy(group => group.Key)
            .Select(group => group.First().Width)
            .ToArray();
        Assert.Equal(3, widths.Length);
        Assert.Equal(2 * Cm, widths[0], 6);
        Assert.Equal(Right - Left - (5 * Cm), widths[1], 6);
        Assert.Equal(3 * Cm, widths[2], 6);
    }

    [Fact]
    public void TableDirective_CellsUseTheDocumentsLinkReferences()
    {
        var document = Layout("[pay]: https://pay.example\n\n:::table\n| a |\n|---|\n| [Pay][pay] |\n:::");

        Assert.Equal("https://pay.example", Assert.Single(document.Pages[0].Items.OfType<LinkItem>()).Uri);
    }

    [Fact]
    public void CodeInATableDirective_UsesTheCodeFont()
    {
        var compiler = new MarkdownTemplateDocumentCompiler("---\ndocumentTitle: T\n---\n:::table rowsFrom=lines\n| a |\n|---|\n| `{{ x }}` |\n:::", "t.md");

        Assert.True(compiler.UsesCodeFont);
    }

    [Fact]
    public void HeaderCellBindingToNothing_FailsNamingThePipeTableAndHeaderFalse()
    {
        var spec = Bind(":::table rowsFrom=lines\n| {{ label }} |\n|---|\n| {{ x }} |\n:::", """{ "label": "", "lines": [ { "x": 1 } ] }""");

        var error = Assert.Single(Net.Code.Pdf.Templating.Validation.DocumentTemplateSpecValidator.ValidateRecord(spec));
        Assert.Contains("columns[0].header: the pipe table's header cell is empty", error, StringComparison.Ordinal);
        Assert.Contains("header=false", error, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(":::table rowsFrom=lines\n| a |\n|---|\n| 1 |\n| 2 |\n:::\n", 5, "exactly one body row")]
    [InlineData(":::table rowsFrom=lines\n| a |\n|---|\n:::\n", 2, "exactly one body row")]
    [InlineData(":::table\n| a |  |\n|---|---|\n| 1 | 2 |\n:::\n", 2, "header=false")]
    [InlineData(":::table widths=\"1 2\"\n| a |\n|---|\n| 1 |\n:::\n", 1, "'widths' has 2 entries but the table has 1 columns")]
    [InlineData(":::table widths=0\n| a |\n|---|\n| 1 |\n:::\n", 1, "not '0'")]
    [InlineData(":::table widths=2cm\n| a |\n|---|\n| 1 |\n:::\n", 1, "not '2cm'")]
    [InlineData(":::table rowsFrom=\"\"\n| a |\n|---|\n| 1 |\n:::\n", 1, "'rowsFrom' can't be empty")]
    [InlineData(":::table\nJust text\n:::\n", 1, "holds one pipe table")]
    [InlineData(":::table\n:::\n", 1, "holds one pipe table")]
    [InlineData(":::table\n| a |\n|---|\n| 1 |\n:::if condition=x\n:::\n", 5, "holds one pipe table")]
    [InlineData(":::table\n| a |\n|---|\n| 1 |\n\n| b |\n|---|\n| 2 |\n:::\n", 1, "holds one pipe table")]
    public void TableDirective_FailsAtTheLine(string body, int line, string message)
    {
        var exception = ParseFails(body);

        Assert.Equal(line, exception.Line);
        Assert.Contains(message, exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void TotalsBlock_FromTheDocs_HasNoHeaderAndNoBorders()
    {
        var document = Layout(
            ":::table rowsFrom=totals header=false borders=none widths=\"10.4 4 3\"\n|  |  |  |\n|--|--|-:|\n|  | {{ label }} | {{ amount | currency:EUR }} |\n:::",
            """{ "totals": [ { "label": "Subtotal", "amount": 118.98 }, { "label": "VAT", "amount": 24.99 } ] }""");

        Assert.Equal(["Subtotal", "€118.98", "VAT", "€24.99"], Runs(document).Select(run => run.Text.Trim()));
        // 17.4 cm of widths is more than the text width: the columns scale down together.
        var scale = Math.Min(1, (Right - Left) / (17.4 * Cm));
        Assert.Equal(Left + (10.4 * Cm * scale) + LayoutEngine.CellHorizontalPadding, Run(document, "Subtotal").X, 6);
        Assert.Empty(document.Pages[0].Items.OfType<RectangleItem>());
    }

    [Fact]
    public void DirectiveLinesInATableBody_FailFast_WithoutNesting()
    {
        var body = ":::table\n" + string.Concat(Enumerable.Repeat(":::table\n", 50_000)) + ":::\n";

        var exception = ParseFails(body);

        Assert.Equal(2, exception.Line);
        Assert.Contains("holds one pipe table", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void TableDirective_WithRowsFrom_ThroughThePublicApi_RendersARowPerItem()
    {
        var template = Net.Code.Pdf.Templating.DocumentTemplate.Parse(
            ":::table rowsFrom=lines zebra=true\n| Item | Qty |\n|---|---:|\n| {{ name }} | {{ qty }} |\n:::\n",
            new Net.Code.Pdf.Templating.Abstractions.TemplateOptions { Name = "doc.md" });

        using var pdf = PdfDocument.Open(template.Render(new { lines = new[] { new { name = "Coffee", qty = 3 }, new { name = "Tea", qty = 2 } } }));
        var words = pdf.GetPage(1).GetWords().Select(word => word.Text).ToArray();
        Assert.Equal(["Item", "Qty", "Coffee", "3", "Tea", "2"], words.Take(6));
    }

    [Theory]
    [InlineData("Intro\n\n:::table rowsFrom=lines\ncolumns:\n  - header: Item\ncells:\n  - \"{{ name }}\"\n:::\n", 4, "is a pipe table, not 'columns:' and 'cells:'")]
    [InlineData("Intro\n\n:::table\n\ncells:\n  - a\n:::\n", 5, "is a pipe table")]
    [InlineData("Intro\n\n:::divider\n:::\n", 3, "write a thematic break ('---', after a blank line)")]
    [InlineData("- item\n\n:::if condition=x\n:::divider\n:::\n:::\n", 4, "thematic break")]
    public void RemovedSyntax_FailsNamingWhatToWriteInstead(string body, int line, string message)
    {
        var exception = ParseFails(body);

        Assert.Equal(line, exception.Line);
        Assert.Contains(message, exception.Message, StringComparison.Ordinal);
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
