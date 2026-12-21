using Net.Code.Pdf.Templating.Models;
using Net.Code.Pdf.Templating.Rendering.Fonts;
using Net.Code.Pdf.Templating.Rendering.Images;
using Net.Code.Pdf.Templating.Rendering.Layout;

namespace Net.Code.Pdf.UnitTests;

/// <summary>
/// Layout rules from specs/pdf-rendering/spec.md, checked on the laid-out model with a fixed-width test font
/// (every character 0.5 em wide, line height 1 em), so positions can be computed by hand.
/// </summary>
public sealed class LayoutEngineTests
{
    private const double Cm = LayoutEngine.Cm;
    private const double Tolerance = 1e-6;

    // A4 with the default 1.8 cm margins.
    private static readonly double Left = 1.8 * Cm;
    private static readonly double Right = (21.0 - 1.8) * Cm;
    private static readonly double TopMargin = 1.8 * Cm;
    private static readonly double ContentWidth = Right - Left;

    [Fact]
    public void LongParagraph_WrapsWithinTheMargins_AndKeepsEveryWord()
    {
        var words = Enumerable.Range(0, 300).Select(i => i % 7 == 0 ? $"word{i}" : $"w{i}").ToArray();
        var document = Layout(Paragraph(string.Join(' ', words)));

        var runs = BodyRuns(document).ToArray();

        Assert.True(runs.Length > 1);
        Assert.All(runs, run =>
        {
            Assert.True(run.X >= Left - Tolerance, $"'{run.Text}' starts left of the margin");
            Assert.True(run.X + run.Width <= Right + Tolerance, $"'{run.Text}' ends right of the margin");
        });
        Assert.Equal(words, runs.SelectMany(run => run.Text.Split(' ', StringSplitOptions.RemoveEmptyEntries)));
    }

    [Fact]
    public void JustifiedParagraph_FirstLinesEndAtTheRightMargin_LastLineIsLeftAligned()
    {
        // "abcd" is 20 pt and a space 5 pt at 10 pt: 19 words fit on a 493 pt line, so 43 words give 3 lines.
        var text = string.Join(' ', Enumerable.Repeat("abcd", 43));
        var document = Layout(Paragraph(text, alignment: "justify"));

        var lines = BodyRuns(document).GroupBy(run => run.Baseline).OrderBy(group => group.Key).ToArray();

        Assert.Equal(3, lines.Length);
        foreach (var line in lines[..2])
        {
            var runs = line.OrderBy(run => run.X).ToArray();
            Assert.Equal(19, runs.Length);
            Assert.Equal(Left, runs[0].X, 6);
            Assert.Equal(Right, runs[^1].X + runs[^1].Width, 6);
            Assert.All(runs[..^1], run => Assert.EndsWith(" ", run.Text, StringComparison.Ordinal));
        }

        var last = Assert.Single(lines[2]);
        Assert.Equal(Left, last.X, 6);
        Assert.Equal(string.Join(' ', Enumerable.Repeat("abcd", 5)), last.Text);
        Assert.Equal(FixedWidthFont.Width(last.Text, 10), last.Width, 6);
    }

    [Fact]
    public void ExplicitLineBreaks_StartNewLines_AndJustifyLeavesEachLastLineLeftAligned()
    {
        var document = Layout(Paragraph("first line\nsecond line", alignment: "justify"));

        var runs = BodyRuns(document).ToArray();

        Assert.Equal(["first line", "second line"], runs.Select(run => run.Text));
        Assert.All(runs, run => Assert.Equal(Left, run.X, 6));
        Assert.Equal(10, runs[1].Baseline - runs[0].Baseline, 6);
    }

    [Fact]
    public void WordWiderThanTheLine_BreaksAtTheCharacterThatNoLongerFits()
    {
        // 120 characters of 5 pt: 98 fit on the 493.2 pt line.
        var word = new string('x', 120);
        var document = Layout(Paragraph(word));

        var runs = BodyRuns(document).ToArray();

        Assert.Equal([98, 22], runs.Select(run => run.Text.Length));
        Assert.Equal(word, string.Concat(runs.Select(run => run.Text)));
    }

