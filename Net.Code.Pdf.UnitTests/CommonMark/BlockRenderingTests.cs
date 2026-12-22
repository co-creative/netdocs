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
        LayoutEngine.Layout(spec, new FixedResources(), TestContext.Current!.Execution.CancellationToken);

    // Body text only: the page number band is gray.
    private static TextRun[] Runs(LaidOutPage page) =>
        page.Items.OfType<TextRun>().Where(run => run.Color != RgbColor.Gray).ToArray();

    private static TextRun[] Runs(LaidOutDocument document) => document.Pages.SelectMany(Runs).ToArray();

    private static async Task<TextRun> Run(LaidOutDocument document, string text) => await Assert.That(Runs(document)).HasSingleItem(run => run.Text.Trim() == text);

    private static double Width(string text) => text.Length * 0.5 * FontSize;

    [Test]
    public async Task NestedList_IndentsFurther_WithDashMarkers()
    {
        var document = Layout("- a\n- b\n  - c\n  - d\n- e");

        var runs = Runs(document);
        await Assert.That(runs.Select(run => run.Text.Trim())).IsEquivalentTo(["•", "a", "•", "b", "–", "c", "–", "d", "•", "e"], CollectionOrdering.Matching);

        // Level 1: the bullet column, then the gap; level 2 starts at level 1's content.
        var contentLeft = Left + Width("•") + (0.25 * Cm);
        await Assert.That(Math.Round((await Run(document, "a")).X - Width("•") - (0.25 * Cm), 6)).IsEqualTo(Math.Round(Left, 6));
        await Assert.That(Math.Round((await Run(document, "a")).X, 6)).IsEqualTo(Math.Round(contentLeft, 6));
        await Assert.That(Math.Round(runs[4].X, 6)).IsEqualTo(Math.Round(contentLeft, 6));
        await Assert.That(Math.Round((await Run(document, "c")).X, 6)).IsEqualTo(Math.Round(contentLeft + Width("–") + (0.25 * Cm), 6));
        await Assert.That(Math.Round(runs[4].Baseline, 6)).IsEqualTo(Math.Round((await Run(document, "c")).Baseline, 6));
    }

    [Test]
    public async Task OrderedList_FromItsStartNumber_RightAlignedInOneColumn()
    {
        var document = Layout("9. nine\n10. ten\n11. eleven");

        var markers = Runs(document).Where(run => run.Text.EndsWith('.')).ToArray();
        await Assert.That(markers.Select(run => run.Text)).IsEquivalentTo(["9.", "10.", "11."], CollectionOrdering.Matching);
        foreach (var marker in markers)
        {
            await Assert.That(Math.Round(marker.X + marker.Width, 6)).IsEqualTo(Math.Round(Left + Width("10."), 6));
        }
        await Assert.That(Math.Round((await Run(document, "eleven")).X, 6)).IsEqualTo(Math.Round((await Run(document, "nine")).X, 6));
        await Assert.That(Math.Round((await Run(document, "nine")).X, 6)).IsEqualTo(Math.Round(Left + Width("10.") + (0.25 * Cm), 6));
    }

    [Test]
    public async Task OrderedList_KeepsTheSourceDelimiter()
    {
        var document = Layout("3) a\n4) b\n5) c");

        await Assert.That(Runs(document).Where(run => run.Text.EndsWith(')')).Select(run => run.Text)).IsEquivalentTo(["3)", "4)", "5)"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task TightList_HasNoGapBetweenItems_LooseList_HasTheParagraphGap()
    {
        var tight = Layout("- a\n- b\n\nafter");
        var loose = Layout("- a\n\n- b\n\nafter");

        await Assert.That(Math.Round((await Run(tight, "b")).Baseline - (await Run(tight, "a")).Baseline, 6)).IsEqualTo(Math.Round(FontSize, 6));
        await Assert.That(Math.Round((await Run(loose, "b")).Baseline - (await Run(loose, "a")).Baseline, 6)).IsEqualTo(Math.Round(FontSize + LayoutBlockMapper.ParagraphSpaceAfter, 6));

        // Both lists end with the paragraph gap.
        await Assert.That(Math.Round((await Run(tight, "after")).Baseline - (await Run(tight, "b")).Baseline, 6)).IsEqualTo(Math.Round(FontSize + LayoutBlockMapper.ParagraphSpaceAfter, 6));
        await Assert.That(Math.Round((await Run(loose, "after")).Baseline - (await Run(loose, "b")).Baseline, 6)).IsEqualTo(Math.Round(FontSize + LayoutBlockMapper.ParagraphSpaceAfter, 6));
    }

    [Test]
    public async Task TightItem_WithANestedList_HasNoGapsInside_ButTheOuterListEndsWithOne()
    {
        var document = Layout("- a\n  - b\n  - c\n- d\n\nafter");

        await Assert.That(Math.Round((await Run(document, "b")).Baseline - (await Run(document, "a")).Baseline, 6)).IsEqualTo(Math.Round(FontSize, 6));
        await Assert.That(Math.Round((await Run(document, "d")).Baseline - (await Run(document, "c")).Baseline, 6)).IsEqualTo(Math.Round(FontSize, 6));
        await Assert.That(Math.Round((await Run(document, "after")).Baseline - (await Run(document, "d")).Baseline, 6)).IsEqualTo(Math.Round(FontSize + LayoutBlockMapper.ParagraphSpaceAfter, 6));
    }

    [Test]
    public async Task EmptyItem_ShowsItsMarker_OnALineOfItsOwn()
    {
        var document = Layout("-\n- b");

        var bullets = Runs(document).Where(run => run.Text == "•").ToArray();
        await Assert.That(bullets.Length).IsEqualTo(2);
        await Assert.That(Math.Round(bullets[1].Baseline - bullets[0].Baseline, 6)).IsEqualTo(Math.Round(FontSize, 6));
    }

    [Test]
    public async Task ItemWhoseContentBindsToNothing_StillShowsItsMarker()
    {
        var document = Layout("- {{ empty }}\n- b", """{ "empty": "" }""");

        await Assert.That(Runs(document).Count(run => run.Text == "•")).IsEqualTo(2);
    }

    [Test]
    public async Task ItemStartingWithANestedList_ShowsBothMarkersOnTheFirstLine()
    {
        var document = Layout("- - a");

        var runs = Runs(document);
        await Assert.That(runs.Select(run => run.Text.Trim())).IsEquivalentTo(["•", "–", "a"], CollectionOrdering.Matching);
        foreach (var run in runs)
        {
            await Assert.That(Math.Round(run.Baseline, 6)).IsEqualTo(Math.Round(runs[0].Baseline, 6));
        }
    }

    [Test]
    public async Task BlockQuote_IsIndented_WithAnAccentRuleOverItsContent()
    {
        var document = Layout("before\n\n> one\n>\n> two\n\nafter");

        await Assert.That(Math.Round((await Run(document, "before")).X, 6)).IsEqualTo(Math.Round(Left, 6));
        await Assert.That(Math.Round((await Run(document, "one")).X, 6)).IsEqualTo(Math.Round(Left + (0.6 * Cm), 6));
        await Assert.That(Math.Round((await Run(document, "two")).X, 6)).IsEqualTo(Math.Round(Left + (0.6 * Cm), 6));
        await Assert.That(Math.Round((await Run(document, "after")).X, 6)).IsEqualTo(Math.Round(Left, 6));

        var rule = await Assert.That(document.Pages[0].Items.OfType<LineItem>()).HasSingleItem();
        await Assert.That(rule.Thickness).IsEqualTo(LayoutEngine.QuoteRuleWidth);
        await Assert.That(rule.Color).IsEqualTo(RgbColor.DefaultAccent);
        await Assert.That(Math.Round(rule.X1, 6)).IsEqualTo(Math.Round(Left + (LayoutEngine.QuoteRuleWidth / 2), 6));
        await Assert.That(Math.Round(rule.X2, 6)).IsEqualTo(Math.Round(rule.X1, 6));
        await Assert.That(Math.Round(rule.Y1, 6)).IsEqualTo(Math.Round((await Run(document, "one")).Baseline - (0.8 * FontSize), 6));
        await Assert.That(Math.Round(rule.Y2, 6)).IsEqualTo(Math.Round((await Run(document, "two")).Baseline + (0.2 * FontSize), 6));
    }

    [Test]
    public async Task NestedQuotes_EachHaveTheirRule()
    {
        var document = Layout("> outer\n>> inner");

        var rules = document.Pages[0].Items.OfType<LineItem>().OrderBy(rule => rule.X1).ToArray();
        await Assert.That(rules.Length).IsEqualTo(2);
        await Assert.That(Math.Round(rules[1].X1, 6)).IsEqualTo(Math.Round(Left + (0.6 * Cm) + (LayoutEngine.QuoteRuleWidth / 2), 6));
        await Assert.That(Math.Round((await Run(document, "inner")).X, 6)).IsEqualTo(Math.Round(Left + (1.2 * Cm), 6));
        await Assert.That(rules[0].Y1 < rules[1].Y1).IsTrue();
    }

    [Test]
    public async Task QuoteAcrossAPageBreak_BothPartsAreIndented_AndHaveTheRule()
    {
        var lines = Enumerable.Range(1, 120).Select(i => $"> line{i}\n>");
        var document = Layout(string.Join('\n', lines));

        await Assert.That(document.Pages.Count >= 2).IsTrue();
        foreach (var page in document.Pages)
        {
            var runs = Runs(page);
            foreach (var run in runs)
            {
                await Assert.That(Math.Round(run.X, 6)).IsEqualTo(Math.Round(Left + (0.6 * Cm), 6));
            }
            var rule = await Assert.That(page.Items.OfType<LineItem>()).HasSingleItem();
            await Assert.That(Math.Round(rule.Y1, 6)).IsEqualTo(Math.Round(runs.Min(run => run.Baseline) - (0.8 * FontSize), 6));
            await Assert.That(Math.Round(rule.Y2, 6)).IsEqualTo(Math.Round(runs.Max(run => run.Baseline) + (0.2 * FontSize), 6));
            await Assert.That(rule.Y2 <= Bottom + 1e-6).IsTrue();
        }
    }

    [Test]
    public async Task ListItemAcrossAPageBreak_KeepsItsMarkerWithTheFirstLine()
    {
        // A paragraph that fills page 1 but for less than a line (after its gap).
        var lineCount = (int)Math.Floor((Bottom - Top) / FontSize);
        var filler = string.Join("  \n", Enumerable.Range(1, lineCount).Select(i => $"f{i}"));
        var document = Layout($"{filler}\n\n- first\n- second");

        var page1 = Runs(document.Pages[0]);
        var page2 = Runs(document.Pages[1]);
        await Assert.That(page1).DoesNotContain(run => run.Text is "•" or "first");
        await Assert.That(page2.Select(run => run.Text.Trim())).IsEquivalentTo(["•", "first", "•", "second"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task HeadingInsideAListItem_MovesWithTheNextBlock()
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

        await Assert.That(Runs(document.Pages[0])).IsEmpty();
        await Assert.That(Runs(document.Pages[1]).Select(run => run.Text.Trim())).IsEquivalentTo(["•", "Title", "body"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task ContainersIndentingAwayTheBodyWidth_FailNamingTheBlock()
    {
        var body = string.Concat(Enumerable.Repeat(">", 40)) + " deep";

        var exception = Assert.ThrowsExactly<InvalidOperationException>(() => Layout(body));

        await Assert.That(exception.Message).Contains("blocks[0] is indented", StringComparison.Ordinal);
    }

    [Test]
    public async Task NestedList_RendersToPdf_WithItsTextInOrder()
    {
        var bytes = DocumentTemplateRenderer.RenderToBytes(
            Bind("1. **First** item\n2. Second item\n   - nested *one*\n   - nested two\n\n> quoted"),
            new AssetLoader(new InMemoryAssetProvider([])),
            null,
            PdfArchiveOptions.None,
            CancellationToken.None);

        using var pdf = PdfDocument.Open(bytes);
        var words = pdf.GetPage(1).GetWords().Select(word => word.Text).ToArray();
        await Assert.That(words).IsEquivalentTo(["1.", "First", "item", "2.", "Second", "item", "–", "nested", "one", "–", "nested", "two", "quoted", "1", "/", "1"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task CodeBlock_KeepsSpacesAndLines_OnABackgroundDrawnFirst()
    {
        var document = Layout("```\na   b\n\tc\n\nd\n```\n\nafter");

        var items = document.Pages[0].Items;
        var background = await Assert.That(items.OfType<RectangleItem>()).HasSingleItem();
        await Assert.That(background.Fill).IsEqualTo(LayoutEngine.CodeBackground);
        var code = Runs(document).Where(run => run.Style.Code).ToArray();
        await Assert.That(code.Select(run => run.Text)).IsEquivalentTo(["a   b", "    c", "d"], CollectionOrdering.Matching);
        await Assert.That(items.ToList().IndexOf(background) < items.ToList().IndexOf(code[0])).IsTrue();
        foreach (var run in code)
        {
            await Assert.That(Math.Round(run.X, 6)).IsEqualTo(Math.Round(Left + LayoutEngine.CodePadding, 6));
        }

        // Four lines (the empty one included) inside the padding.
        await Assert.That(Math.Round(background.X, 6)).IsEqualTo(Math.Round(Left, 6));
        await Assert.That(Math.Round(background.Width, 6)).IsEqualTo(Math.Round(Right - Left, 6));
        await Assert.That(Math.Round(background.Height, 6)).IsEqualTo(Math.Round((2 * LayoutEngine.CodePadding) + (4 * FontSize), 6));
        await Assert.That(Math.Round(code[2].Baseline - code[0].Baseline, 6)).IsEqualTo(Math.Round(3 * FontSize, 6));
        await Assert.That(Math.Round((await Run(document, "after")).Baseline, 6)).IsEqualTo(Math.Round(background.Top + background.Height + LayoutBlockMapper.ParagraphSpaceAfter + (0.8 * FontSize), 6));
    }

    [Test]
    public async Task CodeBlock_LineTooLong_BreaksAtTheCharacterThatNoLongerFits()
    {
        var document = Layout("```\n" + new string('x', 200) + "\n```");

        var code = Runs(document).Where(run => run.Style.Code).ToArray();
        var perLine = (int)Math.Floor((Right - Left - (2 * LayoutEngine.CodePadding)) / Width("x"));
        await Assert.That(code[0].Text.Length).IsEqualTo(perLine);
        await Assert.That(code.Sum(run => run.Text.Length)).IsEqualTo(200);
        foreach (var run in code)
        {
            await Assert.That(run.X + run.Width <= Right - LayoutEngine.CodePadding + 1e-6).IsTrue();
        }
    }

    [Test]
    public async Task CodeBlock_BindsPlaceholdersAsLiteralText()
    {
        var document = Layout("```\nvalue: {{ v }}\n```", """{ "v": "**x**\nnext" }""");

        await Assert.That(Runs(document).Where(run => run.Style.Code).Select(run => run.Text)).IsEquivalentTo(["value: **x**", "next"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task CodeBlockAcrossAPageBreak_EachPartHasItsBackground()
    {
        var lines = string.Join('\n', Enumerable.Range(1, 120).Select(i => $"line {i}"));
        var document = Layout($"```\n{lines}\n```");

        await Assert.That(document.Pages.Count).IsEqualTo(2);
        var total = 0;
        foreach (var page in document.Pages)
        {
            var background = await Assert.That(page.Items.OfType<RectangleItem>()).HasSingleItem();
            var runs = Runs(page).Where(run => run.Style.Code).ToArray();
            await Assert.That(Math.Round(background.Height, 6)).IsEqualTo(Math.Round((2 * LayoutEngine.CodePadding) + (runs.Length * FontSize), 6));
            await Assert.That(background.Top + background.Height <= Bottom + 1e-6).IsTrue();
            total += runs.Length;
        }

        await Assert.That(total).IsEqualTo(120);
    }

    [Test]
    public async Task CodeBlockInAListItem_SitsInTheItemsFrame_WithTheMarkerOnItsFirstLine()
    {
        var document = Layout("- ```\n  code\n  ```");

        var marker = await Run(document, "•");
        var background = await Assert.That(document.Pages[0].Items.OfType<RectangleItem>()).HasSingleItem();
        var code = await Run(document, "code");
        await Assert.That(Math.Round(background.X, 6)).IsEqualTo(Math.Round(Left + Width("•") + (0.25 * Cm), 6));
        await Assert.That(Math.Round(marker.Baseline, 6)).IsEqualTo(Math.Round(code.Baseline, 6));
    }

    [Test]
    public async Task CodeBlock_RendersToPdf_InTheCodeFont_WithItsSpaces()
    {
        var bytes = DocumentTemplateRenderer.RenderToBytes(
            Bind("```\na   b\n```"),
            new AssetLoader(new InMemoryAssetProvider([])),
            null,
            PdfArchiveOptions.None,
            CancellationToken.None);

        using var pdf = PdfDocument.Open(bytes);
        var page = pdf.GetPage(1);
        await Assert.That(page.Text).StartsWith("a   b", StringComparison.Ordinal);
        foreach (var letter in page.Letters.Where(letter => letter.Value is "a" or "b"))
        {
            await Assert.That(letter.FontName).EndsWith("Courier", StringComparison.Ordinal);
        }
    }

    [Test]
    public async Task CodeBlock_UsesTheCodeFont_ForArchivingAndCharacterChecks()
    {
        var compiler = new MarkdownTemplateDocumentCompiler("---\ndocumentTitle: T\n---\n```\nŁ\n```", "t.md");
        await Assert.That(compiler.UsesCodeFont).IsTrue();

        var spec = compiler.Bind(JsonDocument.Parse("{}").RootElement, new RecordReference(0, null), CultureInfo.InvariantCulture).Spec;
        var error = await Assert.That(Net.Code.Pdf.Templating.Validation.DocumentTemplateSpecValidator.ValidateRecord(spec)).HasSingleItem();
        await Assert.That(error).Contains("theme.codeFontName", StringComparison.Ordinal);
    }

    [Test]
    public async Task ThematicBreak_IsADividerAcrossItsFrame()
    {
        var document = Layout("a\n\n---\n\n> b\n>\n> ***");

        var dividers = document.Pages[0].Items.OfType<LineItem>().Where(line => line.Thickness == LayoutEngine.DividerThickness).ToArray();
        await Assert.That(dividers.Length).IsEqualTo(2);
        await Assert.That(Math.Round(dividers[0].X1, 6)).IsEqualTo(Math.Round(Left, 6));
        await Assert.That(Math.Round(dividers[0].X2, 6)).IsEqualTo(Math.Round(Right, 6));
        await Assert.That(Math.Round(dividers[1].X1, 6)).IsEqualTo(Math.Round(Left + (0.6 * Cm), 6));
        await Assert.That(Math.Round(dividers[1].X2, 6)).IsEqualTo(Math.Round(Right, 6));
        await Assert.That(dividers[0].Y1 > (await Run(document, "a")).Baseline && dividers[0].Y1 < (await Run(document, "b")).Baseline).IsTrue();
    }

    [Test]
    [Arguments("Title\n=====", 18)]
    [Arguments("Title\n-----", 14)]
    public async Task SetextHeading_IsSetAsAHeadingOfItsLevel(string markdown, double fontSize)
    {
        var title = await Run(Layout(markdown + "\n\ntext"), "Title");

        await Assert.That(title.FontSize).IsEqualTo(fontSize);
        await Assert.That(title.Style.Bold).IsTrue();
    }

    [Test]
    public async Task ImageParagraph_IsAFlowImage_AtItsNaturalSize_LeftAligned()
    {
        var document = Layout("![Logo](logo.png)\n\n- ![]({{ mark }})", """{ "mark": "mark.png" }""");

        var images = document.Pages[0].Items.OfType<ImageItem>().ToArray();
        await Assert.That(images.Select(image => image.ImagePath)).IsEquivalentTo(["logo.png", "mark.png"], CollectionOrdering.Matching);
        await Assert.That((images[0].X, images[0].Top, images[0].Width, images[0].Height)).IsEqualTo((Left, Top, 200d, 100d));
        await Assert.That(Math.Round(images[1].X, 6)).IsEqualTo(Math.Round(Left + Width("•") + (0.25 * Cm), 6));
        await Assert.That(Math.Round((await Run(document, "•")).Baseline, 6)).IsEqualTo(Math.Round(images[1].Top + (0.8 * FontSize), 6));
    }

    [Test]
    public async Task ImageParagraph_RendersTheImage_AndAMissingOneFailsAtItsLine()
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
            await Assert.That(pdf.GetPage(1).GetImages().Count()).IsEqualTo(2);
        }

        var exception = Assert.ThrowsExactly<Net.Code.Pdf.Templating.DocumentTemplateException>(() => template.Render(new { other = "missing.png" }));
        await Assert.That(exception.Line).IsEqualTo(5);
        await Assert.That(exception.Message).Contains("missing.png", StringComparison.Ordinal);
    }

    // A marker fails as a missing glyph in the text does: naming the font, the character and the record.
    [Test]
    [Arguments("Intro\n\n- item\n")]
    [Arguments("Intro\n\nitem\u2022\n")]
    public async Task DeclaredFontWithoutTheBullet_FailsAsAMissingGlyphInTheText(string body)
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

        var exception = Assert.ThrowsExactly<Net.Code.Pdf.Templating.DocumentTemplateException>(() => template.Render(new { }));

        await Assert.That(exception.Message).Contains("Font Plain (plain.ttf) has no glyph for '\u2022' (U+2022); declare a TrueType font that has it", StringComparison.Ordinal);
        await Assert.That(exception.Message).Contains("for record 1", StringComparison.Ordinal);
    }

    [Test]
    public async Task MissingGlyph_InAValue_NamesItsDataPathAndLine()
    {
        var font = new SyntheticTrueTypeFont();
        foreach (var character in "Dear Ab".Distinct().Order())
        {
            font.Map(character);
        }

        var template = Net.Code.Pdf.Templating.DocumentTemplate.Parse(
            "---\nfonts:\n  Plain:\n    regular: plain.ttf\ntheme:\n  fontName: Plain\n  pageNumberText: \"\"\n---\nDear {{ a.first }} {{ a.last }}\n",
            new Net.Code.Pdf.Templating.Abstractions.TemplateOptions
            {
                Name = "doc.md",
                Assets = new InMemoryAssetProvider([new KeyValuePair<string, byte[]>("plain.ttf", font.Build())])
            });

        var exception = Assert.ThrowsExactly<Net.Code.Pdf.Templating.DocumentTemplateException>(() => template.Render(new { a = new { first = "A", last = "Ab\u5C71" } }));

        await Assert.That(exception.Message).Contains("(U+5C71) in 'a.last'; declare", StringComparison.Ordinal);
        await Assert.That(exception.Line).IsEqualTo(9);
    }

    [Test]
    public async Task CodeBlock_WithCarriageReturns_StartsNewLinesInsteadOfPrintingThem()
    {
        var document = Layout("```\r\nfirst\r\n{{ v }}\r\n```\r\n", """{ "v": "a\r\nb\rc" }""");

        await Assert.That(Runs(document).Where(run => run.Style.Code).Select(run => run.Text)).IsEquivalentTo(["first", "a", "b", "c"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task PipeTable_HasAHeaderRowAndItsRows_WithTheDelimiterRowsAlignment()
    {
        var document = Layout("| Item | Amount |\n|------|-------:|\n| a | 1 |\n| b | 22 |\n| c | 333 |");

        var runs = Runs(document);
        await Assert.That(runs.Select(run => run.Text.Trim())).IsEquivalentTo(["Item", "Amount", "a", "1", "b", "22", "c", "333"], CollectionOrdering.Matching);
        foreach (var run in runs.Take(2))
        {
            await Assert.That(run.Style).IsEqualTo(new FontStyle(Bold: true, Italic: false));
        }
        foreach (var run in runs.Take(2))
        {
            await Assert.That(run.Color).IsEqualTo(RgbColor.White);
        }
        foreach (var run in runs.Skip(2))
        {
            await Assert.That(run.Style).IsEqualTo(FontStyle.Regular);
        }

        // Two columns share the width; the second is right-aligned, the first (no colon) left-aligned.
        var amountsRight = Right - LayoutEngine.CellHorizontalPadding;
        foreach (var text in new[] { "1", "22", "333" })
        {
            await Assert.That(Math.Round((await Run(document, text)).X + (await Run(document, text)).Width, 6)).IsEqualTo(Math.Round(amountsRight, 6));
        }
        foreach (var text in new[] { "a", "b", "c" })
        {
            await Assert.That(Math.Round((await Run(document, text)).X, 6)).IsEqualTo(Math.Round(Left + LayoutEngine.CellHorizontalPadding, 6));
        }
        await Assert.That(document.Pages[0].Items.OfType<RectangleItem>().Count(rectangle => rectangle.Stroke is not null && rectangle.X == Left)).IsEqualTo(4);
    }

    [Test]
    public async Task PipeTableCells_HoldInlineMarkdown_EscapedPipes_AndFilters()
    {
        var document = Layout(
            "| **Total** *due* | Link |\n|---|---|\n| a \\| b `c` | [pay](https://pay.example/{{ id }}) {{ amount | currency:EUR }} |",
            """{ "id": 7, "amount": 1234.5 }""");

        var runs = Runs(document);
        await Assert.That((await Run(document, "Total")).Style).IsEqualTo(new FontStyle(Bold: true, Italic: false));
        await Assert.That((await Run(document, "due")).Style).IsEqualTo(new FontStyle(Bold: true, Italic: true));
        await Assert.That((await Assert.That(runs).HasSingleItem(run => run.Text.StartsWith("a | b", StringComparison.Ordinal))).Style).IsEqualTo(FontStyle.Regular);
        await Assert.That((await Run(document, "c")).Style).IsEqualTo(new FontStyle(false, false, Code: true));
        await Assert.That(runs).Contains(run => run.Text.Contains("1,234.50", StringComparison.Ordinal));

        // A link in a body cell is in the accent colour (the header row's fill) and clickable.
        var accent = document.Pages[0].Items.OfType<RectangleItem>().First(rectangle => rectangle.Fill is not null).Fill;
        await Assert.That((await Run(document, "pay")).Color).IsEqualTo(accent);
        var link = await Assert.That(document.Pages[0].Items.OfType<LinkItem>()).HasSingleItem();
        await Assert.That(link.Uri).IsEqualTo("https://pay.example/7");
        await Assert.That(Math.Round(link.X, 6)).IsEqualTo(Math.Round((await Run(document, "pay")).X, 6));
    }

    [Test]
    public async Task LinkInTheHeaderRow_StaysWhite()
    {
        var document = Layout("| [Docs](https://example.com) |\n|---|\n| a |");

        await Assert.That((await Run(document, "Docs")).Color).IsEqualTo(RgbColor.White);
        await Assert.That(document.Pages[0].Items.OfType<LinkItem>()).HasSingleItem();
    }

    [Test]
    public async Task PipeTableInAListItem_SitsInTheItemsFrame()
    {
        var document = Layout("- item\n\n  | a |\n  |---|\n  | 1 |");

        var contentLeft = Left + Width("•") + (0.25 * Cm);
        await Assert.That(Math.Round((await Run(document, "a")).X, 6)).IsEqualTo(Math.Round(contentLeft + LayoutEngine.CellHorizontalPadding, 6));
        foreach (var rectangle in document.Pages[0].Items.OfType<RectangleItem>())
        {
            await Assert.That((rectangle.X, rectangle.Width)).IsEqualTo((contentLeft, Right - contentLeft));
        }
    }

    [Test]
    public async Task PipeTable_RendersToPdf_WithItsTextInOrder()
    {
        var bytes = DocumentTemplateRenderer.RenderToBytes(
            Bind("| Item | Amount |\n|---|---:|\n| **Coffee** | 3 |\n| Tea *green* | 2 |"),
            new AssetLoader(new InMemoryAssetProvider([])),
            null,
            PdfArchiveOptions.None,
            CancellationToken.None);

        using var pdf = PdfDocument.Open(bytes);
        var words = pdf.GetPage(1).GetWords().Select(word => word.Text).ToArray();
        await Assert.That(words).IsEquivalentTo(["Item", "Amount", "Coffee", "3", "Tea", "green", "2", "1", "/", "1"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task PipeTable_ThroughThePublicApi_AlignsLeftCentreAndRight()
    {
        var template = Net.Code.Pdf.Templating.DocumentTemplate.Parse(
            "| Left | Centre | Right |\n|:---|:---:|---:|\n| a | b | {{ amount | currency:EUR }} |\n",
            new Net.Code.Pdf.Templating.Abstractions.TemplateOptions { Name = "doc.md" });

        using var pdf = PdfDocument.Open(template.Render(new { amount = 1234.5 }));
        var page = pdf.GetPage(1);
        var words = page.GetWords().ToArray();
        await Assert.That(words.Take(5).Select(word => word.Text)).IsEquivalentTo(["Left", "Centre", "Right", "a", "b"], CollectionOrdering.Matching);

        // Three equal columns: "a" starts near the left edge, "b" is centred, the amount ends near the right edge.
        var left = Left;
        var third = (Right - Left) / 3;
        var b = words[4].BoundingBox;
        await Assert.That(words[3].BoundingBox.Left - left).IsBetween(0, 0.2 * Cm);
        await Assert.That(Math.Round((b.Left + b.Right) / 2, 0)).IsEqualTo(Math.Round(left + (1.5 * third), 0));
        var amountRight = words.Where(word => word.Text.Contains("234", StringComparison.Ordinal)).Max(word => word.BoundingBox.Right);
        await Assert.That(Right - amountRight).IsBetween(0, 0.2 * Cm);
    }

    [Test]
    public async Task CodeInAPipeTableCell_UsesTheCodeFont_ForArchivingAndCharacterChecks()
    {
        var compiler = new MarkdownTemplateDocumentCompiler("---\ndocumentTitle: T\n---\n| a |\n|---|\n| `Ł` |", "t.md");
        await Assert.That(compiler.UsesCodeFont).IsTrue();

        var spec = compiler.Bind(JsonDocument.Parse("{}").RootElement, new RecordReference(0, null), CultureInfo.InvariantCulture).Spec;
        var error = await Assert.That(Net.Code.Pdf.Templating.Validation.DocumentTemplateSpecValidator.ValidateRecord(spec)).HasSingleItem();
        await Assert.That(error).Contains("theme.codeFontName", StringComparison.Ordinal);
        await Assert.That(error).Contains("rows[0][0]", StringComparison.Ordinal);
    }

    [Test]
    public async Task CharacterOutsideWinAnsi_InAPipeTableHeader_FailsForTheBodyFont()
    {
        var spec = Bind("| Ł |\n|---|\n| a |");

        var error = await Assert.That(Net.Code.Pdf.Templating.Validation.DocumentTemplateSpecValidator.ValidateRecord(spec)).HasSingleItem();
        await Assert.That(error).Contains("columns[0].header", StringComparison.Ordinal);
        await Assert.That(error).Contains("theme.fontName", StringComparison.Ordinal);
    }

    [Test]
    [Arguments("Intro\n\n| a |  |\n|---|---|\n| 1 | 2 |\n", "header cells can't be empty")]
    [Arguments("Intro\n\n| a | b |\n|---|---|\n", "at least one row")]
    public async Task PipeTable_WithAnEmptyHeaderCellOrNoRows_FailsAtItsLine(string body, string message)
    {
        var exception = Assert.ThrowsExactly<Net.Code.Pdf.Templating.DocumentTemplateException>(() => Net.Code.Pdf.Templating.DocumentTemplate.Parse(body, new Net.Code.Pdf.Templating.Abstractions.TemplateOptions { Name = "doc.md" }));

        await Assert.That(exception.Line).IsEqualTo(3);
        await Assert.That(exception.Message).Contains(message, StringComparison.Ordinal);
    }

    private static Net.Code.Pdf.Templating.DocumentTemplateException ParseFails(string body) =>
        Assert.ThrowsExactly<Net.Code.Pdf.Templating.DocumentTemplateException>(() => Net.Code.Pdf.Templating.DocumentTemplate.Parse(body, new Net.Code.Pdf.Templating.Abstractions.TemplateOptions { Name = "doc.md" }));

    [Test]
    public async Task TableDirective_WithRowsFrom_RepeatsItsBodyRowPerItem_ItemFirstThenRecord()
    {
        var document = Layout(
            ":::table rowsFrom=lines\n| {{ label }} | Amount |\n|---|---:|\n| {{ name }} *{{ unit }}* | **{{ amount | currency:EUR }}** |\n:::",
            """{ "label": "Item", "unit": "pc", "lines": [ { "name": "a", "amount": 1 }, { "name": "b", "amount": 22, "unit": "kg" } ] }""");

        var runs = Runs(document);
        await Assert.That(runs.Select(run => run.Text.Trim())).IsEquivalentTo(["Item", "Amount", "a", "pc", "€1.00", "b", "kg", "€22.00"], CollectionOrdering.Matching);
        await Assert.That((await Run(document, "pc")).Style).IsEqualTo(new FontStyle(Bold: false, Italic: true));
        await Assert.That((await Run(document, "€22.00")).Style).IsEqualTo(new FontStyle(Bold: true, Italic: false));
        await Assert.That(Math.Round((await Run(document, "€22.00")).X + (await Run(document, "€22.00")).Width, 6)).IsEqualTo(Math.Round(Right - LayoutEngine.CellHorizontalPadding, 6));
    }

    [Test]
    public async Task TableDirective_WithoutRowsFrom_KeepsItsRowsStatic_WithZebraAndBorders()
    {
        var document = Layout(":::table zebra=true borders=none\n| a |\n|---|\n| {{ x }} |\n| 2 |\n:::", """{ "x": 1 }""");

        await Assert.That(Runs(document).Select(run => run.Text.Trim())).IsEquivalentTo(["a", "1", "2"], CollectionOrdering.Matching);
        var rectangles = document.Pages[0].Items.OfType<RectangleItem>().ToArray();
        await Assert.That(rectangles).DoesNotContain(rectangle => rectangle.Stroke is not null);
        await Assert.That(rectangles).Contains(rectangle => rectangle.Fill == LayoutEngine.ZebraColor);
    }

    [Test]
    public async Task TableDirective_WithHeaderFalse_HidesTheHeaderRow_WhoseCellsMayBeEmpty()
    {
        var document = Layout(":::table header=false\n|  |  |\n|---|---|\n| a | b |\n:::");

        await Assert.That(Runs(document).Select(run => run.Text.Trim())).IsEquivalentTo(["a", "b"], CollectionOrdering.Matching);
        var rectangles = document.Pages[0].Items.OfType<RectangleItem>().ToArray();
        await Assert.That(rectangles).DoesNotContain(rectangle => rectangle.Fill is not null);
        await Assert.That(Math.Round(rectangles.Min(rectangle => rectangle.Top), 6)).IsEqualTo(Math.Round(Top, 6));
    }

    [Test]
    public async Task TableDirective_Widths_SetColumnsInCm_AndStarsShareTheRest()
    {
        var document = Layout(":::table widths=\"2 * 3\"\n| a | b | c |\n|---|---|---|\n| 1 | 2 | 3 |\n:::");

        var widths = document.Pages[0].Items.OfType<RectangleItem>()
            .Where(rectangle => rectangle.Stroke is not null)
            .GroupBy(rectangle => rectangle.X)
            .OrderBy(group => group.Key)
            .Select(group => group.First().Width)
            .ToArray();
        await Assert.That(widths.Length).IsEqualTo(3);
        await Assert.That(Math.Round(widths[0], 6)).IsEqualTo(Math.Round(2 * Cm, 6));
        await Assert.That(Math.Round(widths[1], 6)).IsEqualTo(Math.Round(Right - Left - (5 * Cm), 6));
        await Assert.That(Math.Round(widths[2], 6)).IsEqualTo(Math.Round(3 * Cm, 6));
    }

    [Test]
    public async Task TableDirective_CellsUseTheDocumentsLinkReferences()
    {
        var document = Layout("[pay]: https://pay.example\n\n:::table\n| a |\n|---|\n| [Pay][pay] |\n:::");

        await Assert.That((await Assert.That(document.Pages[0].Items.OfType<LinkItem>()).HasSingleItem()).Uri).IsEqualTo("https://pay.example");
    }

    [Test]
    public async Task CodeInATableDirective_UsesTheCodeFont()
    {
        var compiler = new MarkdownTemplateDocumentCompiler("---\ndocumentTitle: T\n---\n:::table rowsFrom=lines\n| a |\n|---|\n| `{{ x }}` |\n:::", "t.md");

        await Assert.That(compiler.UsesCodeFont).IsTrue();
    }

    [Test]
    public async Task HeaderCellBindingToNothing_FailsNamingThePipeTableAndHeaderFalse()
    {
        var spec = Bind(":::table rowsFrom=lines\n| {{ label }} |\n|---|\n| {{ x }} |\n:::", """{ "label": "", "lines": [ { "x": 1 } ] }""");

        var error = await Assert.That(Net.Code.Pdf.Templating.Validation.DocumentTemplateSpecValidator.ValidateRecord(spec)).HasSingleItem();
        await Assert.That(error).Contains("columns[0].header: the pipe table's header cell is empty", StringComparison.Ordinal);
        await Assert.That(error).Contains("header=false", StringComparison.Ordinal);
    }

    [Test]
    [Arguments(":::table rowsFrom=lines\n| a |\n|---|\n| 1 |\n| 2 |\n:::\n", 5, "exactly one body row")]
    [Arguments(":::table rowsFrom=lines\n| a |\n|---|\n:::\n", 2, "exactly one body row")]
    [Arguments(":::table\n| a |  |\n|---|---|\n| 1 | 2 |\n:::\n", 2, "header=false")]
    [Arguments(":::table widths=\"1 2\"\n| a |\n|---|\n| 1 |\n:::\n", 1, "'widths' has 2 entries but the table has 1 columns")]
    [Arguments(":::table widths=0\n| a |\n|---|\n| 1 |\n:::\n", 1, "not '0'")]
    [Arguments(":::table widths=2cm\n| a |\n|---|\n| 1 |\n:::\n", 1, "not '2cm'")]
    [Arguments(":::table rowsFrom=\"\"\n| a |\n|---|\n| 1 |\n:::\n", 1, "'rowsFrom' can't be empty")]
    [Arguments(":::table\nJust text\n:::\n", 1, "holds one pipe table")]
    [Arguments(":::table\n:::\n", 1, "holds one pipe table")]
    [Arguments(":::table\n| a |\n|---|\n| 1 |\n:::if condition=x\n:::\n", 5, "holds one pipe table")]
    [Arguments(":::table\n| a |\n|---|\n| 1 |\n\n| b |\n|---|\n| 2 |\n:::\n", 1, "holds one pipe table")]
    public async Task TableDirective_FailsAtTheLine(string body, int line, string message)
    {
        var exception = ParseFails(body);

        await Assert.That(exception.Line).IsEqualTo(line);
        await Assert.That(exception.Message).Contains(message, StringComparison.Ordinal);
    }

    [Test]
    public async Task TotalsBlock_FromTheDocs_HasNoHeaderAndNoBorders()
    {
        var document = Layout(
            ":::table rowsFrom=totals header=false borders=none widths=\"10.4 4 3\"\n|  |  |  |\n|--|--|-:|\n|  | {{ label }} | {{ amount | currency:EUR }} |\n:::",
            """{ "totals": [ { "label": "Subtotal", "amount": 118.98 }, { "label": "VAT", "amount": 24.99 } ] }""");

        await Assert.That(Runs(document).Select(run => run.Text.Trim())).IsEquivalentTo(["Subtotal", "€118.98", "VAT", "€24.99"], CollectionOrdering.Matching);
        // 17.4 cm of widths is more than the text width: the columns scale down together.
        var scale = Math.Min(1, (Right - Left) / (17.4 * Cm));
        await Assert.That(Math.Round((await Run(document, "Subtotal")).X, 6)).IsEqualTo(Math.Round(Left + (10.4 * Cm * scale) + LayoutEngine.CellHorizontalPadding, 6));
        await Assert.That(document.Pages[0].Items.OfType<RectangleItem>()).IsEmpty();
    }

    [Test]
    public async Task DirectiveLinesInATableBody_FailFast_WithoutNesting()
    {
        var body = ":::table\n" + string.Concat(Enumerable.Repeat(":::table\n", 50_000)) + ":::\n";

        var exception = ParseFails(body);

        await Assert.That(exception.Line).IsEqualTo(2);
        await Assert.That(exception.Message).Contains("holds one pipe table", StringComparison.Ordinal);
    }

    [Test]
    public async Task TableDirective_WithRowsFrom_ThroughThePublicApi_RendersARowPerItem()
    {
        var template = Net.Code.Pdf.Templating.DocumentTemplate.Parse(
            ":::table rowsFrom=lines zebra=true\n| Item | Qty |\n|---|---:|\n| {{ name }} | {{ qty }} |\n:::\n",
            new Net.Code.Pdf.Templating.Abstractions.TemplateOptions { Name = "doc.md" });

        using var pdf = PdfDocument.Open(template.Render(new { lines = new[] { new { name = "Coffee", qty = 3 }, new { name = "Tea", qty = 2 } } }));
        var words = pdf.GetPage(1).GetWords().Select(word => word.Text).ToArray();
        await Assert.That(words.Take(6)).IsEquivalentTo(["Item", "Qty", "Coffee", "3", "Tea", "2"], CollectionOrdering.Matching);
    }

    [Test]
    [Arguments("Intro\n\n:::table rowsFrom=lines\ncolumns:\n  - header: Item\ncells:\n  - \"{{ name }}\"\n:::\n", 4, "is a pipe table, not 'columns:' and 'cells:'")]
    [Arguments("Intro\n\n:::table\n\ncells:\n  - a\n:::\n", 5, "is a pipe table")]
    [Arguments("Intro\n\n:::divider\n:::\n", 3, "write a thematic break ('---', after a blank line)")]
    [Arguments("- item\n\n:::if condition=x\n:::divider\n:::\n:::\n", 4, "thematic break")]
    public async Task RemovedSyntax_FailsNamingWhatToWriteInstead(string body, int line, string message)
    {
        var exception = ParseFails(body);

        await Assert.That(exception.Line).IsEqualTo(line);
        await Assert.That(exception.Message).Contains(message, StringComparison.Ordinal);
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
