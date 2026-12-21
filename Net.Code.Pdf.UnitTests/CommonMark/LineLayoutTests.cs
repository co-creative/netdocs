using System.Globalization;
using System.Text.Json;
using Net.Code.Pdf.Templating;
using Net.Code.Pdf.Templating.Models;
using Net.Code.Pdf.Templating.Rendering.Fonts;
using Net.Code.Pdf.Templating.Rendering.Images;
using Net.Code.Pdf.Templating.Rendering.Layout;
using Net.Code.Pdf.Templating.Services;

namespace Net.Code.Pdf.UnitTests.CommonMark;

/// <summary>
/// Newlines and blank lines as typed (specs/markdown-templates/spec.md, "Line breaks and blank lines as typed"),
/// checked on the laid-out model with a fixed-width test font (every character 0.5 em wide, line height 1 em).
/// </summary>
public sealed class LineLayoutTests
{
    private const double FontSize = LayoutEngine.DefaultFontSize;
    private const double LineHeight = FontSize;
    private const double ParagraphGap = LayoutBlockMapper.ParagraphSpaceAfter;
    private static readonly double Top = LayoutEngine.DefaultMarginCm * LayoutEngine.Cm;
    private const string CommonMark = "markdown:\n  breaks: false\n  blankLines: collapse\n";

    [Test]
    public async Task TwoPlaceholdersOnTwoLines_PrintOnTwoLines()
    {
        var runs = Runs(Layout("{{ number }}\n{{ date }}", json: """{"number":"F-1","date":"2026-12-15"}"""));

        await Assert.That(runs.Select(run => run.Text.Trim())).IsEquivalentTo(["F-1", "2026-12-15"], CollectionOrdering.Matching);
        await Assert.That(Math.Round(runs[1].Baseline - runs[0].Baseline, 6)).IsEqualTo(Math.Round(LineHeight, 6));
    }

    [Test]
    public async Task BreaksFalse_JoinsTheLinesWithASpace()
    {
        var runs = Runs(Layout("one\ntwo", frontMatter: CommonMark));

        await Assert.That((await Assert.That(runs).HasSingleItem()).Text.Trim()).IsEqualTo("one two");
    }

    [Test]
    [Arguments("a\n\nb", 0)]
    [Arguments("a\n\n\nb", 1)]
    [Arguments("a\n\n\n\nb", 2)]
    [Arguments("a\n\n[x]: https://example.com\n\nb", 0)]
    public async Task BlankLines_AddALineOfSpaceEach_BeyondTheFirst(string body, int extraLines)
    {
        var runs = Runs(Layout(body));

        await Assert.That(Math.Round(runs[1].Baseline - runs[0].Baseline, 6)).IsEqualTo(Math.Round(LineHeight + ParagraphGap + (extraLines * LineHeight), 6));
    }

    [Test]
    public async Task BlankLinesCollapse_KeepsOneGap()
    {
        var runs = Runs(Layout("a\n\n\n\nb", frontMatter: CommonMark));

        await Assert.That(Math.Round(runs[1].Baseline - runs[0].Baseline, 6)).IsEqualTo(Math.Round(LineHeight + ParagraphGap, 6));
    }

    [Test]
    public async Task BlankLinesBeforeTheFirstBlock_AddNothing()
    {
        var runs = Runs(Layout("\n\n\n\na"));

        await Assert.That(Math.Round((await Assert.That(runs).HasSingleItem()).Baseline, 6)).IsEqualTo(Math.Round(Top + (0.8 * FontSize), 6));
    }

    [Test]
    public async Task SpaceThatDoesNotFit_EndsThePage_AndTheBlockStartsAtTheTop()
    {
        // 50 one-line paragraphs fill most of the first page; twenty blank lines of space can't fit below the last one.
        var lines = string.Join("\n\n", Enumerable.Range(1, 50).Select(i => $"p{i}"));
        var document = Layout(lines + "\n\n" + string.Concat(Enumerable.Repeat("\n", 20)) + "next");

        var last = document.Pages[^1];
        var next = await Assert.That(Runs(last)).HasSingleItem(run => run.Text.Trim() == "next");
        await Assert.That(Math.Round(next.Baseline, 6)).IsEqualTo(Math.Round(Top + (0.8 * FontSize), 6));
    }

    [Test]
    public async Task BlankLinesBetweenListItems_AddSpace()
    {
        var loose = Runs(Layout("- a\n\n- b"));
        var spaced = Runs(Layout("- a\n\n\n- b"));

        double Gap(TextRun[] runs) => runs.Single(run => run.Text.Trim() == "b").Baseline - runs.Single(run => run.Text.Trim() == "a").Baseline;
        await Assert.That(Math.Round(Gap(spaced), 6)).IsEqualTo(Math.Round(Gap(loose) + LineHeight, 6));
    }

    [Test]
    public async Task PositionedParagraph_IgnoresBlankLines()
    {
        const string Positioned = ":::paragraph left=2.0 top=3.0 width=8.0\nX\n:::";
        var spaced = Runs(Layout("a\n\n\n\n" + Positioned)).Single(run => run.Text.Trim() == "X");
        var plain = Runs(Layout("a\n\n" + Positioned)).Single(run => run.Text.Trim() == "X");

        await Assert.That(Math.Round(spaced.Baseline, 6)).IsEqualTo(Math.Round(plain.Baseline, 6));
    }