    [Fact]
    public void SoftHyphen_NotAtALineBreak_IsInvisibleAndTakesNoWidth()
    {
        var document = Layout(Paragraph("hy\u00ADphen\u00AD word \u00AD"));

        var run = Assert.Single(BodyRuns(document));

        Assert.Equal("hyphen word", run.Text);
        Assert.Equal(FixedWidthFont.Width("hyphen word", 10), run.Width, 6);
    }

    [Theory]
    // 90 x's and a space leave 7 characters of the 98 a line holds: "abcd-" fits, "abcdefgh" doesn't.
    [InlineData(90, "abcd\u00ADefgh", "abcd-", "efgh")]
    // The last soft hyphen that fits with its hyphen wins.
    [InlineData(90, "ab\u00ADcd\u00ADefgh", "abcd-", "efgh")]
    // 92 x's leave 5 characters: "abcde" fits, but not with its hyphen, so the word moves whole.
    [InlineData(92, "abcde\u00ADfgh", null, "abcdefgh")]
    public void SoftHyphen_AtALineBreak_BecomesAHyphenCountedInTheWidth(int filler, string word, string? end, string next)
    {
        var x = new string('x', filler);
        var document = Layout(Paragraph($"{x} {word}"));

        var runs = BodyRuns(document).ToArray();

        Assert.Equal([end is null ? x : $"{x} {end}", next], runs.Select(run => run.Text));
        Assert.All(runs, run => Assert.Equal(FixedWidthFont.Width(run.Text, 10), run.Width, 6));
        Assert.All(runs, run => Assert.True(run.X + run.Width <= Right + Tolerance));
    }

    [Fact]
    public void WordWiderThanTheLine_BreaksAtItsSoftHyphensFirst()
    {
        // 150 characters with soft hyphens after 50 and 120: 50 + "-", then 70 + "-", then 30.
        var word = new string('a', 50) + "\u00AD" + new string('b', 70) + "\u00AD" + new string('c', 30);
        var document = Layout(Paragraph(word));

        var runs = BodyRuns(document).ToArray();

        Assert.Equal([new string('a', 50) + "-", new string('b', 70) + "-", new string('c', 30)], runs.Select(run => run.Text));
    }

    [Theory]
    [InlineData("center")]
    [InlineData("right")]
    public void CenterAndRightAlignment_PositionTheLine(string alignment)
    {
        var document = Layout(Paragraph("abcd", alignment: alignment));

        var run = Assert.Single(BodyRuns(document));

        var expected = alignment == "center" ? Left + ((ContentWidth - 20) / 2) : Right - 20;
        Assert.Equal(expected, run.X, 6);
    }

    [Fact]
    public void Headings_UseLevelSizesAndBold_AndSpaceAfter()
    {
        var document = Layout(
            new DocumentBlockSpec { Type = DocumentBlockTypes.Heading, Text = "Title", Level = 1 },
            Paragraph("Body"));

        var runs = BodyRuns(document).ToArray();

        Assert.Equal(18, runs[0].FontSize);
        Assert.True(runs[0].Style.Bold);
        Assert.Equal(TopMargin + (0.8 * 18), runs[0].Baseline, 6);
        Assert.Equal(TopMargin + 18 + (0.25 * Cm) + (0.8 * 10), runs[1].Baseline, 6);
    }

    // ---- keep headings with the next block ----

    // A level-1 heading is one 18 pt line plus 0.25 cm space after; a paragraph line is 10 pt.
    private static readonly double HeadingBlock = 18 + (0.25 * Cm);

    [Fact]
    public void Heading_WhoseNextLineDoesNotFit_MovesToTheNextPageWithIt()
    {
        var document = Layout(FillLeaving(HeadingBlock + 5), Heading("Title"), Paragraph("Body"));

        Assert.Equal(2, document.Pages.Count);
        Assert.Equal(["Title", "Body"], BodyRuns(document.Pages[1]).Select(run => run.Text));
        Assert.Equal(TopMargin + (0.8 * 18), BodyRuns(document.Pages[1]).First().Baseline, 6);
    }

    [Fact]
    public void Heading_WhoseNextLineFits_StaysOnThePage()
    {
        var document = Layout(FillLeaving(HeadingBlock + 11), Heading("Title"), Paragraph("Body one\nBody two"));

        Assert.Equal(["Title", "Body one"], BodyRuns(document.Pages[0]).Select(run => run.Text));
        Assert.Equal(["Body two"], BodyRuns(document.Pages[1]).Select(run => run.Text));
    }

