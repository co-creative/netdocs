using System.Globalization;
using System.Text.Json;
using Net.Code.Pdf.Templating;
using Net.Code.Pdf.Templating.Rendering.Fonts;
using Net.Code.Pdf.Templating.Rendering.Images;
using Net.Code.Pdf.Templating.Rendering.Layout;
using Net.Code.Pdf.Templating.Services;

namespace Net.Code.Pdf.UnitTests;

/// <summary>
/// Book typesetting (issue #4, openspec add-book-typesetting-text): line height, first-line indent, image captions and
/// boxed quotes, laid out with a font whose line spacing is exactly its size.
/// </summary>
public sealed class BookTypesettingTests
{
    private const double Cm = 72d / 2.54d;

    private const string LongText =
        "Economics is about choices: what to make, how to make it and who gets it. Every choice has a price, " +
        "and the price is what you give up. That is the whole book in two sentences, and the rest explains them.";

    private static LaidOutDocument Layout(string body, string frontMatter = "documentTitle: T")
    {
        var spec = new MarkdownTemplateDocumentCompiler($"---\n{frontMatter}\n---\n{body}", "t.md")
            .Bind(JsonDocument.Parse("{}").RootElement, new RecordReference(0, null), CultureInfo.InvariantCulture)
            .Spec;
        return LayoutEngine.Layout(spec, new FixedResources(), TestContext.Current!.Execution.CancellationToken);
    }

    // The body text runs of a page, without the page number band.
    private static TextRun[] Runs(LaidOutPage page, double fontSize) =>
        page.Items.OfType<TextRun>().Where(run => Math.Abs(run.FontSize - fontSize) < 1e-6).ToArray();

    private static double[] Baselines(LaidOutPage page, double fontSize) =>
        Runs(page, fontSize).Select(run => Math.Round(run.Baseline, 4)).Distinct().Order().ToArray();

    // --- Line height ---------------------------------------------------------------------------------------------

    [Test]
    public async Task LineHeight_FromTheTheme_SetsTheDistanceBetweenLines()
    {
        var document = Layout(LongText, "theme:\n  fontSize: 10\n  lineHeight: 1.4\npage:\n  margins: [2, 2, 2, 12]");

        var baselines = Baselines(document.Pages[0], 10);
        await Assert.That(baselines.Length).IsGreaterThan(2);
        foreach (var (previous, next) in baselines.Zip(baselines.Skip(1)))
        {
            await Assert.That(Math.Round(next - previous, 4)).IsEqualTo(14);
        }
    }

    [Test]
    public async Task LineHeight_Unset_KeepsTheFontsOwnSpacing()
    {
        var document = Layout(LongText, "theme:\n  fontSize: 10\npage:\n  margins: [2, 2, 2, 12]");

        var baselines = Baselines(document.Pages[0], 10);
        await Assert.That(Math.Round(baselines[1] - baselines[0], 4)).IsEqualTo(10);
    }

    [Test]
    public async Task LineHeight_OfAStyle_WinsOverTheTheme()
    {
        var document = Layout(
            LongText,
            "theme:\n  fontSize: 10\n  lineHeight: 1.4\nstyles:\n  paragraph: { lineHeight: 2 }\npage:\n  margins: [2, 2, 2, 12]");

        var baselines = Baselines(document.Pages[0], 10);
        await Assert.That(Math.Round(baselines[1] - baselines[0], 4)).IsEqualTo(20);
    }

    [Test]
    public async Task LineHeight_SplitsTheExtraSpaceAboveAndBelowTheText()
    {
        var plain = Layout("One line.", "theme:\n  fontSize: 10");
        var spaced = Layout("One line.", "theme:\n  fontSize: 10\n  lineHeight: 1.4");

        // The line is 4 pt higher: the baseline moves down by half of it.
        await Assert.That(Math.Round(Baselines(spaced.Pages[0], 10)[0] - Baselines(plain.Pages[0], 10)[0], 4)).IsEqualTo(2);
    }

