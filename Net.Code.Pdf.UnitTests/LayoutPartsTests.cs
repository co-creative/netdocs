using Net.Code.Pdf.Templating;
using Net.Code.Pdf.Templating.Models;
using Net.Code.Pdf.Templating.Rendering;
using Net.Code.Pdf.Templating.Rendering.Fonts;
using Net.Code.Pdf.Templating.Rendering.Images;
using Net.Code.Pdf.Templating.Rendering.Layout;
using Net.Code.Pdf.Templating.Rendering.Reporting;

namespace Net.Code.Pdf.UnitTests;

/// <summary>The parts of the layout engine on their own: the pages being filled, and the notes at their bottom.</summary>
public sealed class LayoutPartsTests
{
    private const double BodyTop = 50;
    private const double BodyBottom = 150;

    [Test]
    public async Task Canvas_FacingPages_MovesFlowContentOfEvenPagesOnly_NotPositionedContent()
    {
        var canvas = new PageCanvas(new DocumentStructure(), mirrorShift: 10);
        canvas.AddPage();
        canvas.Emit(Line(5));
        canvas.AddPage();
        canvas.Emit(Line(5));
        canvas.Absolute = true;
        canvas.Emit(Line(5));

        await Assert.That(canvas.ItemsOn(0).Cast<LineItem>().Select(line => line.X1)).IsEquivalentTo([5d]);
        await Assert.That(canvas.ItemsOn(1).Cast<LineItem>().Select(line => line.X1)).IsEquivalentTo([15d, 5d]);
    }

    [Test]
    public async Task Canvas_ABlockOverTwoPages_IsAPartOnEach()
    {
        var canvas = new PageCanvas(new DocumentStructure(), mirrorShift: 0);
        canvas.AddPage();
        canvas.Begin(new Origin(LayoutBlockKind.Paragraph, 7, [], null));
        canvas.Extend(0, 10, 100, 5);
        canvas.Extend(0, 15, 80, 5);
        canvas.AddPage();
        canvas.Extend(0, 0, 100, 5);

        var first = canvas.Build(0).Blocks.Single();
        var second = canvas.Build(1).Blocks.Single();

        await Assert.That(first.Box).IsEqualTo(new LayoutBox(0, 10, 100, 10));
        await Assert.That(second.Box).IsEqualTo(new LayoutBox(0, 0, 100, 5));
        await Assert.That(second.Line).IsEqualTo(7);
    }

    [Test]
    public async Task Canvas_AnIdPlacedTwice_KeepsItsFirstPlace()
    {
        var canvas = new PageCanvas(new DocumentStructure(), mirrorShift: 0);
        canvas.AddPage();
        canvas.AddAnchor("a", 0, 1);
        canvas.AddPage();
        canvas.AddAnchor("a", 0, 2);

        await Assert.That(canvas.Anchors.Single()).IsEqualTo(new LayoutAnchor("a", 1, 0, 1));
    }

    [Test]
    public async Task Footnotes_TakeTheirHeightFromThePage_OncePerPage()
    {
        var (canvas, notes) = Notes(lines: 2);
        var before = notes.BottomOf(0);

        notes.Add([Reference()], contentBottom: 60, boxPadding: 0);
        var after = notes.BottomOf(0);

        await Assert.That(before).IsEqualTo(BodyBottom);
        await Assert.That(before - after).IsEqualTo(LayoutEngine.NotesOverhead + 20).Within(0.001);
        await Assert.That(notes.HeightOf([Reference()])).IsEqualTo(0);
        await Assert.That(canvas.LinkTargets["n"]).IsEqualTo("n");
    }

    [Test]
    public async Task Footnotes_WhatDoesntFit_GoesOnOnTheNextPage()
    {
        var (canvas, notes) = Notes(lines: 4);

        // Room for the rule and two of the four lines.
        notes.Add([Reference()], contentBottom: BodyBottom - LayoutEngine.NotesOverhead - 25, boxPadding: 0);
        var waited = notes.Waiting;
        canvas.AddPage();
        notes.AddPage(boxPadding: 0);

        await Assert.That(waited).IsTrue();
        await Assert.That(notes.Waiting).IsFalse();
        await Assert.That(BodyBottom - notes.BottomOf(0)).IsEqualTo(LayoutEngine.NotesOverhead + 20).Within(0.001);
        await Assert.That(BodyBottom - notes.BottomOf(1)).IsEqualTo(LayoutEngine.NotesOverhead + 20).Within(0.001);
    }

    private static LineItem Line(double x) => new(x, 0, x + 1, 0, 1, RgbColor.Black);

    private static TextLine Reference() => new([new TextSegment("1", 0, 5, Link: "#n") { Superscript = true }]);

    // One note of so many 10 pt lines, with the id n, on a first page.
    private static (PageCanvas Canvas, PageFootnotes Notes) Notes(int lines)
    {
        var structure = new StructureBuilder();
        var canvas = new PageCanvas(structure.Document, mirrorShift: 0);
        var measurer = new BlockMeasurer(new Resources(), 0, 200, 10, hyphenate: null, System.Globalization.CultureInfo.InvariantCulture);
        var notes = new PageFootnotes(canvas, measurer, structure, 0, BodyTop, BodyBottom, RgbColor.Black, RgbColor.Black);
        var text = string.Join('\n', Enumerable.Repeat("note", lines));
        notes.Set([new TextBlock(0, [new StyledText(text, FontStyle.Regular)], new TextStyle(10, Bold: false, Italic: false), TextAlignment.Left, 0, false, null) { Anchor = "n", PageNote = true }]);
        canvas.AddPage();
        notes.AddPage(boxPadding: 0);
        return (canvas, notes);
    }

    private sealed class Resources : ILayoutResources
    {
        public IFontMetrics GetFont(FontStyle style) => new Fixed();

        public ImageInfo GetImage(string imagePath) => throw new NotSupportedException();
    }

    private sealed class Fixed : IFontMetrics
    {
        public string DisplayName => "Fixed";

        public double Ascent => 0.8;

        public double Descent => -0.2;

        public double LineGap => 0;

        public bool CanRender(int codePoint) => true;

        public double GetAdvanceWidth(int codePoint) => 0.5;
    }
}