    [Fact]
    public void ConsecutiveHeadings_MoveTogetherWithTheParagraph()
    {
        var subheading = new DocumentBlockSpec { Type = DocumentBlockTypes.Heading, Text = "Sub", Level = 2 };
        var room = HeadingBlock + 14 + (0.25 * Cm) + 5;

        var document = Layout(FillLeaving(room), Heading("Title"), subheading, Paragraph("Body"));

        Assert.Empty(BodyRuns(document.Pages[0]));
        Assert.Equal(["Title", "Sub", "Body"], BodyRuns(document.Pages[1]).Select(run => run.Text));
    }

    [Fact]
    public void Heading_BeforeATableWhoseFirstRowDoesNotFit_MovesWithTheTable()
    {
        // The header row (10 pt + 2 x 0.12 cm) fits after the heading, the first row doesn't.
        var room = HeadingBlock + 10 + (0.24 * Cm) + 5;

        var document = Layout(FillLeaving(room), Heading("Title"), Table([["a", "1"]]));

        Assert.Empty(BodyRuns(document.Pages[0]));
        Assert.Equal(["Title", "Description", "Amount", "a", "1"], BodyRuns(document.Pages[1]).Select(run => run.Text));
    }

    [Fact]
    public void Heading_BeforeAnImageThatDoesNotFit_MovesWithTheImage()
    {
        var image = new DocumentBlockSpec { Type = DocumentBlockTypes.Image, ImagePath = "x.png", WidthCm = 4 };

        var document = Layout(FillLeaving(HeadingBlock + (1.5 * Cm)), Heading("Title"), image);

        Assert.Empty(BodyRuns(document.Pages[0]));
        Assert.Single(BodyRuns(document.Pages[1]));
        Assert.Single(document.Pages[1].Items.OfType<ImageItem>());
    }

    [Fact]
    public void Heading_SkipsPositionedBlocks_ToFindTheNextFlowBlock()
    {
        var positioned = new DocumentBlockSpec
        {
            Type = DocumentBlockTypes.Paragraph,
            Text = "Aside",
            LeftCm = 2,
            TopCm = 2,
            WidthCm = 5
        };

        var document = Layout(FillLeaving(HeadingBlock + 5), Heading("Title"), positioned, Paragraph("Body"));

        Assert.DoesNotContain(BodyRuns(document.Pages[0]), run => run.Text == "Title");
        Assert.Equal(["Title", "Aside", "Body"], BodyRuns(document.Pages[1]).Select(run => run.Text));
    }

    [Theory]
    [InlineData(DocumentBlockTypes.PageBreak)]
    [InlineData(null)]
    public void Heading_FollowedByAPageBreakOrNothing_StaysOnThePage(string? next)
    {
        DocumentBlockSpec[] blocks = next is null
            ? [FillLeaving(HeadingBlock + 5), Heading("Title")]
            : [FillLeaving(HeadingBlock + 5), Heading("Title"), new DocumentBlockSpec { Type = next }, Paragraph("Body")];

        var document = Layout(blocks);

        Assert.Equal(["Title"], BodyRuns(document.Pages[0]).Select(run => run.Text));
    }

    [Fact]
    public void Heading_ThatCannotFitWithItsNextLineEvenOnAnEmptyPage_IsPlacedNormally()
    {
        // 724 pt + 0.25 cm + 10 pt is taller than the page body, so moving wouldn't help: the heading stays.
        var huge = new DocumentBlockSpec { Type = DocumentBlockTypes.Heading, Text = "H", Level = 1, FontSize = 724 };

        var document = Layout(Paragraph("Intro"), huge, Paragraph("Body"));

        Assert.Equal(["Intro", "H"], BodyRuns(document.Pages[0]).Select(run => run.Text));
        Assert.Equal(["Body"], BodyRuns(document.Pages[1]).Select(run => run.Text));
    }

    [Fact]
    public void Paragraphs_ContinueOnTheNextPage_InOrder()
    {
        var paragraphs = Enumerable.Range(1, 120).Select(i => Paragraph($"Paragraph {i}")).ToArray();
        var document = Layout(paragraphs);

        Assert.True(document.Pages.Count > 1);
        var texts = document.Pages.SelectMany(page => BodyRuns(page)).Select(run => run.Text).ToArray();
        Assert.Equal(Enumerable.Range(1, 120).Select(i => $"Paragraph {i}"), texts);
        Assert.All(document.Pages, page => Assert.All(BodyRuns(page), run => Assert.True(run.Baseline <= BodyBottom())));
    }