    [Test]
    [Arguments("theme:\n  lineHeight: 5", "theme.lineHeight takes a multiple of the font size from 1 to 3")]
    [Arguments("styles:\n  h1: { lineHeight: 0.5 }", "styles.h1.lineHeight takes a multiple of the font size from 1 to 3")]
    [Arguments("styles:\n  paragraph: { firstLineIndent: -1 }", "styles.paragraph.firstLineIndent can't be negative")]
    [Arguments("styles:\n  quote: { border: round }", "styles.quote.border takes left, box, none, not 'round'")]
    [Arguments("styles:\n  list: { firstLineIndent: 1 }", "styles.list doesn't take 'firstLineIndent'")]
    public async Task TypesettingKeys_OutOfRange_FailParsingWithTheLine(string frontMatter, string expected)
    {
        var exception = Assert.ThrowsExactly<DocumentTemplateException>(() => DocumentTemplate.Parse($"---\n{frontMatter}\n---\nText\n"));

        await Assert.That(exception.Message).Contains(expected, StringComparison.Ordinal);
        await Assert.That(exception.Message).Contains("line", StringComparison.Ordinal);
    }

    // --- First-line indent ---------------------------------------------------------------------------------------

    [Test]
    public async Task FirstLineIndent_IndentsAParagraphAfterAParagraphOnly()
    {
        var document = Layout(
            $"# Title\n\nFirst paragraph.\n\n{LongText}\n\n- an item\n\nAfter the list.",
            "theme:\n  fontSize: 10\nstyles:\n  paragraph: { firstLineIndent: 0.5 }\npage:\n  margins: [2, 2, 2, 12]");

        var runs = Runs(document.Pages[0], 10);
        var left = runs.Min(run => run.X);
        var lines = runs.GroupBy(run => Math.Round(run.Baseline, 4)).OrderBy(line => line.Key).Select(line => line.Min(run => run.X)).ToArray();

        // First paragraph (after the heading) at the margin, the next one's first line 0.5 cm in, its other lines back
        // at the margin; after a list no indent.
        await Assert.That(Math.Round(lines[0], 4)).IsEqualTo(Math.Round(left, 4));
        await Assert.That(Math.Round(lines[1], 4)).IsEqualTo(Math.Round(left + (0.5 * Cm), 4));
        await Assert.That(Math.Round(lines[2], 4)).IsEqualTo(Math.Round(left, 4));
        var after = runs.Single(run => run.Text.StartsWith("After", StringComparison.Ordinal));
        await Assert.That(Math.Round(after.X, 4)).IsEqualTo(Math.Round(left, 4));
    }

    [Test]
    public async Task FirstLineIndent_Unset_KeepsEveryLineAtTheMargin()
    {
        var document = Layout($"First paragraph.\n\n{LongText}", "theme:\n  fontSize: 10\npage:\n  margins: [2, 2, 2, 12]");

        var left = Runs(document.Pages[0], 10).Min(run => run.X);
        await Assert.That(Runs(document.Pages[0], 10).Where(run => run.X < left + 1).Select(run => Math.Round(run.Baseline, 4)).Distinct().Count())
            .IsEqualTo(Baselines(document.Pages[0], 10).Length);
    }

    // --- Captions ------------------------------------------------------------------------------------------------

    [Test]
    public async Task ImageTitle_PrintsAsACaptionUnderTheImageInTheCaptionStyle()
    {
        var document = Layout("![Growth](chart.png \"Figure 1. Growth since 1990\")\n\nAfter.", "theme:\n  fontSize: 10");

        var image = await Assert.That(document.Pages[0].Items.OfType<ImageItem>()).HasSingleItem();
        var caption = document.Pages[0].Items.OfType<TextRun>().Single(run => run.Text.StartsWith("Figure", StringComparison.Ordinal));
        await Assert.That(caption.FontSize).IsEqualTo(8.5);
        await Assert.That(caption.LineTop).IsGreaterThan(image.Top + image.Height);
        await Assert.That(caption.LineTop - (image.Top + image.Height)).IsLessThan(0.5 * Cm);
    }

    [Test]
    public async Task ImageWithoutTitle_HasNoCaption()
    {
        var document = Layout("![Growth](chart.png)", "theme:\n  fontSize: 10");

        // Only the page number band (9 pt) is smaller than the body text.
        await Assert.That(document.Pages[0].Items.OfType<TextRun>().Where(run => run.FontSize < 9)).IsEmpty();
    }

    [Test]
    public async Task Caption_TakesTheCaptionStyle()
    {
        var document = Layout("![Growth](chart.png \"Figure 1\")", "theme:\n  fontSize: 10\nstyles:\n  caption: { fontSize: 7, italic: true }");

        var caption = document.Pages[0].Items.OfType<TextRun>().Single(run => run.Text == "Figure 1");
        await Assert.That(caption.FontSize).IsEqualTo(7);
        await Assert.That(caption.Style.Italic).IsTrue();
    }