    [Test]
    public async Task EmptyPlaceholderLine_IsLeftOut()
    {
        var runs = Runs(Layout(
            "{{ street }}\n{{ street2 }}\n{{ city }}",
            json: """{"street":"Main Street 1","street2":"","city":"2000 Antwerp"}"""));

        await Assert.That(runs.Select(run => run.Text.Trim())).IsEquivalentTo(["Main Street 1", "2000 Antwerp"], CollectionOrdering.Matching);
        await Assert.That(Math.Round(runs[1].Baseline - runs[0].Baseline, 6)).IsEqualTo(Math.Round(LineHeight, 6));
    }

    [Test]
    [Arguments("{{ a }}\n{{ b }}\n{{ c }}", """{"a":"","b":"B","c":""}""", new[] { "B" })]
    [Arguments("{{ a }}\n{{ b }}", """{"a":"","b":""}""", new string[0])]
    [Arguments("A\n{{ b }}\n{{ c }}", """{"b":"","c":""}""", new[] { "A" })]
    [Arguments("{{ a }} {{ b }}\nC", """{"a":"","b":" "}""", new[] { "C" })]
    [Arguments("Ref: {{ a }}\nC", """{"a":""}""", new[] { "Ref:", "C" })]
    public async Task OnlyLinesOfPlaceholdersThatBindEmpty_AreLeftOut(string body, string json, string[] expected)
    {
        await Assert.That(Runs(Layout(body, json: json)).Select(run => run.Text.Trim())).IsEquivalentTo(expected, CollectionOrdering.Matching);
    }

    [Test]
    public async Task TrailingEmptyPlaceholderLines_LeaveNoGap()
    {
        var trailing = Runs(Layout("A\n{{ b }}\n{{ c }}\n\nNext", json: """{"b":"","c":""}"""));
        var plain = Runs(Layout("A\n\nNext"));

        await Assert.That(Math.Round(trailing[1].Baseline, 6)).IsEqualTo(Math.Round(plain[1].Baseline, 6));
    }

    [Test]
    public async Task HeadingBeforeBlankLineSpace_MovesToTheNextPageWithItsBlock()
    {
        // 49 paragraphs leave room for the heading, but not for the heading, ten lines of space and the paragraph.
        var lines = string.Join("\n\n", Enumerable.Range(1, 49).Select(i => $"p{i}"));
        var document = Layout(lines + "\n\n## H\n" + string.Concat(Enumerable.Repeat("\n", 11)) + "text");

        var heading = Runs(document).Single(run => run.Text.Trim() == "H");
        var text = Runs(document).Single(run => run.Text.Trim() == "text");
        await Assert.That(document.Pages[^1].Items).Contains(item => item == heading);
        await Assert.That(document.Pages[^1].Items).Contains(item => item == text);
    }

    [Test]
    public async Task EmptyPlaceholderLine_StaysWithBreaksFalse()
    {
        var runs = Runs(Layout("A\\\n{{ b }}\\\nC", json: """{"b":""}""", frontMatter: CommonMark));

        await Assert.That(Math.Round(runs[1].Baseline - runs[0].Baseline, 6)).IsEqualTo(Math.Round(2 * LineHeight, 6));
    }

    [Test]
    public async Task JustifiedParagraph_LeavesTheLineBeforeANewlineUnstretched()
    {
        var long1 = string.Join(' ', Enumerable.Repeat("word", 25));
        var document = Layout($"{long1}\nshort line", frontMatter: "styles:\n  paragraph:\n    alignment: justify\n");

        // The 25 words wrap to two lines: the first is stretched to the right margin, the second ends at the newline.
        var right = (21.0 - LayoutEngine.DefaultMarginCm) * LayoutEngine.Cm;
        var lines = Runs(document).GroupBy(run => run.Baseline).OrderBy(line => line.Key).Select(line => line.Max(run => run.X + run.Width)).ToArray();
        await Assert.That(lines.Length).IsEqualTo(3);
        await Assert.That(Math.Round(lines[0], 6)).IsEqualTo(Math.Round(right, 6));
        await Assert.That(lines[1] < right - (5 * FontSize)).IsTrue().Because($"the line before the newline ends at {lines[1]}, the margin is at {right}");
    }

    [Test]
    public async Task UnknownSetting_FailsNamingTheKeyAndLine()
    {
        var exception = Assert.ThrowsExactly<DocumentTemplateException>(() => Bind("a", frontMatter: "markdown:\n  breaks: sometimes\n"));

        await Assert.That(exception.Message).Contains("markdown.breaks", StringComparison.Ordinal);
        await Assert.That(exception.Message).Contains("line 4", StringComparison.Ordinal);
    }

    [Test]
    public async Task UnknownMarkdownKey_Fails()
    {
        var exception = Assert.ThrowsExactly<DocumentTemplateException>(() => Bind("a", frontMatter: "markdown:\n  softBreaks: true\n"));

        await Assert.That(exception.Message).Contains("markdown.softBreaks", StringComparison.Ordinal);
    }

    private static DocumentTemplateSpec Bind(string body, string json = "{}", string frontMatter = "") =>
        new MarkdownTemplateDocumentCompiler($"---\ndocumentTitle: T\n{frontMatter}---\n{body}", "t.md")
            .Bind(JsonDocument.Parse(json).RootElement, new RecordReference(0, null), CultureInfo.InvariantCulture)
            .Spec;

    private static LaidOutDocument Layout(string body, string json = "{}", string frontMatter = "") =>
        LayoutEngine.Layout(Bind(body, json, frontMatter), new FixedResources(), TestContext.Current!.Execution.CancellationToken);

    // Body text only: the page number band is gray.
    private static TextRun[] Runs(LaidOutPage page) =>
        page.Items.OfType<TextRun>().Where(run => run.Color != RgbColor.Gray).ToArray();

    private static TextRun[] Runs(LaidOutDocument document) => document.Pages.SelectMany(Runs).ToArray();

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