    [Fact]
    public void LongParagraph_SplitsBetweenLinesAcrossPages()
    {
        var text = string.Join('\n', Enumerable.Range(1, 100).Select(i => $"line {i}"));
        var document = Layout(Paragraph(text));

        Assert.Equal(2, document.Pages.Count);
        var firstOnPageTwo = BodyRuns(document.Pages[1]).First();
        Assert.Equal(TopMargin + 8, firstOnPageTwo.Baseline, 6);
    }

    [Fact]
    public void PageBreak_StartsANewPage()
    {
        var document = Layout(Paragraph("one"), new DocumentBlockSpec { Type = DocumentBlockTypes.PageBreak }, Paragraph("two"));

        Assert.Equal(2, document.Pages.Count);
        Assert.Equal("two", Assert.Single(BodyRuns(document.Pages[1])).Text);
    }

    [Fact]
    public void PositionedBlock_DoesNotMoveTheFlow()
    {
        var positioned = new DocumentBlockSpec
        {
            Type = DocumentBlockTypes.Paragraph,
            Text = "Positioned",
            LeftCm = 2,
            TopCm = 3,
            WidthCm = 8
        };
        var heading = new DocumentBlockSpec { Type = DocumentBlockTypes.Heading, Text = "Heading", Level = 1 };

        var withPositioned = Layout(positioned, heading);
        var withoutPositioned = Layout(heading);

        var headingRun = Assert.Single(BodyRuns(withPositioned), run => run.Text == "Heading");
        Assert.Equal(TopMargin + (0.8 * 18), headingRun.Baseline, 6);
        Assert.Equal(Assert.Single(BodyRuns(withoutPositioned)), headingRun);

        var positionedRun = Assert.Single(BodyRuns(withPositioned), run => run.Text == "Positioned");
        Assert.Equal(2 * Cm, positionedRun.X, 6);
        Assert.Equal((3 * Cm) + 8, positionedRun.Baseline, 6);
    }

    [Fact]
    public void FlowParagraph_WithBorderAndPadding_IsFramedInTheFlow()
    {
        var plain = Layout(Paragraph("Plain"));
        var document = Layout(
            new DocumentBlockSpec { Type = DocumentBlockTypes.Paragraph, Text = "Boxed", Border = true, PaddingCm = 0.2 },
            Paragraph("After"));

        var left = Assert.Single(BodyRuns(plain)).X;
        var top = Assert.Single(BodyRuns(plain)).Baseline - 8;
        var frame = Assert.Single(document.Pages[0].Items.OfType<RectangleItem>());
        var runs = BodyRuns(document).ToArray();
        Assert.Equal(left, frame.X, 6);
        Assert.Equal(top, frame.Top, 6);
        Assert.Equal(left + (0.2 * Cm), runs[0].X, 6);
        Assert.Equal(top + (0.2 * Cm) + 8, runs[0].Baseline, 6);
        Assert.True(runs[1].Baseline - 8 >= frame.Top + frame.Height, "the next paragraph starts below the frame");
    }

    [Fact]
    public void FlowParagraph_WithBorder_SplitAcrossPages_IsFramedOnEachPage()
    {
        var text = string.Join('\n', Enumerable.Range(1, 120).Select(i => $"line {i}"));
        var document = Layout(new DocumentBlockSpec { Type = DocumentBlockTypes.Paragraph, Text = text, Border = true });

        Assert.True(document.Pages.Count > 1);
        foreach (var page in document.Pages)
        {
            var frame = Assert.Single(page.Items.OfType<RectangleItem>());
            Assert.All(BodyRuns(page), run => Assert.InRange(run.Baseline, frame.Top, frame.Top + frame.Height));
        }
    }