    [Test]
    public async Task Caption_MovesToTheNextPageWithItsImage()
    {
        // The largest space above the image that keeps it (without a caption) on page 1: a caption no longer fits.
        double? last = null;
        for (var space = 18.0; space < 28; space += 0.05)
        {
            var alone = Layout($":::spacer height={space.ToString("0.00", CultureInfo.InvariantCulture)}\n:::\n\n![Growth](chart.png)");
            if (!alone.Pages[0].Items.OfType<ImageItem>().Any())
            {
                break;
            }

            last = space;
        }

        await Assert.That(last).IsNotNull();
        var spacer = $":::spacer height={last!.Value.ToString("0.00", CultureInfo.InvariantCulture)}\n:::\n\n";
        var withCaption = Layout(spacer + "![Growth](chart.png \"Figure 1\")");

        await Assert.That(withCaption.Pages[0].Items.OfType<ImageItem>()).IsEmpty();
        await Assert.That(withCaption.Pages[1].Items.OfType<ImageItem>()).HasSingleItem();
        await Assert.That(withCaption.Pages[1].Items.OfType<TextRun>().Any(run => run.Text == "Figure 1")).IsTrue();
    }

    // --- Boxed quotes --------------------------------------------------------------------------------------------

    [Test]
    public async Task QuoteWithBackground_IsFilledUnderItsTextWithPadding()
    {
        var document = Layout(
            "Before.\n\n> A side note.\n\nAfter.",
            "theme:\n  fontSize: 10\nstyles:\n  quote: { background: \"#F4EEF6\", border: none, padding: 0.3 }");

        var items = document.Pages[0].Items;
        var box = await Assert.That(items.OfType<RectangleItem>()).HasSingleItem();
        var text = items.OfType<TextRun>().Single(run => run.Text.StartsWith("A side", StringComparison.Ordinal));
        await Assert.That(box.Fill).IsEqualTo(RgbColor.ParseOrDefault("#F4EEF6", RgbColor.Black));
        await Assert.That(items.OfType<LineItem>()).IsEmpty();

        // Under the text: drawn before it, and the padding around it.
        await Assert.That(items.ToList().IndexOf(box)).IsLessThan(items.ToList().IndexOf(text));
        await Assert.That(Math.Round(text.X - box.X, 4)).IsEqualTo(Math.Round(0.3 * Cm, 4));
        await Assert.That(Math.Round(text.LineTop - box.Top, 4)).IsEqualTo(Math.Round(0.3 * Cm, 4));
        // From margin to margin (the default margins are equal).
        await Assert.That(Math.Round(box.X + box.Width, 4)).IsEqualTo(Math.Round(document.PageWidth - box.X, 4));

        // The paragraph after the quote starts below the box.
        var after = items.OfType<TextRun>().Single(run => run.Text.StartsWith("After", StringComparison.Ordinal));
        await Assert.That(after.LineTop).IsGreaterThan(box.Top + box.Height);
    }

    [Test]
    [Arguments("> ##### Title\n>\n> one\n>\n> two", ", background: \"#EEEEEE\", padding: 0.2")]
    [Arguments("> one\n>\n> two", ", background: \"#EEEEEE\", padding: 0.2")]
    [Arguments("> - one\n> - two", ", background: \"#EEEEEE\", padding: 0.2")]
    [Arguments("> | a |\n> |---|\n> | b |", ", background: \"#EEEEEE\", padding: 0.2")]
    [Arguments("> > one", ", background: \"#EEEEEE\", padding: 0.2")]
    [Arguments("> ##### Title\n>\n> one", "")]
    public async Task QuoteBoxSpace_MovesTheWholeQuoteAndTheTextAfterIt_NotWhatIsInIt(string quote, string style)
    {
        LaidOutPage Page(double before, double after) => Layout(
            $"Before.\n\n{quote}\n\nAfter.",
            string.Create(CultureInfo.InvariantCulture, $"styles:\n  quote: {{ boxSpaceBefore: {before}, boxSpaceAfter: {after}{style} }}")).Pages[0];

        var without = Page(0, 0).Items;
        var with = Page(0.5, 0.3).Items;

        await Assert.That(with.Count).IsEqualTo(without.Count);
        await Assert.That(without.OfType<RectangleItem>().Any()).IsEqualTo(style.Length != 0).Because("the space alone makes no box");
        foreach (var (was, now) in without.Zip(with))
        {
            var moved = was switch
            {
                TextRun run when run.Text == "Before." || run.Color == RgbColor.Gray => 0,
                TextRun { Text: "After." } => 0.8 * Cm,
                _ => 0.5 * Cm,
            };
            await Assert.That(TopOf(now) - TopOf(was)).IsEqualTo(moved).Within(1e-6).Because(was.ToString());
            if (was is RectangleItem box)
            {
                await Assert.That(((RectangleItem)now).Height).IsEqualTo(box.Height).Within(1e-6);
            }
        }

        static double TopOf(LaidOutItem item) => item switch
        {
            TextRun run => run.Baseline,
            RectangleItem box => box.Top,
            LineItem line => line.Y1,
            _ => throw new NotSupportedException(item.ToString()),
        };
    }

