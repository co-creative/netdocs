using System.Globalization;
using Net.Code.Pdf.Templating;
using Net.Code.Pdf.Templating.Models;
using Net.Code.Pdf.Templating.Rendering;
using Net.Code.Pdf.Templating.Rendering.Fonts;
using Net.Code.Pdf.Templating.Rendering.Layout;
using Net.Code.Pdf.Templating.Rendering.Reporting;

namespace Net.Code.Pdf.UnitTests;

/// <summary>
/// The flow over the pages on its own (the cursor and the page breaks), and the parts that place blocks with it. The body
/// is 200 points wide and 100 high, a line of text 10 high.
/// </summary>
public sealed class LayoutFlowTests
{
    private static readonly FlowArea LeftToRight = new(20, 200);
    private static readonly FlowArea RightToLeft = new(220, 200, RightToLeft: true);

    [Test]
    public async Task Area_PlacesFromItsStartEdge()
    {
        await Assert.That(LeftToRight.LeftOf(10, 30)).IsEqualTo(30);
        await Assert.That(RightToLeft.LeftOf(10, 30)).IsEqualTo(180);
        await Assert.That(RightToLeft.Left).IsEqualTo(20);
        await Assert.That(LeftToRight.Align(TextAlignment.Right, 30)).IsEqualTo(190);
        await Assert.That(RightToLeft.Align(TextAlignment.Right, 30)).IsEqualTo(20);
        await Assert.That(RightToLeft.Align(TextAlignment.Center, 30)).IsEqualTo(LeftToRight.Align(TextAlignment.Center, 30));
    }

    [Test]
    public async Task Area_IndentsAtItsStartAndEnd()
    {
        await Assert.That(LeftToRight.Indent(15, 5)).IsEqualTo(new FlowArea(35, 180));
        await Assert.That(RightToLeft.Indent(15, 5)).IsEqualTo(new FlowArea(205, 180, RightToLeft: true));
        await Assert.That(new FlowArea(0, 10).Inset(8).Width).IsEqualTo(1);
    }

    [Test]
    public async Task Flow_WhatDoesntFit_StartsTheNextPage_ButNotFromAnEmptyOne()
    {
        var (layout, _) = Layout();
        var flow = layout.Flow;

        flow.EnsureRoom(500);
        var onEmptyPage = layout.Canvas.PageCount;
        flow.Advance(60);
        flow.EnsureRoom(40);
        var fits = layout.Canvas.PageCount;
        flow.EnsureRoom(41);

        await Assert.That(onEmptyPage).IsEqualTo(1);
        await Assert.That(fits).IsEqualTo(1);
        await Assert.That(layout.Canvas.PageCount).IsEqualTo(2);
        await Assert.That(flow.Cursor).IsEqualTo(0);
        await Assert.That(layout.Canvas.Events.Single().Cause).IsEqualTo(PageBreakCause.Content);
    }

    [Test]
    public async Task Flow_BoxPadding_StaysFreeAtBothEndsOfThePage()
    {
        var flow = Layout().Layout.Flow;
        flow.BoxPadding = 10;
        flow.AddSpaceBefore(25);

        await Assert.That(flow.Cursor).IsEqualTo(10);
        await Assert.That(flow.AtPageTop).IsTrue();
        await Assert.That(flow.Fits(80)).IsTrue();
        await Assert.That(flow.Fits(81)).IsFalse();
    }

    [Test]
    public async Task Flow_SpaceThatDoesntFit_EndsThePage()
    {
        var (layout, _) = Layout();
        layout.Flow.Advance(90);
        layout.Flow.AddSpaceBefore(10);

        await Assert.That(layout.Canvas.PageCount).IsEqualTo(2);
        await Assert.That(layout.Flow.Cursor).IsEqualTo(0);
    }

    [Test]
    public async Task Flow_AHeadingsPage_KeepsTheSpacersAboveIt()
    {
        var (layout, _) = Layout();
        layout.Flow.AddSpacer(30);
        layout.Flow.StartPage("true");

        await Assert.That(layout.Canvas.PageCount).IsEqualTo(1);
        await Assert.That(layout.Flow.Cursor).IsEqualTo(30);
    }

    [Test]
    [Arguments("true", 2)]
    [Arguments("left", 2)]
    [Arguments("right", 3)]
    public async Task Flow_AHeadingsPage_IsOnItsSide(string side, int page)
    {
        var (layout, _) = Layout();
        layout.Flow.Advance(30);
        layout.Flow.StartPage(side);

        await Assert.That(layout.Canvas.PageCount).IsEqualTo(page);
        await Assert.That(layout.Furniture.IsBlank(1)).IsEqualTo(page == 3);
        await Assert.That(layout.Flow.StartedByLayout).IsFalse();
    }