    [Fact]
    public void PositionedFrame_DrawsBorderAndInsetsTextByThePadding()
    {
        var document = Layout(new DocumentBlockSpec
        {
            Type = DocumentBlockTypes.Paragraph,
            Text = "Boxed",
            LeftCm = 10,
            TopCm = 4,
            WidthCm = 8,
            HeightCm = 3,
            Border = true,
            PaddingCm = 0.2
        });

        var frame = Assert.Single(document.Pages[0].Items.OfType<RectangleItem>());
        Assert.Equal(new RectangleItem(10 * Cm, 4 * Cm, 8 * Cm, 3 * Cm, null, RgbColor.Black, 0.5), frame);
        var run = Assert.Single(BodyRuns(document));
        Assert.Equal(10.2 * Cm, run.X, 6);
        Assert.Equal((4.2 * Cm) + 8, run.Baseline, 6);
    }

    [Fact]
    public void Table_HeaderRowRepeatsOnEveryPage()
    {
        var rows = Enumerable.Range(1, 120).Select(i => new List<string> { $"Item {i}", $"{i}.00" }).ToList();
        var document = Layout(Table(rows));

        Assert.Equal(3, document.Pages.Count);
        foreach (var page in document.Pages)
        {
            var runs = BodyRuns(page).ToArray();
            var topRow = runs.Where(run => Math.Abs(run.Baseline - runs.Min(r => r.Baseline)) < Tolerance).ToArray();
            Assert.Equal(["Description", "Amount"], topRow.Select(run => run.Text));
            Assert.All(topRow, run => Assert.Equal(RgbColor.White, run.Color));
        }

        var bodyTexts = document.Pages.SelectMany(BodyRuns).Select(run => run.Text).Where(text => text.StartsWith("Item ", StringComparison.Ordinal));
        Assert.Equal(rows.Select(row => row[0]), bodyTexts);
    }

    [Fact]
    public void Table_RightAlignedColumn_PutsValuesAtTheRightPaddingEdge()
    {
        var rows = new List<List<string>> { new() { "A", "1.00" }, new() { "B", "1234.50" }, new() { "C", "7" } };
        var document = Layout(Table(rows));

        var amountColumnRight = Left + (8 * Cm) + (4 * Cm);
        var amounts = BodyRuns(document).Where(run => run.Text is "1.00" or "1234.50" or "7" or "Amount").ToArray();

        Assert.Equal(4, amounts.Length);
        Assert.All(amounts, run => Assert.Equal(amountColumnRight - LayoutEngine.CellHorizontalPadding, run.X + run.Width, 6));
    }

    [Fact]
    public void Table_ZebraShadesAlternateRows_AndHeaderUsesTheAccentColor()
    {
        var rows = Enumerable.Range(1, 4).Select(i => new List<string> { $"Item {i}", "1" }).ToList();
        var document = Layout(new DocumentTemplateSpec
        {
            Theme = new DocumentThemeSpec { AccentColor = "#102030" },
            Blocks = [Table(rows, zebra: true)]
        });

        var fills = document.Pages[0].Items.OfType<RectangleItem>().Where(rect => rect.Fill is not null).ToArray();

        Assert.Equal(3, fills.Length);
        Assert.Equal(new RgbColor(0x10, 0x20, 0x30), fills[0].Fill);
        Assert.All(fills[1..], fill => Assert.Equal(LayoutEngine.ZebraColor, fill.Fill));
        Assert.True(fills[2].Top > fills[1].Top);
    }

    [Fact]
    public void Table_CellTextWraps_AndRowsGrowToTheTallestCell()
    {
        var longText = string.Join(' ', Enumerable.Repeat("word", 40));
        var document = Layout(Table([new() { longText, "1" }, new() { "short", "2" }]));

        var runs = BodyRuns(document).ToArray();
        var descriptionRight = Left + (8 * Cm) - LayoutEngine.CellHorizontalPadding;
        var wrapped = runs.Where(run => run.Text.StartsWith("word", StringComparison.Ordinal)).ToArray();

        Assert.True(wrapped.Length > 1);
        Assert.All(wrapped, run => Assert.True(run.X + run.Width <= descriptionRight + Tolerance));
        var shortRun = Assert.Single(runs, run => run.Text == "short");
        Assert.True(shortRun.Baseline > wrapped[^1].Baseline);
    }