    [Test]
    public async Task QuoteBoxSpace_OfAQuoteThatStartsWithTheOuterOne_CountsOnlyWhereItEndsAlone()
    {
        double Of(string text, double space) => Runs(Layout(
            "Before.\n\n> > one\n>\n> two\n\nAfter.",
            string.Create(CultureInfo.InvariantCulture, $"theme:\n  fontSize: 10\nstyles:\n  quote: {{ padding: 0.2, boxSpaceBefore: {space}, boxSpaceAfter: {space} }}")).Pages[0], 10)
            .Single(run => run.Text == text).Baseline;

        await Assert.That(Of("one", 0.5) - Of("one", 0)).IsEqualTo(0.5 * Cm).Within(1e-6);
        await Assert.That(Of("two", 0.5) - Of("two", 0)).IsEqualTo(1 * Cm).Within(1e-6);
        await Assert.That(Of("After.", 0.5) - Of("After.", 0)).IsEqualTo(1.5 * Cm).Within(1e-6);
    }

    [Test]
    public async Task QuoteBoxSpace_IsLeftOutAtTheTopOfAPage()
    {
        var page = Layout("Before.\n\n:::pageBreak\n:::\n\n> Boxed.", "styles:\n  quote: { background: \"#EEEEEE\", boxSpaceBefore: 1 }\npage:\n  margins: [2, 2, 2, 2]").Pages[^1];

        await Assert.That(page.Items.OfType<RectangleItem>().Single().Top).IsEqualTo(2 * Cm).Within(1e-6);
    }

    [Test]
    public async Task QuoteBoxSpace_Negative_IsAnError()
    {
        var error = Assert.Throws<DocumentTemplateException>(() => DocumentTemplate.Parse("---\nstyles:\n  quote: { boxSpaceBefore: -1 }\n---\n> a\n"));

        await Assert.That(error.Message).Contains("styles.quote.boxSpaceBefore", StringComparison.Ordinal);
    }

    [Test]
    public async Task QuoteWithBoxBorder_IsFramedOnFourSidesInTheBorderColour()
    {
        var document = Layout("> Framed.", "styles:\n  quote: { border: box, borderColor: \"#336699\", padding: 0.2 }");

        var frame = await Assert.That(document.Pages[0].Items.OfType<RectangleItem>()).HasSingleItem();
        await Assert.That(frame.Fill).IsNull();
        await Assert.That(frame.Stroke).IsEqualTo(RgbColor.ParseOrDefault("#336699", RgbColor.Black));
        await Assert.That(document.Pages[0].Items.OfType<LineItem>()).IsEmpty();
    }

    [Test]
    public async Task QuoteWithBackgroundAndLeftBorder_KeepsTheRuleOverTheFill()
    {
        var document = Layout("> Ruled.", "styles:\n  quote: { background: \"#EEEEEE\" }");

        var items = document.Pages[0].Items.ToList();
        var fill = await Assert.That(items.OfType<RectangleItem>()).HasSingleItem();
        var rule = await Assert.That(items.OfType<LineItem>()).HasSingleItem();
        await Assert.That(items.IndexOf(fill)).IsLessThan(items.IndexOf(rule));
    }

    [Test]
    public async Task BoxedQuoteOverTwoPages_GetsABoxOnEachPage()
    {
        var quote = string.Join("\n>\n", Enumerable.Repeat("> " + LongText, 20));
        var document = Layout(quote, "styles:\n  quote: { background: \"#EEEEEE\", padding: 0.2 }\npage:\n  margins: [2, 2, 2, 12]");

        await Assert.That(document.Pages.Count).IsGreaterThan(1);
        foreach (var page in document.Pages)
        {
            var box = await Assert.That(page.Items.OfType<RectangleItem>()).HasSingleItem();
            var runs = page.Items.OfType<TextRun>().Where(run => run.FontSize == 10).ToArray();
            await Assert.That(runs.All(run => run.LineTop >= box.Top && run.LineTop + run.LineHeight <= box.Top + box.Height + 1e-6)).IsTrue();
        }
    }