    [Test]
    [Arguments(true, 40)]
    [Arguments(false, 10)]
    public async Task Flow_WhatIsPlacedAtTheTop_PushesTheBlockDown_AndLeavesItsAreaAlone(bool places, double cursor)
    {
        var flow = Layout().Layout.Flow;
        var area = flow.Body.Indent(50, 0);
        flow.Area = area;
        flow.BoxPadding = 10;
        flow.StartContent();
        var during = default(FlowArea);
        flow.PlaceAtTop(() =>
        {
            during = flow.Area;
            flow.Advance(places ? 30 : 0);
            return places;
        });

        await Assert.That(during).IsEqualTo(flow.Body);
        await Assert.That(flow.Area).IsEqualTo(area);
        await Assert.That(flow.BoxPadding).IsEqualTo(10);
        await Assert.That(flow.Cursor).IsEqualTo(cursor);
    }

    [Test]
    public async Task Text_ALongParagraph_LeavesTwoLinesOnEachPage()
    {
        var (layout, _) = Layout();
        layout.Flow.Advance(10);
        new TextPlacer(layout).Add(Text(0, lines: 10), next: null);

        // Nine lines fit, but the last isn't left alone.
        await Assert.That(Lines(layout, 0)).IsEqualTo(8);
        await Assert.That(Lines(layout, 1)).IsEqualTo(2);
    }

    [Test]
    public async Task Table_FromTheRight_PutsItsFirstColumnThere()
    {
        var (layout, _) = Layout(RightToLeft);
        var table = new TableBlock(
            0,
            [new TableColumn([], 50, TextAlignment.Left), new TableColumn([], 70, TextAlignment.Left)],
            [[[Span("a")], [Span("b")]]],
            Zebra: false,
            HeaderRow: false);
        new TablePlacer(layout).Add(table, next: null);

        var cells = layout.Canvas.ItemsOn(0).OfType<RectangleItem>().Select(cell => (cell.X, cell.Width)).ToArray();
        await Assert.That(cells).IsEquivalentTo([(170d, 50d), (100d, 70d)]);
    }

    [Test]
    public async Task Table_OverTwoPages_RepeatsItsHeader()
    {
        var (layout, _) = Layout();
        var rows = Enumerable.Range(0, 8).Select(_ => (IReadOnlyList<IReadOnlyList<StyledText>>)[[Span("cell")]]).ToArray();
        new TablePlacer(layout).Add(new TableBlock(0, [new TableColumn([Span("head")], null, TextAlignment.Left)], rows, Zebra: false), next: null);

        await Assert.That(layout.Canvas.PageCount).IsEqualTo(2);
        await Assert.That(layout.Canvas.ItemsOn(1).OfType<TextRun>().First().Text).IsEqualTo("head");
        await Assert.That(layout.Canvas.Events.Count(change => change.Type == LayoutEventType.HeaderRepeated)).IsEqualTo(1);
    }

    [Test]
    [Arguments(false, 20)]
    [Arguments(true, 180)]
    public async Task Image_StartsAtTheStartEdge(bool rightToLeft, double x)
    {
        var (layout, _) = Layout(rightToLeft ? RightToLeft : LeftToRight);
        new WholeBlockPlacer(layout).AddImage(Image(0), caption: null, next: null);

        await Assert.That(layout.Canvas.ItemsOn(0).OfType<ImageItem>().Single().X).IsEqualTo(x);
    }

    [Test]
    [Arguments(false, 25, 20.75)]
    [Arguments(true, 210, 219.25)]
    public async Task Marks_AreAtTheStartEdge(bool rightToLeft, double marker, double rule)
    {
        var (layout, _) = Layout(rightToLeft ? RightToLeft : LeftToRight);
        var item = new TextBlock(0, [Span("x")], Style, TextAlignment.Left, 0, false, null)
        {
            Containers = [new LayoutContainer(DocumentContainerKind.ListItem, indent: 15, marker: "-", markerColumn: 10)],
        };
        var quote = Text(1, lines: 1) with { Containers = [new LayoutContainer(DocumentContainerKind.Quote, indent: 15)] };
        layout.Marks.Placed(item, 0, 10, 8);
        layout.Marks.Placed(quote, 10, 20, 18);
        layout.Marks.CloseAll();

        // The marker, 5 wide, ends its column of 10; the rule, 1.5 wide, is along the edge.
        await Assert.That(layout.Canvas.ItemsOn(0).OfType<TextRun>().Single().X).IsEqualTo(marker);
        await Assert.That(layout.Canvas.ItemsOn(0).OfType<LineItem>().Single().X1).IsEqualTo(rule);
    }