    [Fact]
    public void Table_RowsAreNeverSplit_AndTooTallRowFailsNamingTableAndRow()
    {
        var tallCell = string.Join('\n', Enumerable.Range(1, 200).Select(i => $"line {i}"));
        var spec = new DocumentTemplateSpec { Blocks = [Paragraph("intro"), Table([new() { "ok", "1" }, new() { tallCell, "2" }])] };

        var exception = Assert.Throws<InvalidOperationException>(() => LayoutEngine.Layout(spec, new FakeResources(), TestContext.Current.CancellationToken));

        Assert.Contains("blocks[1]", exception.Message, StringComparison.Ordinal);
        Assert.Contains("row 2", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Table_RowThatDoesNotFit_MovesWhole()
    {
        var rows = Enumerable.Range(1, 60).Select(i => new List<string> { $"Item {i}\nsecond line", "1" }).ToList();
        var document = Layout(Table(rows));

        foreach (var page in document.Pages)
        {
            var items = BodyRuns(page).Where(run => run.Text.StartsWith("Item ", StringComparison.Ordinal)).ToArray();
            var seconds = BodyRuns(page).Count(run => run.Text == "second line");
            Assert.Equal(items.Length, seconds);
        }
    }

    [Fact]
    public void ColumnWidths_DeclaredSharedAndScaled()
    {
        Assert.Equal(
            [5 * Cm, 6 * Cm, 6 * Cm],
            LayoutEngine.ResolveColumnWidths(
                [Column("a", 5 * Cm, TextAlignment.Left), Column("b", null, TextAlignment.Left), Column("c", null, TextAlignment.Left)],
                17 * Cm),
            new ToleranceComparer());

        var scaled = LayoutEngine.ResolveColumnWidths(
            [Column("a", 10 * Cm, TextAlignment.Left), Column("b", 30 * Cm, TextAlignment.Left)],
            20 * Cm);
        Assert.Equal([5 * Cm, 15 * Cm], scaled.Select(width => Math.Round(width, 9)), new ToleranceComparer());
    }

    [Fact]
    public void FlowImage_KeepsAspectRatio_AndAligns()
    {
        var document = Layout(
            new DocumentBlockSpec { Type = DocumentBlockTypes.Image, ImagePath = "wide.png", WidthCm = 4, Alignment = "center" },
            Paragraph("after"));

        var image = Assert.Single(document.Pages[0].Items.OfType<ImageItem>());
        Assert.Equal(4 * Cm, image.Width, 6);
        Assert.Equal(2 * Cm, image.Height, 6);
        Assert.Equal(Left + ((ContentWidth - (4 * Cm)) / 2), image.X, 6);
        Assert.Equal(TopMargin, image.Top, 6);
        var after = Assert.Single(BodyRuns(document));
        Assert.Equal(TopMargin + (2 * Cm) + (0.2 * Cm) + 8, after.Baseline, 6);
    }

    [Fact]
    public void PositionedImage_IsPlacedAtItsPosition_WithExplicitSize()
    {
        var document = Layout(new DocumentBlockSpec
        {
            Type = DocumentBlockTypes.Image,
            ImagePath = "wide.png",
            LeftCm = 10,
            TopCm = 1,
            WidthCm = 8,
            HeightCm = 3,
            KeepAspectRatio = false
        });

        Assert.Equal(new ImageItem("wide.png", 10 * Cm, 1 * Cm, 8 * Cm, 3 * Cm), Assert.Single(document.Pages[0].Items.OfType<ImageItem>()));
    }

    [Theory]
    [InlineData(4.0, 4.0, true, 4.0, 2.0)]
    [InlineData(4.0, 4.0, false, 4.0, 4.0)]
    [InlineData(null, 1.0, true, 2.0, 1.0)]
    public void ImageSize_HonoursWidthHeightAndAspectRatio(double? width, double? height, bool keep, double expectedWidth, double expectedHeight)
    {
        var (actualWidth, actualHeight) = LayoutEngine.ResolveImageSize(width * Cm, height * Cm, keep, 200, 100);

        Assert.Equal(expectedWidth * Cm, actualWidth, 6);
        Assert.Equal(expectedHeight * Cm, actualHeight, 6);
    }

    [Fact]
    public void ImageWithoutSize_UsesOnePointPerPixel()
    {
        Assert.Equal((200d, 100d), LayoutEngine.ResolveImageSize(null, null, true, 200, 100));
    }

    [Fact]
    public void DividerAndSpacer_AdvanceTheFlow()
    {
        var document = Layout(
            new DocumentBlockSpec { Type = DocumentBlockTypes.Divider },
            new DocumentBlockSpec { Type = DocumentBlockTypes.Spacer, SpacingCm = 1 },
            Paragraph("after"));

        var line = Assert.Single(document.Pages[0].Items.OfType<LineItem>());
        Assert.Equal(RgbColor.DefaultAccent, line.Color);
        Assert.Equal(Left, line.X1, 6);
        Assert.Equal(Right, line.X2, 6);
        var after = Assert.Single(BodyRuns(document));
        Assert.Equal(TopMargin + (0.1 * Cm) + 1 + (0.2 * Cm) + (1 * Cm) + 8, after.Baseline, 6);
    }

    [Fact]
    public void Footer_ShowsPageXOfY_OnEveryPage_AndHeaderTextOnEveryPage()
    {
        var spec = new DocumentTemplateSpec
        {
            Theme = new DocumentThemeSpec { HeaderText = "Confidential", FooterText = "Contoso Ltd" },
            Blocks =
            [
                Paragraph("one"),
                new DocumentBlockSpec { Type = DocumentBlockTypes.PageBreak },
                Paragraph("two"),
                new DocumentBlockSpec { Type = DocumentBlockTypes.PageBreak },
                Paragraph("three")
            ]
        };

        var document = LayoutEngine.Layout(spec, new FakeResources(), TestContext.Current.CancellationToken);

        Assert.Equal(3, document.Pages.Count);
        for (var i = 0; i < 3; i++)
        {
            var gray = document.Pages[i].Items.OfType<TextRun>().Where(run => run.Color == RgbColor.Gray).ToArray();
            Assert.Equal(["Confidential", "Contoso Ltd", $"{i + 1} / 3"], gray.Select(run => run.Text));
            Assert.All(gray, run => Assert.Equal(9, run.FontSize));
            Assert.True(gray[2].Baseline > gray[1].Baseline);
        }
    }

    [Fact]
    public void Body_StaysClearOfTheFooterBand()
    {
        var document = Layout(Enumerable.Range(1, 200).Select(i => Paragraph($"p{i}")).ToArray());

        foreach (var page in document.Pages)
        {
            var footerTop = page.Items.OfType<TextRun>().Where(run => run.Color == RgbColor.Gray).Min(run => run.Baseline - (0.8 * 9));
            var bodyBottom = BodyRuns(page).Max(run => run.Baseline + (0.2 * 10));
            Assert.True(bodyBottom <= footerTop);
        }
    }

    [Theory]
    [InlineData("Page {page}\nof {pages}\nContoso")]
    [InlineData("Page {page} of {pages} - this long footer note wraps onto several lines of the page number band, " +
        "because it is much wider than the page between its left and right margins at nine points, and it goes on " +
        "for a while longer still, so that the band needs a third and even a fourth line before it ends here")]
    public void MultiLinePageNumber_ReservesItsHeight_AndTheBodyStaysClear(string pageNumberText)
    {
        var spec = new DocumentTemplateSpec
        {
            Theme = new DocumentThemeSpec { PageNumberText = pageNumberText, FooterText = "Contoso Ltd" },
            Blocks = [.. Enumerable.Range(1, 200).Select(i => Paragraph($"p{i}"))]
        };

        var document = LayoutEngine.Layout(spec, new FakeResources(), TestContext.Current.CancellationToken);

        Assert.True(document.Pages.Count > 1);
        foreach (var page in document.Pages)
        {
            var band = page.Items.OfType<TextRun>().Where(run => run.Color == RgbColor.Gray).ToArray();
            Assert.True(band.Length >= 4, $"Expected the footer and at least 3 page number lines, got {band.Length} lines.");
            var footerTop = band.Min(run => run.Baseline - (0.8 * 9));
            var bodyBottom = BodyRuns(page).Max(run => run.Baseline + (0.2 * 10));
            Assert.True(bodyBottom <= footerTop, $"The body ends at {bodyBottom}, below the footer top {footerTop}.");
        }
    }

    [Fact]
    public void TextLineTallerThanThePage_FailsNamingTheBlock()
    {
        var spec = new DocumentTemplateSpec
        {
            Blocks =
            [
                Paragraph("intro"),
                new DocumentBlockSpec { Type = DocumentBlockTypes.Paragraph, Text = "huge", FontSize = 2000 }
            ]
        };

        var exception = Assert.Throws<InvalidOperationException>(() => LayoutEngine.Layout(spec, new FakeResources(), TestContext.Current.CancellationToken));

        Assert.Contains("blocks[1]", exception.Message, StringComparison.Ordinal);
        Assert.Contains("does not fit on a page", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void RandomText_NeverLeavesTheContentBox()
    {
        var random = new Random(1234);
        for (var sample = 0; sample < 20; sample++)
        {
            var words = Enumerable.Range(0, random.Next(1, 400))
                .Select(_ => new string('a', random.Next(1, random.Next(2) == 0 ? 8 : 140)))
                .ToArray();
            var alignment = new[] { "left", "center", "right", "justify" }[random.Next(4)];
            var document = Layout(Paragraph(string.Join(' ', words), alignment: alignment));

            Assert.All(document.Pages.SelectMany(BodyRuns), run =>
            {
                Assert.True(run.X >= Left - Tolerance);
                Assert.True(run.X + run.Width <= Right + Tolerance);
                Assert.True(run.Baseline <= BodyBottom());
            });
            Assert.Equal(string.Concat(words), string.Concat(document.Pages.SelectMany(BodyRuns).Select(run => run.Text.Replace(" ", string.Empty, StringComparison.Ordinal))));
        }
    }

    private static double BodyBottom() => (29.7 - 1.8) * Cm;

    private static LaidOutDocument Layout(params DocumentBlockSpec[] blocks)
    {
        return Layout(new DocumentTemplateSpec { Blocks = [.. blocks] });
    }

    private static LaidOutDocument Layout(DocumentTemplateSpec spec) => LayoutEngine.Layout(spec, new FakeResources(), TestContext.Current.CancellationToken);

    // Body text is black or white (table header); header and footer bands are gray.
    private static IEnumerable<TextRun> BodyRuns(LaidOutDocument document) => document.Pages.SelectMany(BodyRuns);

    private static IEnumerable<TextRun> BodyRuns(LaidOutPage page) => page.Items.OfType<TextRun>().Where(run => run.Color != RgbColor.Gray);

    private static DocumentBlockSpec Heading(string text)
    {
        return new DocumentBlockSpec { Type = DocumentBlockTypes.Heading, Text = text, Level = 1 };
    }

    /// <summary>A spacer that leaves <paramref name="room"/> points of the first page's body.</summary>
    private static DocumentBlockSpec FillLeaving(double room)
    {
        return new DocumentBlockSpec
        {
            Type = DocumentBlockTypes.Spacer,
            SpacingCm = (BodyBottom() - TopMargin - room) / Cm
        };
    }

    private static DocumentBlockSpec Paragraph(string text, string? alignment = null)
    {
        return new DocumentBlockSpec { Type = DocumentBlockTypes.Paragraph, Text = text, Alignment = alignment };
    }

    private static TableColumn Column(string header, double? width, TextAlignment alignment) =>
        new([new StyledText(header, new FontStyle(Bold: true, Italic: false))], width, alignment);

    private static DocumentBlockSpec Table(List<List<string>> rows, bool zebra = false)
    {
        return new DocumentBlockSpec
        {
            Type = DocumentBlockTypes.Table,
            Columns =
            [
                new DocumentTableColumnSpec { Header = "Description", WidthCm = 8 },
                new DocumentTableColumnSpec { Header = "Amount", WidthCm = 4, Align = "right" }
            ],
            Rows = rows,
            Zebra = zebra
        };
    }

    private sealed class ToleranceComparer : IEqualityComparer<double>
    {
        public bool Equals(double x, double y) => Math.Abs(x - y) < 1e-6;

        public int GetHashCode(double obj) => 0;
    }

    private sealed class FakeResources : ILayoutResources
    {
        public IFontMetrics GetFont(FontStyle style) => new FixedWidthFont();

        public ImageInfo GetImage(string imagePath) => new(ImageFormat.Png, 200, 100, 3);
    }

    private sealed class FixedWidthFont : IFontMetrics
    {
        public static double Width(string text, double size) => text.Length * 0.5 * size;

        public string DisplayName => "Fixed";

        public double Ascent => 0.8;

        public double Descent => -0.2;

        public double LineGap => 0;

        public bool CanRender(int codePoint) => true;

        public double GetAdvanceWidth(int codePoint) => 0.5;
    }
}