    [Test]
    public async Task NestedBoxedQuotes_PutTheInnerBoxOverTheOuterOneAndBothUnderTheText()
    {
        var document = Layout("> Outer.\n>\n> > Inner.\n>\n> Outer again.", "styles:\n  quote: { background: \"#EEEEEE\", border: none, padding: 0.2 }");

        var items = document.Pages[0].Items.ToList();
        var boxes = items.OfType<RectangleItem>().ToArray();
        await Assert.That(boxes.Length).IsEqualTo(2);
        var firstText = items.FindIndex(item => item is TextRun);
        await Assert.That(items.IndexOf(boxes[0])).IsLessThan(firstText);
        var inner = items.OfType<TextRun>().Single(run => run.Text.StartsWith("Inner", StringComparison.Ordinal));
        await Assert.That(items.IndexOf(boxes[1])).IsLessThan(items.IndexOf(inner));
        await Assert.That(boxes[1].X).IsGreaterThan(boxes[0].X);
    }

    [Test]
    [Arguments("> Boxed.")]
    [Arguments("Before.\n\n:::pageBreak\n:::\n\n> Boxed.")]
    public async Task BoxedQuoteAtTheTopOfAPage_KeepsItsPadding(string body)
    {
        var document = Layout(body, "styles:\n  quote: { background: \"#EEEEEE\", border: none, padding: 0.3 }\npage:\n  margins: [2, 2, 2, 2]");

        var page = document.Pages[^1];
        var box = await Assert.That(page.Items.OfType<RectangleItem>()).HasSingleItem();
        var text = page.Items.OfType<TextRun>().Single(run => run.Text == "Boxed.");
        await Assert.That(Math.Round(box.Top, 4)).IsEqualTo(Math.Round(2 * Cm, 4));
        await Assert.That(Math.Round(text.LineTop - box.Top, 4)).IsEqualTo(Math.Round(0.3 * Cm, 4));
        await Assert.That(Math.Round(box.Top + box.Height - text.LineTop - text.LineHeight, 4)).IsEqualTo(Math.Round(0.3 * Cm, 4));
    }

    [Test]
    public async Task BoxedQuoteOverTwoPages_HasItsPaddingInEveryPart()
    {
        var quote = string.Join("\n>\n", Enumerable.Repeat("> " + LongText, 20));
        var document = Layout(quote, "theme:\n  fontSize: 10\nstyles:\n  quote: { background: \"#EEEEEE\", padding: 0.4 }\npage:\n  margins: [2, 2, 2, 12]");

        await Assert.That(document.Pages.Count).IsGreaterThan(1);
        foreach (var page in document.Pages)
        {
            var box = page.Items.OfType<RectangleItem>().Single();
            var runs = Runs(page, 10);
            await Assert.That(runs.Min(run => run.LineTop) - box.Top).IsEqualTo(0.4 * Cm).Within(1e-6);
            await Assert.That(box.Top + box.Height - runs.Max(run => run.LineTop + run.LineHeight)).IsEqualTo(0.4 * Cm).Within(1e-6);
            await Assert.That(box.Top + box.Height).IsLessThanOrEqualTo(document.PageHeight - (2 * Cm) + 1e-6);
        }
    }

    [Test]
    public async Task NestedBoxedQuotes_AtTheSamePlace_KeepThePaddingOfBoth()
    {
        var document = Layout("> > Inner.", "styles:\n  quote: { background: \"#EEEEEE\", border: none, padding: 0.2 }");

        var boxes = document.Pages[0].Items.OfType<RectangleItem>().OrderBy(box => box.X).ToArray();
        await Assert.That(boxes[1].Top - boxes[0].Top).IsEqualTo(0.2 * Cm).Within(1e-6);
        await Assert.That(boxes[0].Height - boxes[1].Height).IsEqualTo(0.4 * Cm).Within(1e-6);
    }

    private sealed class FixedResources : ILayoutResources
    {
        public IFontMetrics GetFont(FontStyle style) => new FixedFont();

        public ImageInfo GetImage(string imagePath) => new(ImageFormat.Png, 400, 200, 3);
    }

    // A font whose line spacing is exactly its size: ascent 0.8, descent 0.2, no line gap.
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