    [Test]
    public async Task Columns_ShareTheBody_AndEndBelowTheHighest()
    {
        var (layout, columns) = Layout(RightToLeft);
        var row = new DocumentColumnsSpec(0, "bottom");
        LayoutContainer[] containers = [Column(row), Column(row)];
        LayoutBlock[] blocks =
        [
            Text(0, lines: 1) with { Containers = [containers[0]] },
            Text(1, lines: 3) with { Containers = [containers[1]] },
        ];
        columns.Find(blocks);
        columns.Start(columns.StartingAt(0)!, blocks, 0, new KeepRules(layout, columns));
        var first = (layout.Flow.Cursor, layout.Measurer.AreaOf(blocks[0]).Left);
        columns.StartBlock(columns.Open!, blocks, 1);
        var second = (layout.Flow.Cursor, layout.Measurer.AreaOf(blocks[1]).Left);
        columns.End(columns.Open!);

        await Assert.That(first).IsEqualTo((20d, 120d));
        await Assert.That(second).IsEqualTo((0d, 20d));
        await Assert.That(layout.Flow.Cursor).IsEqualTo(30);
        await Assert.That(columns.Open).IsNull();
    }

    [Test]
    public async Task KeepRules_ABlockKeptWithTheNext_NeedsRoomForItsFirstLines()
    {
        var (layout, columns) = Layout();
        LayoutBlock[] blocks = [Text(0, lines: 1) with { KeepWithNext = true }, Text(1, lines: 6)];
        var keep = new KeepRules(layout, columns);

        await Assert.That(keep.RoomToStart(blocks, 0)!.Value.Height).IsEqualTo(30);
        await Assert.That(keep.RoomAfter(blocks, 0)!.Value.Height).IsEqualTo(20);
        await Assert.That(keep.RoomAfter(blocks, 1)).IsNull();
    }

    [Test]
    public async Task Floats_WaitForTheTopOfTheNextPage()
    {
        var (layout, _) = Layout();
        var floats = new FloatingImages(layout, new TextPlacer(layout), new WholeBlockPlacer(layout));
        layout.Flow.PageStarted = floats.PlaceAtPageTop;
        LayoutBlock[] blocks = [Image(0) with { Floats = true }, new SpacerBlock(1, 5), Text(2, lines: 1)];
        layout.Flow.Advance(80);

        var moved = floats.MovesAway((ImageBlock)blocks[0], blocks, 0);
        var before = layout.Canvas.PageCount;
        layout.Begin(blocks[2] with { Line = 7 }, node: null);
        layout.Measurer.Line = 7;
        layout.Flow.EnsureRoom(30);

        // The block being added goes on as it was: an error in it still names its own line.
        await Assert.That((layout.Measurer.Line, layout.Canvas.Origin.Line, layout.Canvas.Node)).IsEqualTo((7, 7, null));
        await Assert.That(moved).IsTrue();
        await Assert.That(floats.LastMoved).IsEqualTo(1);
        await Assert.That(before).IsEqualTo(1);
        await Assert.That(layout.Canvas.ItemsOn(1).OfType<ImageItem>().Single().Top).IsEqualTo(0);
        await Assert.That(layout.Flow.Cursor).IsGreaterThanOrEqualTo(30);
    }

    private static TextStyle Style => new(10, Bold: false, Italic: false);

    private static StyledText Span(string text) => new(text, FontStyle.Regular);

    private static TextBlock Text(int index, int lines) =>
        new(index, [Span(string.Join('\n', Enumerable.Repeat("text", lines)))], Style, TextAlignment.Left, 0, false, null);

    private static ImageBlock Image(int index) => new(index, "image.png", null, null, true, TextAlignment.Left, null);

    private static LayoutContainer Column(DocumentColumnsSpec row)
    {
        var column = new DocumentContainerSpec { Kind = DocumentContainerKind.Column, Columns = row };
        row.Columns.Add(column);
        return new LayoutContainer(DocumentContainerKind.Column, 0) { Column = column };
    }

    private static int Lines(LayoutContext layout, int page) => layout.Canvas.ItemsOn(page).OfType<TextRun>().Count();

    private static (LayoutContext Layout, ColumnRows Columns) Layout(FlowArea? area = null)
    {
        const double top = 0;
        const double bottom = 100;
        var body = area ?? LeftToRight;
        var resources = new FixedResources();
        var structure = new StructureBuilder();
        var canvas = new PageCanvas(structure.Document, mirrorShift: 0);
        var measurer = new BlockMeasurer(resources, body, 10, hyphenate: null, CultureInfo.InvariantCulture);
        var furniture = new PageFurniture(new DocumentTemplateSpec(), resources, canvas, measurer, body.Left, body.Width, pageHeight: 300);
        var notes = new PageFootnotes(canvas, measurer, structure, body, top, bottom, RgbColor.Black, RgbColor.Black);
        var marks = new ContainerMarks(canvas, structure, resources, body, top, 10, RgbColor.Black, RgbColor.Black, notes.BottomOf);
        var flow = new PageFlow(canvas, notes, furniture, body, top, bottom);
        var layout = new LayoutContext(flow, canvas, structure, measurer, notes, marks, furniture, resources, RgbColor.Black, RgbColor.Black);
        return (layout, new ColumnRows(layout));
    }
}
