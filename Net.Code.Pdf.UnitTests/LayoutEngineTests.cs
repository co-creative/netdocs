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

    [Test]
    public async Task LongParagraph_WrapsWithinTheMargins_AndKeepsEveryWord()
    {
        var words = Enumerable.Range(0, 300).Select(i => i % 7 == 0 ? $"word{i}" : $"w{i}").ToArray();
        var document = Layout(Paragraph(string.Join(' ', words)));

        var runs = BodyRuns(document).ToArray();

        await Assert.That(runs.Length > 1).IsTrue();
        foreach (var run in runs)
        {
            await Assert.That(run.X >= Left - Tolerance).IsTrue().Because($"'{run.Text}' starts left of the margin");
            await Assert.That(run.X + run.Width <= Right + Tolerance).IsTrue().Because($"'{run.Text}' ends right of the margin");
        }
        await Assert.That(runs.SelectMany(run => run.Text.Split(' ', StringSplitOptions.RemoveEmptyEntries))).IsEquivalentTo(words, CollectionOrdering.Matching);
    }

    [Test]
    public async Task JustifiedParagraph_FirstLinesEndAtTheRightMargin_LastLineIsLeftAligned()
    {
        // "abcd" is 20 pt and a space 5 pt at 10 pt: 19 words fit on a 493 pt line, so 43 words give 3 lines.
        var text = string.Join(' ', Enumerable.Repeat("abcd", 43));
        var document = Layout(Paragraph(text, alignment: "justify"));

        var lines = BodyRuns(document).GroupBy(run => run.Baseline).OrderBy(group => group.Key).ToArray();

        await Assert.That(lines.Length).IsEqualTo(3);
        foreach (var line in lines[..2])
        {
            var runs = line.OrderBy(run => run.X).ToArray();
            await Assert.That(runs.Length).IsEqualTo(19);
            await Assert.That(Math.Round(runs[0].X, 6)).IsEqualTo(Math.Round(Left, 6));
            await Assert.That(Math.Round(runs[^1].X + runs[^1].Width, 6)).IsEqualTo(Math.Round(Right, 6));
            foreach (var run in runs[..^1])
            {
                await Assert.That(run.Text).EndsWith(" ", StringComparison.Ordinal);
            }
        }

        var last = await Assert.That(lines[2]).HasSingleItem();
        await Assert.That(Math.Round(last.X, 6)).IsEqualTo(Math.Round(Left, 6));
        await Assert.That(last.Text).IsEqualTo(string.Join(' ', Enumerable.Repeat("abcd", 5)));
        await Assert.That(Math.Round(last.Width, 6)).IsEqualTo(Math.Round(FixedWidthFont.Width(last.Text, 10), 6));
    }

    [Test]
    public async Task ExplicitLineBreaks_StartNewLines_AndJustifyLeavesEachLastLineLeftAligned()
    {
        var document = Layout(Paragraph("first line\nsecond line", alignment: "justify"));

        var runs = BodyRuns(document).ToArray();

        await Assert.That(runs.Select(run => run.Text)).IsEquivalentTo(["first line", "second line"], CollectionOrdering.Matching);
        foreach (var run in runs)
        {
            await Assert.That(Math.Round(run.X, 6)).IsEqualTo(Math.Round(Left, 6));
        }
        await Assert.That(Math.Round(runs[1].Baseline - runs[0].Baseline, 6)).IsEqualTo(Math.Round((double)(10), 6));
    }

    [Test]
    public async Task WordWiderThanTheLine_BreaksAtTheCharacterThatNoLongerFits()
    {
        // 120 characters of 5 pt: 98 fit on the 493.2 pt line.
        var word = new string('x', 120);
        var document = Layout(Paragraph(word));

        var runs = BodyRuns(document).ToArray();

        await Assert.That(runs.Select(run => run.Text.Length)).IsEquivalentTo([98, 22], CollectionOrdering.Matching);
        await Assert.That(string.Concat(runs.Select(run => run.Text))).IsEqualTo(word);
    }

    [Test]
    public async Task SoftHyphen_NotAtALineBreak_IsInvisibleAndTakesNoWidth()
    {
        var document = Layout(Paragraph("hy\u00ADphen\u00AD word \u00AD"));

        var run = await Assert.That(BodyRuns(document)).HasSingleItem();

        await Assert.That(run.Text).IsEqualTo("hyphen word");
        await Assert.That(Math.Round(run.Width, 6)).IsEqualTo(Math.Round(FixedWidthFont.Width("hyphen word", 10), 6));
    }

    [Test]
    // 90 x's and a space leave 7 characters of the 98 a line holds: "abcd-" fits, "abcdefgh" doesn't.
    [Arguments(90, "abcd\u00ADefgh", "abcd-", "efgh")]
    // The last soft hyphen that fits with its hyphen wins.
    [Arguments(90, "ab\u00ADcd\u00ADefgh", "abcd-", "efgh")]
    // 92 x's leave 5 characters: "abcde" fits, but not with its hyphen, so the word moves whole.
    [Arguments(92, "abcde\u00ADfgh", null, "abcdefgh")]
    public async Task SoftHyphen_AtALineBreak_BecomesAHyphenCountedInTheWidth(int filler, string word, string? end, string next)
    {
        var x = new string('x', filler);
        var document = Layout(Paragraph($"{x} {word}"));

        var runs = BodyRuns(document).ToArray();

        await Assert.That(runs.Select(run => run.Text)).IsEquivalentTo([end is null ? x : $"{x} {end}", next], CollectionOrdering.Matching);
        foreach (var run in runs)
        {
            await Assert.That(Math.Round(run.Width, 6)).IsEqualTo(Math.Round(FixedWidthFont.Width(run.Text, 10), 6));
        }
        foreach (var run in runs)
        {
            await Assert.That(run.X + run.Width <= Right + Tolerance).IsTrue();
        }
    }

    [Test]
    public async Task WordWiderThanTheLine_BreaksAtItsSoftHyphensFirst()
    {
        // 150 characters with soft hyphens after 50 and 120: 50 + "-", then 70 + "-", then 30.
        var word = new string('a', 50) + "\u00AD" + new string('b', 70) + "\u00AD" + new string('c', 30);
        var document = Layout(Paragraph(word));

        var runs = BodyRuns(document).ToArray();

        await Assert.That(runs.Select(run => run.Text)).IsEquivalentTo([new string('a', 50) + "-", new string('b', 70) + "-", new string('c', 30)], CollectionOrdering.Matching);
    }

    [Test]
    [Arguments("center")]
    [Arguments("right")]
    public async Task CenterAndRightAlignment_PositionTheLine(string alignment)
    {
        var document = Layout(Paragraph("abcd", alignment: alignment));

        var run = await Assert.That(BodyRuns(document)).HasSingleItem();

        var expected = alignment == "center" ? Left + ((ContentWidth - 20) / 2) : Right - 20;
        await Assert.That(Math.Round(run.X, 6)).IsEqualTo(Math.Round(expected, 6));
    }

    [Test]
    public async Task Headings_UseLevelSizesAndBold_AndSpaceAfter()
    {
        var document = Layout(
            new DocumentBlockSpec { Type = DocumentBlockTypes.Heading, Text = "Title", Level = 1 },
            Paragraph("Body"));

        var runs = BodyRuns(document).ToArray();

        await Assert.That(runs[0].FontSize).IsEqualTo(18);
        await Assert.That(runs[0].Style.Bold).IsTrue();
        await Assert.That(Math.Round(runs[0].Baseline, 6)).IsEqualTo(Math.Round(TopMargin + (0.8 * 18), 6));
        await Assert.That(Math.Round(runs[1].Baseline, 6)).IsEqualTo(Math.Round(TopMargin + 18 + (0.25 * Cm) + (0.8 * 10), 6));
    }

    // ---- keep headings with the next block ----

    // A level-1 heading is 0.5 cm space before, one 18 pt line and 0.25 cm space after; a paragraph line is 10 pt.
    private static readonly double HeadingBlock = (0.5 * Cm) + 18 + (0.25 * Cm);

    [Test]
    [Arguments(1, 0.5)]
    [Arguments(2, 0.4)]
    [Arguments(3, 0.3)]
    [Arguments(4, 0.2)]
    [Arguments(6, 0.2)]
    public async Task Heading_HasMoreSpaceBeforeThanBelowText_ExceptAtTheTopOfAPage(int level, double before)
    {
        var heading = new DocumentBlockSpec { Type = DocumentBlockTypes.Heading, Text = "H", Level = level };

        var below = BodyRuns(Layout(Paragraph("Body"), heading).Pages[0]).ToArray();
        var atTop = BodyRuns(Layout(heading).Pages[0]).Single();
        var first = BodyRuns(Layout(Paragraph("Body")).Pages[0]).Single();

        // A paragraph is a 10 pt line and 0.15 cm space after.
        await Assert.That(below[1].LineTop - below[0].LineTop).IsEqualTo(10 + ((0.15 + before) * Cm)).Within(0.001);
        await Assert.That(atTop.LineTop).IsEqualTo(first.LineTop).Within(0.001);
    }

    [Test]
    [Arguments(null, 0)]
    [Arguments(1.0, 1.0)]
    public async Task HeadingThatStartsAPage_KeepsOnlyTheSpaceItsStyleSets(double? set, double expected)
    {
        var heading = new DocumentBlockSpec
        {
            Type = DocumentBlockTypes.Heading,
            Text = "H",
            Level = 1,
            Look = new DocumentStyleSpec { PageBreakBefore = "true", SpaceBeforeCm = set },
        };

        var document = Layout(Paragraph("Body"), heading);

        var body = BodyRuns(document.Pages[0]).Single();
        await Assert.That(BodyRuns(document.Pages[1]).Single().LineTop - body.LineTop).IsEqualTo(expected * Cm).Within(0.001);
    }

    [Test]
    public async Task Heading_WhoseNextLineDoesNotFit_MovesToTheNextPageWithIt()
    {
        var document = Layout(FillLeaving(HeadingBlock + 5), Heading("Title"), Paragraph("Body"));

        await Assert.That(document.Pages.Count).IsEqualTo(2);
        await Assert.That(BodyRuns(document.Pages[1]).Select(run => run.Text)).IsEquivalentTo(["Title", "Body"], CollectionOrdering.Matching);
        await Assert.That(Math.Round(BodyRuns(document.Pages[1]).First().Baseline, 6)).IsEqualTo(Math.Round(TopMargin + (0.8 * 18), 6));
    }

    [Test]
    public async Task Heading_WhoseNextTwoLinesFit_StaysOnThePage()
    {
        var document = Layout(FillLeaving(HeadingBlock + 21), Heading("Title"), Paragraph("One\nTwo\nThree\nFour"));

        await Assert.That(BodyRuns(document.Pages[0]).Select(run => run.Text)).IsEquivalentTo(["Title", "One", "Two"], CollectionOrdering.Matching);
        await Assert.That(BodyRuns(document.Pages[1]).Select(run => run.Text)).IsEquivalentTo(["Three", "Four"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task ConsecutiveHeadings_MoveTogetherWithTheParagraph()
    {
        var subheading = new DocumentBlockSpec { Type = DocumentBlockTypes.Heading, Text = "Sub", Level = 2 };
        var room = HeadingBlock + 14 + (0.25 * Cm) + 5;

        var document = Layout(FillLeaving(room), Heading("Title"), subheading, Paragraph("Body"));

        await Assert.That(BodyRuns(document.Pages[0])).IsEmpty();
        await Assert.That(BodyRuns(document.Pages[1]).Select(run => run.Text)).IsEquivalentTo(["Title", "Sub", "Body"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task Heading_BeforeATableWhoseFirstRowDoesNotFit_MovesWithTheTable()
    {
        // The header row (10 pt + 2 x 0.12 cm) fits after the heading, the first row doesn't.
        var room = HeadingBlock + 10 + (0.24 * Cm) + 5;

        var document = Layout(FillLeaving(room), Heading("Title"), Table([["a", "1"]]));

        await Assert.That(BodyRuns(document.Pages[0])).IsEmpty();
        await Assert.That(BodyRuns(document.Pages[1]).Select(run => run.Text)).IsEquivalentTo(["Title", "Description", "Amount", "a", "1"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task Heading_BeforeAnImageThatDoesNotFit_MovesWithTheImage()
    {
        var image = new DocumentBlockSpec { Type = DocumentBlockTypes.Image, ImagePath = "x.png", WidthCm = 4 };

        var document = Layout(FillLeaving(HeadingBlock + (1.5 * Cm)), Heading("Title"), image);

        await Assert.That(BodyRuns(document.Pages[0])).IsEmpty();
        await Assert.That(BodyRuns(document.Pages[1])).HasSingleItem();
        await Assert.That(document.Pages[1].Items.OfType<ImageItem>()).HasSingleItem();
    }

    [Test]
    public async Task Heading_SkipsPositionedBlocks_ToFindTheNextFlowBlock()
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

        await Assert.That(BodyRuns(document.Pages[0])).DoesNotContain(run => run.Text == "Title");
        await Assert.That(BodyRuns(document.Pages[1]).Select(run => run.Text)).IsEquivalentTo(["Title", "Aside", "Body"], CollectionOrdering.Matching);
    }

    [Test]
    [Arguments(DocumentBlockTypes.PageBreak)]
    [Arguments(null)]
    public async Task Heading_FollowedByAPageBreakOrNothing_StaysOnThePage(string? next)
    {
        DocumentBlockSpec[] blocks = next is null
            ? [FillLeaving(HeadingBlock + 5), Heading("Title")]
            : [FillLeaving(HeadingBlock + 5), Heading("Title"), new DocumentBlockSpec { Type = next }, Paragraph("Body")];

        var document = Layout(blocks);

        await Assert.That(BodyRuns(document.Pages[0]).Select(run => run.Text)).IsEquivalentTo(["Title"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task Heading_ThatCannotFitWithItsNextLineEvenOnAnEmptyPage_IsPlacedNormally()
    {
        // 724 pt + 0.25 cm + 10 pt is taller than the page body, so moving wouldn't help: the heading stays.
        var huge = new DocumentBlockSpec { Type = DocumentBlockTypes.Heading, Text = "H", Level = 1, Look = new DocumentStyleSpec { FontSize = 724, SpaceBeforeCm = 0 } };

        var document = Layout(Paragraph("Intro"), huge, Paragraph("Body"));

        await Assert.That(BodyRuns(document.Pages[0]).Select(run => run.Text)).IsEquivalentTo(["Intro", "H"], CollectionOrdering.Matching);
        await Assert.That(BodyRuns(document.Pages[1]).Select(run => run.Text)).IsEquivalentTo(["Body"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task Paragraphs_ContinueOnTheNextPage_InOrder()
    {
        var paragraphs = Enumerable.Range(1, 120).Select(i => Paragraph($"Paragraph {i}")).ToArray();
        var document = Layout(paragraphs);

        await Assert.That(document.Pages.Count > 1).IsTrue();
        var texts = document.Pages.SelectMany(page => BodyRuns(page)).Select(run => run.Text).ToArray();
        await Assert.That(texts).IsEquivalentTo(Enumerable.Range(1, 120).Select(i => $"Paragraph {i}"), CollectionOrdering.Matching);
        foreach (var page in document.Pages)
        {
            foreach (var run in BodyRuns(page))
            {
                await Assert.That(run.Baseline <= BodyBottom()).IsTrue();
            }
        }
    }

    [Test]
    public async Task LongParagraph_SplitsBetweenLinesAcrossPages()
    {
        var text = string.Join('\n', Enumerable.Range(1, 100).Select(i => $"line {i}"));
        var document = Layout(Paragraph(text));

        await Assert.That(document.Pages.Count).IsEqualTo(2);
        var firstOnPageTwo = BodyRuns(document.Pages[1]).First();
        await Assert.That(Math.Round(firstOnPageTwo.Baseline, 6)).IsEqualTo(Math.Round(TopMargin + 8, 6));
    }

    [Test]
    public async Task PageBreak_StartsANewPage()
    {
        var document = Layout(Paragraph("one"), new DocumentBlockSpec { Type = DocumentBlockTypes.PageBreak }, Paragraph("two"));

        await Assert.That(document.Pages.Count).IsEqualTo(2);
        await Assert.That((await Assert.That(BodyRuns(document.Pages[1])).HasSingleItem()).Text).IsEqualTo("two");
    }

    [Test]
    public async Task PositionedBlock_DoesNotMoveTheFlow()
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

        var headingRun = await Assert.That(BodyRuns(withPositioned)).HasSingleItem(run => run.Text == "Heading");
        await Assert.That(Math.Round(headingRun.Baseline, 6)).IsEqualTo(Math.Round(TopMargin + (0.8 * 18), 6));
        await Assert.That(headingRun).IsEqualTo(await Assert.That(BodyRuns(withoutPositioned)).HasSingleItem());

        var positionedRun = await Assert.That(BodyRuns(withPositioned)).HasSingleItem(run => run.Text == "Positioned");
        await Assert.That(Math.Round(positionedRun.X, 6)).IsEqualTo(Math.Round(2 * Cm, 6));
        await Assert.That(Math.Round(positionedRun.Baseline, 6)).IsEqualTo(Math.Round((3 * Cm) + 8, 6));
    }

    [Test]
    public async Task FlowParagraph_WithBorderAndPadding_IsFramedInTheFlow()
    {
        var plain = Layout(Paragraph("Plain"));
        var document = Layout(
            new DocumentBlockSpec { Type = DocumentBlockTypes.Paragraph, Text = "Boxed", Border = true, PaddingCm = 0.2 },
            Paragraph("After"));

        var left = (await Assert.That(BodyRuns(plain)).HasSingleItem()).X;
        var top = (await Assert.That(BodyRuns(plain)).HasSingleItem()).Baseline - 8;
        var frame = await Assert.That(document.Pages[0].Items.OfType<RectangleItem>()).HasSingleItem();
        var runs = BodyRuns(document).ToArray();
        await Assert.That(Math.Round(frame.X, 6)).IsEqualTo(Math.Round(left, 6));
        await Assert.That(Math.Round(frame.Top, 6)).IsEqualTo(Math.Round(top, 6));
        await Assert.That(Math.Round(runs[0].X, 6)).IsEqualTo(Math.Round(left + (0.2 * Cm), 6));
        await Assert.That(Math.Round(runs[0].Baseline, 6)).IsEqualTo(Math.Round(top + (0.2 * Cm) + 8, 6));
        await Assert.That(runs[1].Baseline - 8 >= frame.Top + frame.Height).IsTrue().Because("the next paragraph starts below the frame");
    }

    [Test]
    public async Task FlowParagraph_WithBorder_SplitAcrossPages_IsFramedOnEachPage()
    {
        var text = string.Join('\n', Enumerable.Range(1, 120).Select(i => $"line {i}"));
        var document = Layout(new DocumentBlockSpec { Type = DocumentBlockTypes.Paragraph, Text = text, Border = true });

        await Assert.That(document.Pages.Count > 1).IsTrue();
        foreach (var page in document.Pages)
        {
            var frame = await Assert.That(page.Items.OfType<RectangleItem>()).HasSingleItem();
            foreach (var run in BodyRuns(page))
            {
                await Assert.That(run.Baseline).IsBetween(frame.Top, frame.Top + frame.Height);
            }
        }
    }

    [Test]
    public async Task PositionedFrame_DrawsBorderAndInsetsTextByThePadding()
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

        var frame = await Assert.That(document.Pages[0].Items.OfType<RectangleItem>()).HasSingleItem();
        await Assert.That(frame).IsEqualTo(new RectangleItem(10 * Cm, 4 * Cm, 8 * Cm, 3 * Cm, null, RgbColor.Black, 0.5));
        var run = await Assert.That(BodyRuns(document)).HasSingleItem();
        await Assert.That(Math.Round(run.X, 6)).IsEqualTo(Math.Round(10.2 * Cm, 6));
        await Assert.That(Math.Round(run.Baseline, 6)).IsEqualTo(Math.Round((4.2 * Cm) + 8, 6));
    }

    [Test]
    public async Task Table_HeaderRowRepeatsOnEveryPage()
    {
        var rows = Enumerable.Range(1, 120).Select(i => new List<string> { $"Item {i}", $"{i}.00" }).ToList();
        var document = Layout(Table(rows));

        await Assert.That(document.Pages.Count).IsEqualTo(3);
        foreach (var page in document.Pages)
        {
            var runs = BodyRuns(page).ToArray();
            var topRow = runs.Where(run => Math.Abs(run.Baseline - runs.Min(r => r.Baseline)) < Tolerance).ToArray();
            await Assert.That(topRow.Select(run => run.Text)).IsEquivalentTo(["Description", "Amount"], CollectionOrdering.Matching);
            foreach (var run in topRow)
            {
                await Assert.That(run.Color).IsEqualTo(RgbColor.White);
            }
        }

        var bodyTexts = document.Pages.SelectMany(BodyRuns).Select(run => run.Text).Where(text => text.StartsWith("Item ", StringComparison.Ordinal));
        await Assert.That(bodyTexts).IsEquivalentTo(rows.Select(row => row[0]), CollectionOrdering.Matching);
    }

    [Test]
    public async Task Table_RightAlignedColumn_PutsValuesAtTheRightPaddingEdge()
    {
        var rows = new List<List<string>> { new() { "A", "1.00" }, new() { "B", "1234.50" }, new() { "C", "7" } };
        var document = Layout(Table(rows));

        var amountColumnRight = Left + (8 * Cm) + (4 * Cm);
        var amounts = BodyRuns(document).Where(run => run.Text is "1.00" or "1234.50" or "7" or "Amount").ToArray();

        await Assert.That(amounts.Length).IsEqualTo(4);
        foreach (var run in amounts)
        {
            await Assert.That(Math.Round(run.X + run.Width, 6)).IsEqualTo(Math.Round(amountColumnRight - LayoutEngine.CellHorizontalPadding, 6));
        }
    }

    [Test]
    public async Task Table_ZebraShadesAlternateRows_AndHeaderUsesTheAccentColor()
    {
        var rows = Enumerable.Range(1, 4).Select(i => new List<string> { $"Item {i}", "1" }).ToList();
        var document = Layout(new DocumentTemplateSpec
        {
            Theme = new DocumentThemeSpec { AccentColor = "#102030" },
            Blocks = [Table(rows, zebra: true)]
        });

        var fills = document.Pages[0].Items.OfType<RectangleItem>().Where(rect => rect.Fill is not null).ToArray();

        await Assert.That(fills.Length).IsEqualTo(3);
        await Assert.That(fills[0].Fill).IsEqualTo(new RgbColor(0x10, 0x20, 0x30));
        foreach (var fill in fills[1..])
        {
            await Assert.That(fill.Fill).IsEqualTo(LayoutEngine.ZebraColor);
        }
        await Assert.That(fills[2].Top > fills[1].Top).IsTrue();
    }

    [Test]
    public async Task Table_ZebraWithRowBorders_LeavesTheRulesUncovered()
    {
        var table = Table([.. Enumerable.Range(1, 4).Select(i => new List<string> { $"Item {i}", "1" })], zebra: true, borders: "rows");
        var items = Layout(new DocumentTemplateSpec { Blocks = [table] }).Pages[0].Items.ToList();

        var fills = items.OfType<RectangleItem>().Where(rect => rect.Fill == LayoutEngine.ZebraColor).ToList();
        var rules = items.OfType<LineItem>().ToList();

        await Assert.That(fills).IsNotEmpty();
        foreach (var fill in fills)
        {
            // Every rule drawn before the shading (so under it) ends above or starts below it.
            var before = rules.Where(rule => items.IndexOf(rule) < items.IndexOf(fill));
            await Assert.That(before).All(rule =>
                rule.Y1 + (rule.Thickness / 2) <= fill.Top + 1e-6 || rule.Y1 - (rule.Thickness / 2) >= fill.Top + fill.Height - 1e-6);
        }
    }

    [Test]
    public async Task Table_CellTextWraps_AndRowsGrowToTheTallestCell()
    {
        var longText = string.Join(' ', Enumerable.Repeat("word", 40));
        var document = Layout(Table([new() { longText, "1" }, new() { "short", "2" }]));

        var runs = BodyRuns(document).ToArray();
        var descriptionRight = Left + (8 * Cm) - LayoutEngine.CellHorizontalPadding;
        var wrapped = runs.Where(run => run.Text.StartsWith("word", StringComparison.Ordinal)).ToArray();

        await Assert.That(wrapped.Length > 1).IsTrue();
        foreach (var run in wrapped)
        {
            await Assert.That(run.X + run.Width <= descriptionRight + Tolerance).IsTrue();
        }
        var shortRun = await Assert.That(runs).HasSingleItem(run => run.Text == "short");
        await Assert.That(shortRun.Baseline > wrapped[^1].Baseline).IsTrue();
    }

    [Test]
    public async Task Table_RowsAreNeverSplit_AndTooTallRowFailsNamingTableAndRow()
    {
        var tallCell = string.Join('\n', Enumerable.Range(1, 200).Select(i => $"line {i}"));
        var spec = new DocumentTemplateSpec { Blocks = [Paragraph("intro"), Table([new() { "ok", "1" }, new() { tallCell, "2" }])] };

        var exception = Assert.ThrowsExactly<InvalidOperationException>(() => LayoutEngine.Layout(spec, new FakeResources(), TestContext.Current!.Execution.CancellationToken));

        await Assert.That(exception.Message).Contains("blocks[1]", StringComparison.Ordinal);
        await Assert.That(exception.Message).Contains("row 2", StringComparison.Ordinal);
    }

    [Test]
    public async Task Table_RowThatDoesNotFit_MovesWhole()
    {
        var rows = Enumerable.Range(1, 60).Select(i => new List<string> { $"Item {i}\nsecond line", "1" }).ToList();
        var document = Layout(Table(rows));

        foreach (var page in document.Pages)
        {
            var items = BodyRuns(page).Where(run => run.Text.StartsWith("Item ", StringComparison.Ordinal)).ToArray();
            var seconds = BodyRuns(page).Count(run => run.Text == "second line");
            await Assert.That(seconds).IsEqualTo(items.Length);
        }
    }

    [Test]
    public async Task ColumnWidths_DeclaredSharedAndScaled()
    {
        await Assert.That(LayoutEngine.ResolveColumnWidths(
                [Column("a", 5 * Cm, TextAlignment.Left), Column("b", null, TextAlignment.Left), Column("c", null, TextAlignment.Left)],
                17 * Cm))
            .IsEquivalentTo([5 * Cm, 6 * Cm, 6 * Cm], new ToleranceComparer(), CollectionOrdering.Matching);

        var scaled = LayoutEngine.ResolveColumnWidths(
            [Column("a", 10 * Cm, TextAlignment.Left), Column("b", 30 * Cm, TextAlignment.Left)],
            20 * Cm);
        await Assert.That(scaled.Select(width => Math.Round(width, 9))).IsEquivalentTo([5 * Cm, 15 * Cm], new ToleranceComparer(), CollectionOrdering.Matching);
    }

    [Test]
    public async Task FlowImage_KeepsAspectRatio_AndAligns()
    {
        var document = Layout(
            new DocumentBlockSpec { Type = DocumentBlockTypes.Image, ImagePath = "wide.png", WidthCm = 4, Alignment = "center" },
            Paragraph("after"));

        var image = await Assert.That(document.Pages[0].Items.OfType<ImageItem>()).HasSingleItem();
        await Assert.That(Math.Round(image.Width, 6)).IsEqualTo(Math.Round(4 * Cm, 6));
        await Assert.That(Math.Round(image.Height, 6)).IsEqualTo(Math.Round(2 * Cm, 6));
        await Assert.That(Math.Round(image.X, 6)).IsEqualTo(Math.Round(Left + ((ContentWidth - (4 * Cm)) / 2), 6));
        await Assert.That(Math.Round(image.Top, 6)).IsEqualTo(Math.Round(TopMargin, 6));
        var after = await Assert.That(BodyRuns(document)).HasSingleItem();
        await Assert.That(Math.Round(after.Baseline, 6)).IsEqualTo(Math.Round(TopMargin + (2 * Cm) + (0.2 * Cm) + 8, 6));
    }

    [Test]
    public async Task PositionedImage_IsPlacedAtItsPosition_WithExplicitSize()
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

        await Assert.That(await Assert.That(document.Pages[0].Items.OfType<ImageItem>()).HasSingleItem()).IsEqualTo(new ImageItem("wide.png", 10 * Cm, 1 * Cm, 8 * Cm, 3 * Cm));
    }

    [Test]
    [Arguments(4.0, 4.0, true, 4.0, 2.0)]
    [Arguments(4.0, 4.0, false, 4.0, 4.0)]
    [Arguments(null, 1.0, true, 2.0, 1.0)]
    public async Task ImageSize_HonoursWidthHeightAndAspectRatio(double? width, double? height, bool keep, double expectedWidth, double expectedHeight)
    {
        var (actualWidth, actualHeight) = LayoutEngine.ResolveImageSize(width * Cm, height * Cm, keep, 200, 100);

        await Assert.That(Math.Round(actualWidth, 6)).IsEqualTo(Math.Round(expectedWidth * Cm, 6));
        await Assert.That(Math.Round(actualHeight, 6)).IsEqualTo(Math.Round(expectedHeight * Cm, 6));
    }

    [Test]
    public async Task ImageWithoutSize_UsesOnePointPerPixel()
    {
        await Assert.That(LayoutEngine.ResolveImageSize(null, null, true, 200, 100)).IsEqualTo((200d, 100d));
    }

    [Test]
    public async Task DividerAndSpacer_AdvanceTheFlow()
    {
        var document = Layout(
            new DocumentBlockSpec { Type = DocumentBlockTypes.Divider },
            new DocumentBlockSpec { Type = DocumentBlockTypes.Spacer, SpacingCm = 1 },
            Paragraph("after"));

        var line = await Assert.That(document.Pages[0].Items.OfType<LineItem>()).HasSingleItem();
        await Assert.That(line.Color).IsEqualTo(RgbColor.DefaultAccent);
        await Assert.That(Math.Round(line.X1, 6)).IsEqualTo(Math.Round(Left, 6));
        await Assert.That(Math.Round(line.X2, 6)).IsEqualTo(Math.Round(Right, 6));
        var after = await Assert.That(BodyRuns(document)).HasSingleItem();
        await Assert.That(Math.Round(after.Baseline, 6)).IsEqualTo(Math.Round(TopMargin + 1 + (0.2 * Cm) + (1 * Cm) + 8, 6));
    }

    [Test]
    public async Task Footer_ShowsPageXOfY_OnEveryPage_AndHeaderTextOnEveryPage()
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

        var document = LayoutEngine.Layout(spec, new FakeResources(), TestContext.Current!.Execution.CancellationToken);

        await Assert.That(document.Pages.Count).IsEqualTo(3);
        for (var i = 0; i < 3; i++)
        {
            var gray = document.Pages[i].Items.OfType<TextRun>().Where(run => run.Color == RgbColor.Gray).ToArray();
            await Assert.That(gray.Select(run => run.Text)).IsEquivalentTo(["Confidential", "Contoso Ltd", $"{i + 1} / 3"], CollectionOrdering.Matching);
            foreach (var run in gray)
            {
                await Assert.That(run.FontSize).IsEqualTo(9);
            }
            await Assert.That(gray[2].Baseline > gray[1].Baseline).IsTrue();
        }
    }

    [Test]
    public async Task Body_StaysClearOfTheFooterBand()
    {
        var document = Layout(Enumerable.Range(1, 200).Select(i => Paragraph($"p{i}")).ToArray());

        foreach (var page in document.Pages)
        {
            var footerTop = page.Items.OfType<TextRun>().Where(run => run.Color == RgbColor.Gray).Min(run => run.Baseline - (0.8 * 9));
            var bodyBottom = BodyRuns(page).Max(run => run.Baseline + (0.2 * 10));
            await Assert.That(bodyBottom <= footerTop).IsTrue();
        }
    }

    [Test]
    [Arguments("Page {page}\nof {pages}\nContoso")]
    [Arguments("Page {page} of {pages} - this long footer note wraps onto several lines of the page number band, " +
        "because it is much wider than the page between its left and right margins at nine points, and it goes on " +
        "for a while longer still, so that the band needs a third and even a fourth line before it ends here")]
    public async Task MultiLinePageNumber_ReservesItsHeight_AndTheBodyStaysClear(string pageNumberText)
    {
        var spec = new DocumentTemplateSpec
        {
            Theme = new DocumentThemeSpec { PageNumberText = pageNumberText, FooterText = "Contoso Ltd" },
            Blocks = [.. Enumerable.Range(1, 200).Select(i => Paragraph($"p{i}"))]
        };

        var document = LayoutEngine.Layout(spec, new FakeResources(), TestContext.Current!.Execution.CancellationToken);

        await Assert.That(document.Pages.Count > 1).IsTrue();
        foreach (var page in document.Pages)
        {
            var band = page.Items.OfType<TextRun>().Where(run => run.Color == RgbColor.Gray).ToArray();
            await Assert.That(band.Length >= 4).IsTrue().Because($"Expected the footer and at least 3 page number lines, got {band.Length} lines.");
            var footerTop = band.Min(run => run.Baseline - (0.8 * 9));
            var bodyBottom = BodyRuns(page).Max(run => run.Baseline + (0.2 * 10));
            await Assert.That(bodyBottom <= footerTop).IsTrue().Because($"The body ends at {bodyBottom}, below the footer top {footerTop}.");
        }
    }

    [Test]
    public async Task TextLineTallerThanThePage_FailsNamingTheBlock()
    {
        var spec = new DocumentTemplateSpec
        {
            Blocks =
            [
                Paragraph("intro"),
                new DocumentBlockSpec { Type = DocumentBlockTypes.Paragraph, Text = "huge", Look = new DocumentStyleSpec { FontSize = 2000 } }
            ]
        };

        var exception = Assert.ThrowsExactly<InvalidOperationException>(() => LayoutEngine.Layout(spec, new FakeResources(), TestContext.Current!.Execution.CancellationToken));

        await Assert.That(exception.Message).Contains("blocks[1]", StringComparison.Ordinal);
        await Assert.That(exception.Message).Contains("does not fit on a page", StringComparison.Ordinal);
    }

    [Test]
    public async Task RandomText_NeverLeavesTheContentBox()
    {
        var random = new Random(1234);
        for (var sample = 0; sample < 20; sample++)
        {
            var words = Enumerable.Range(0, random.Next(1, 400))
                .Select(_ => new string('a', random.Next(1, random.Next(2) == 0 ? 8 : 140)))
                .ToArray();
            var alignment = new[] { "left", "center", "right", "justify" }[random.Next(4)];
            var document = Layout(Paragraph(string.Join(' ', words), alignment: alignment));

            foreach (var run in document.Pages.SelectMany(BodyRuns))
            {
                await Assert.That(run.X >= Left - Tolerance).IsTrue();
                await Assert.That(run.X + run.Width <= Right + Tolerance).IsTrue();
                await Assert.That(run.Baseline <= BodyBottom()).IsTrue();
            }
            await Assert.That(string.Concat(document.Pages.SelectMany(BodyRuns).Select(run => run.Text.Replace(" ", string.Empty, StringComparison.Ordinal)))).IsEqualTo(string.Concat(words));
        }
    }

    private static double BodyBottom() => (29.7 - 1.8) * Cm;

    private static LaidOutDocument Layout(params DocumentBlockSpec[] blocks)
    {
        return Layout(new DocumentTemplateSpec { Blocks = [.. blocks] });
    }

    private static LaidOutDocument Layout(DocumentTemplateSpec spec) => LayoutEngine.Layout(spec, new FakeResources(), TestContext.Current!.Execution.CancellationToken);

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

    private static DocumentBlockSpec Table(List<List<string>> rows, bool zebra = false, string? borders = null)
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
            Zebra = zebra,
            Borders = borders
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
