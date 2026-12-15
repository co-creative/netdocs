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

    [Fact]
    public void TwoPlaceholdersOnTwoLines_PrintOnTwoLines()
    {
        var runs = Runs(Layout("{{ number }}\n{{ date }}", json: """{"number":"F-1","date":"2026-12-15"}"""));

        Assert.Equal(["F-1", "2026-12-15"], runs.Select(run => run.Text.Trim()));
        Assert.Equal(LineHeight, runs[1].Baseline - runs[0].Baseline, 6);
    }

    [Fact]
    public void BreaksFalse_JoinsTheLinesWithASpace()
    {
        var runs = Runs(Layout("one\ntwo", frontMatter: CommonMark));

        Assert.Equal("one two", Assert.Single(runs).Text.Trim());
    }

    [Theory]
    [InlineData("a\n\nb", 0)]
    [InlineData("a\n\n\nb", 1)]
    [InlineData("a\n\n\n\nb", 2)]
    [InlineData("a\n\n[x]: https://example.com\n\nb", 0)]
    public void BlankLines_AddALineOfSpaceEach_BeyondTheFirst(string body, int extraLines)
    {
        var runs = Runs(Layout(body));

        Assert.Equal(LineHeight + ParagraphGap + (extraLines * LineHeight), runs[1].Baseline - runs[0].Baseline, 6);
    }

    [Fact]
    public void BlankLinesCollapse_KeepsOneGap()
    {
        var runs = Runs(Layout("a\n\n\n\nb", frontMatter: CommonMark));

        Assert.Equal(LineHeight + ParagraphGap, runs[1].Baseline - runs[0].Baseline, 6);
    }

    [Fact]
    public void BlankLinesBeforeTheFirstBlock_AddNothing()
    {
        var runs = Runs(Layout("\n\n\n\na"));

        Assert.Equal(Top + (0.8 * FontSize), Assert.Single(runs).Baseline, 6);
    }

    [Fact]
    public void SpaceThatDoesNotFit_EndsThePage_AndTheBlockStartsAtTheTop()
    {
        // 50 one-line paragraphs fill most of the first page; twenty blank lines of space can't fit below the last one.
        var lines = string.Join("\n\n", Enumerable.Range(1, 50).Select(i => $"p{i}"));
        var document = Layout(lines + "\n\n" + string.Concat(Enumerable.Repeat("\n", 20)) + "next");

        var last = document.Pages[^1];
        var next = Assert.Single(Runs(last), run => run.Text.Trim() == "next");
        Assert.Equal(Top + (0.8 * FontSize), next.Baseline, 6);
    }

    [Fact]
    public void BlankLinesBetweenListItems_AddSpace()
    {
        var loose = Runs(Layout("- a\n\n- b"));
        var spaced = Runs(Layout("- a\n\n\n- b"));

        double Gap(TextRun[] runs) => runs.Single(run => run.Text.Trim() == "b").Baseline - runs.Single(run => run.Text.Trim() == "a").Baseline;
        Assert.Equal(Gap(loose) + LineHeight, Gap(spaced), 6);
    }

    [Fact]
    public void PositionedParagraph_IgnoresBlankLines()
    {
        const string Positioned = ":::paragraph left=2.0 top=3.0 width=8.0\nX\n:::";
        var spaced = Runs(Layout("a\n\n\n\n" + Positioned)).Single(run => run.Text.Trim() == "X");
        var plain = Runs(Layout("a\n\n" + Positioned)).Single(run => run.Text.Trim() == "X");

        Assert.Equal(plain.Baseline, spaced.Baseline, 6);
    }

    [Fact]
    public void EmptyPlaceholderLine_IsLeftOut()
    {
        var runs = Runs(Layout(
            "{{ street }}\n{{ street2 }}\n{{ city }}",
            json: """{"street":"Main Street 1","street2":"","city":"2000 Antwerp"}"""));

        Assert.Equal(["Main Street 1", "2000 Antwerp"], runs.Select(run => run.Text.Trim()));
        Assert.Equal(LineHeight, runs[1].Baseline - runs[0].Baseline, 6);
    }

    [Theory]
    [InlineData("{{ a }}\n{{ b }}\n{{ c }}", """{"a":"","b":"B","c":""}""", new[] { "B" })]
    [InlineData("{{ a }}\n{{ b }}", """{"a":"","b":""}""", new string[0])]
    [InlineData("A\n{{ b }}\n{{ c }}", """{"b":"","c":""}""", new[] { "A" })]
    [InlineData("{{ a }} {{ b }}\nC", """{"a":"","b":" "}""", new[] { "C" })]
    [InlineData("Ref: {{ a }}\nC", """{"a":""}""", new[] { "Ref:", "C" })]
    public void OnlyLinesOfPlaceholdersThatBindEmpty_AreLeftOut(string body, string json, string[] expected)
    {
        Assert.Equal(expected, Runs(Layout(body, json: json)).Select(run => run.Text.Trim()));
    }

    [Fact]
    public void TrailingEmptyPlaceholderLines_LeaveNoGap()
    {
        var trailing = Runs(Layout("A\n{{ b }}\n{{ c }}\n\nNext", json: """{"b":"","c":""}"""));
        var plain = Runs(Layout("A\n\nNext"));

        Assert.Equal(plain[1].Baseline, trailing[1].Baseline, 6);
    }

    [Fact]
    public void HeadingBeforeBlankLineSpace_MovesToTheNextPageWithItsBlock()
    {
        // 49 paragraphs leave room for the heading, but not for the heading, ten lines of space and the paragraph.
        var lines = string.Join("\n\n", Enumerable.Range(1, 49).Select(i => $"p{i}"));
        var document = Layout(lines + "\n\n## H\n" + string.Concat(Enumerable.Repeat("\n", 11)) + "text");

        var heading = Runs(document).Single(run => run.Text.Trim() == "H");
        var text = Runs(document).Single(run => run.Text.Trim() == "text");
        Assert.Contains(document.Pages[^1].Items, item => item == heading);
        Assert.Contains(document.Pages[^1].Items, item => item == text);
    }

    [Fact]
    public void EmptyPlaceholderLine_StaysWithBreaksFalse()
    {
        var runs = Runs(Layout("A\\\n{{ b }}\\\nC", json: """{"b":""}""", frontMatter: CommonMark));

        Assert.Equal(2 * LineHeight, runs[1].Baseline - runs[0].Baseline, 6);
    }

    [Fact]
    public void JustifiedParagraph_LeavesTheLineBeforeANewlineUnstretched()
    {
        var long1 = string.Join(' ', Enumerable.Repeat("word", 25));
        var document = Layout($"{long1}\nshort line", frontMatter: "defaults:\n  paragraph:\n    alignment: justify\n");

        // The 25 words wrap to two lines: the first is stretched to the right margin, the second ends at the newline.
        var right = (21.0 - LayoutEngine.DefaultMarginCm) * LayoutEngine.Cm;
        var lines = Runs(document).GroupBy(run => run.Baseline).OrderBy(line => line.Key).Select(line => line.Max(run => run.X + run.Width)).ToArray();
        Assert.Equal(3, lines.Length);
        Assert.Equal(right, lines[0], 6);
        Assert.True(lines[1] < right - (5 * FontSize), $"the line before the newline ends at {lines[1]}, the margin is at {right}");
    }

    [Fact]
    public void UnknownSetting_FailsNamingTheKeyAndLine()
    {
        var exception = Assert.Throws<DocumentTemplateException>(() => Bind("a", frontMatter: "markdown:\n  breaks: sometimes\n"));

        Assert.Contains("markdown.breaks", exception.Message, StringComparison.Ordinal);
        Assert.Contains("line 4", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void UnknownMarkdownKey_Fails()
    {
        var exception = Assert.Throws<DocumentTemplateException>(() => Bind("a", frontMatter: "markdown:\n  softBreaks: true\n"));

        Assert.Contains("markdown.softBreaks", exception.Message, StringComparison.Ordinal);
    }

    private static DocumentTemplateSpec Bind(string body, string json = "{}", string frontMatter = "") =>
        new MarkdownTemplateDocumentCompiler($"---\ndocumentTitle: T\n{frontMatter}---\n{body}", "t.md")
            .Bind(JsonDocument.Parse(json).RootElement, new RecordReference(0, null), CultureInfo.InvariantCulture)
            .Spec;

    private static LaidOutDocument Layout(string body, string json = "{}", string frontMatter = "") =>
        LayoutEngine.Layout(Bind(body, json, frontMatter), new FixedResources(), TestContext.Current.CancellationToken);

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
