using System.Globalization;
using System.Text.Json;
using Net.Code.Pdf.Templating;
using Net.Code.Pdf.Templating.Models;
using Net.Code.Pdf.Templating.Rendering.Fonts;
using Net.Code.Pdf.Templating.Rendering.Layout;
using Net.Code.Pdf.Templating.Services;

namespace Net.Code.Pdf.UnitTests.CommonMark;

/// <summary>
/// Binding inline Markdown (specs/markdown-templates/spec.md, "Placeholders before Markdown"): a placeholder's value is
/// literal text in its span's style, links are bound and checked, and the spans reach the layout blocks.
/// </summary>
public sealed class InlineBindingTests
{
    private static MarkdownTemplateDocumentCompiler Compiler(string body) =>
        new($"---\ndocumentTitle: T\n---\n{body}", "t.md");

    private static List<DocumentBlockSpec> Bind(string body, string json = "{}") =>
        Compiler(body).Bind(JsonDocument.Parse(json).RootElement, new RecordReference(0, null), CultureInfo.InvariantCulture).Spec.Blocks;

    private static List<(string Text, bool Bold, bool Italic, bool Code, string? Link)> Spans(string body, string json = "{}") =>
        Assert.Single(Bind(body, json)).Spans!.Select(span => (span.Text, span.Bold, span.Italic, span.Code, span.Link)).ToList();

    [Fact]
    public void Emphasis_GivesBoldAndItalicSpans_AndThePlainText()
    {
        var block = Assert.Single(Bind("Pay *before* the **due date**"));

        Assert.Equal("Pay before the due date", block.Text);
        Assert.Equal(
            [("Pay ", false, false), ("before", false, true), (" the ", false, false), ("due date", true, false)],
            block.Spans!.Select(span => (span.Text, span.Bold, span.Italic)));
    }

    [Fact]
    public void BoldPlaceholder_ValueIsBold()
    {
        Assert.Equal([("Robin", true, false, false, null)], Spans("**{{ name }}**", """{ "name": "Robin" }"""));
    }

    [Fact]
    public void PlaceholderInsideAWord_ValueIsBoldBetweenTheLetters()
    {
        Assert.Equal(
            [("a", false, false, false, null), ("Z", true, false, false, null), ("b", false, false, false, null)],
            Spans("a**{{ x }}**b", """{ "x": "Z" }"""));
    }

    [Fact]
    public void MarkdownCharactersInAValue_PrintLiterally()
    {
        Assert.Equal([("Note: *urgent* <b>", false, false, false, null)], Spans("Note: {{ note }}", """{ "note": "*urgent* <b>" }"""));
    }

    [Fact]
    public void CodeSpanAndHardBreak()
    {
        Assert.Equal(
            [("see ", false, false, false, null), ("ref", false, false, true, null), ("\nnext", false, false, false, null)],
            Spans("see `ref`\\\nnext"));
    }

    [Fact]
    public void PlaceholderLinkDestination_IsBound()
    {
        Assert.Equal(
            [("Pay online", false, false, false, "https://pay.example/123")],
            Spans("[Pay online]({{ paymentUrl }})", """{ "paymentUrl": "https://pay.example/123" }"""));
    }

    [Fact]
    public void UnsafeLinkFromTheData_FailsNamingRecordLineAndScheme()
    {
        var compiler = Compiler("Intro\n\n[Pay]({{ url }})");

        var error = Assert.Throws<DocumentTemplateException>(() => compiler.Bind(
            JsonDocument.Parse("""{ "url": "javascript:alert(1)" }""").RootElement,
            new RecordReference(1, null),
            CultureInfo.InvariantCulture));

        Assert.Equal(6, error.Line);
        Assert.Contains("record 2", error.Message, StringComparison.Ordinal);
        Assert.Contains("'javascript'", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void EmptyAfterBinding_GivesNoBlock()
    {
        Assert.Empty(Bind("**{{ note }}**", """{ "note": "" }"""));
    }

    [Theory]
    [InlineData("Total {{ amount | nosuchfilter }}")]
    [InlineData("[pay](https://x.test/{{ id | nosuchfilter }})")]
    public void UnknownFilter_FailsWhenTheTemplateIsParsed(string body)
    {
        var error = Assert.Throws<DocumentTemplateException>(() => Compiler(body));

        Assert.Equal(4, error.Line);
    }

    [Theory]
    [InlineData("Bad {{ not a path! }} here")]
    [InlineData("Bad }} here")]
    [InlineData("`{{ x`")]
    public void LeftoverBraces_AreMalformedPlaceholders(string body)
    {
        var error = Assert.Throws<DocumentTemplateException>(() => Compiler($"Intro\n\n{body}"));

        Assert.Contains("Malformed placeholder", error.Message, StringComparison.Ordinal);
        Assert.Equal(6, error.Line);
    }

    [Fact]
    public void Spans_ReachTheLayoutBlock_WithTheBlocksOwnStyleAdded()
    {
        var blocks = LayoutBlockMapper.Map(Bind("# Title *here*\n\n[a **b**](https://x.test)"), 10, new StandardFontMetrics(StandardFont.Helvetica));

        var heading = Assert.IsType<TextBlock>(blocks[0]);
        Assert.Equal(
            [("Title ", new FontStyle(true, false, Heading: true)), ("here", new FontStyle(true, true, Heading: true))],
            heading.Spans.Select(span => (span.Text, span.Style)));
        var paragraph = Assert.IsType<TextBlock>(blocks[1]);
        Assert.Equal(
            [("a ", FontStyle.Regular, "https://x.test"), ("b", new FontStyle(true, false), "https://x.test")],
            paragraph.Spans.Select(span => (span.Text, span.Style, span.Link)));
    }
}
