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

    private static async Task<List<(string Text, bool Bold, bool Italic, bool Code, string? Link)>> Spans(string body, string json = "{}") =>
        (await Assert.That(Bind(body, json)).HasSingleItem()).Spans!.Select(span => (span.Text, span.Bold, span.Italic, span.Code, span.Link)).ToList();

    [Test]
    public async Task Emphasis_GivesBoldAndItalicSpans_AndThePlainText()
    {
        var block = await Assert.That(Bind("Pay *before* the **due date**")).HasSingleItem();

        await Assert.That(block.Text).IsEqualTo("Pay before the due date");
        await Assert.That(block.Spans!.Select(span => (span.Text, span.Bold, span.Italic))).IsEquivalentTo(new (string Text, bool Bold, bool Italic)[] { ("Pay ", false, false), ("before", false, true), (" the ", false, false), ("due date", true, false) }, CollectionOrdering.Matching);
    }

    [Test]
    public async Task BoldPlaceholder_ValueIsBold()
    {
        await Assert.That(await Spans("**{{ name }}**", """{ "name": "Robin" }""")).IsEquivalentTo(new (string Text, bool Bold, bool Italic, bool Code, string? Link)[] { ("Robin", true, false, false, null) }, CollectionOrdering.Matching);
    }

    [Test]
    public async Task PlaceholderInsideAWord_ValueIsBoldBetweenTheLetters()
    {
        await Assert.That(await Spans("a**{{ x }}**b", """{ "x": "Z" }""")).IsEquivalentTo(new (string Text, bool Bold, bool Italic, bool Code, string? Link)[] { ("a", false, false, false, null), ("Z", true, false, false, null), ("b", false, false, false, null) }, CollectionOrdering.Matching);
    }

    [Test]
    public async Task MarkdownCharactersInAValue_PrintLiterally()
    {
        await Assert.That(await Spans("Note: {{ note }}", """{ "note": "*urgent* <b>" }""")).IsEquivalentTo(new (string Text, bool Bold, bool Italic, bool Code, string? Link)[] { ("Note: *urgent* <b>", false, false, false, null) }, CollectionOrdering.Matching);
    }

    [Test]
    public async Task CodeSpanAndHardBreak()
    {
        await Assert.That(await Spans("see `ref`\\\nnext")).IsEquivalentTo(new (string Text, bool Bold, bool Italic, bool Code, string? Link)[] { ("see ", false, false, false, null), ("ref", false, false, true, null), ("\nnext", false, false, false, null) }, CollectionOrdering.Matching);
    }

    [Test]
    public async Task PlaceholderLinkDestination_IsBound()
    {
        await Assert.That(await Spans("[Pay online]({{ paymentUrl }})", """{ "paymentUrl": "https://pay.example/123" }""")).IsEquivalentTo(new (string Text, bool Bold, bool Italic, bool Code, string? Link)[] { ("Pay online", false, false, false, "https://pay.example/123") }, CollectionOrdering.Matching);
    }

    [Test]
    public async Task UnsafeLinkFromTheData_FailsNamingRecordLineAndScheme()
    {
        var compiler = Compiler("Intro\n\n[Pay]({{ url }})");

        var error = Assert.ThrowsExactly<DocumentTemplateException>(() => compiler.Bind(
            JsonDocument.Parse("""{ "url": "javascript:alert(1)" }""").RootElement,
            new RecordReference(1, null),
            CultureInfo.InvariantCulture));

        await Assert.That(error.Line).IsEqualTo(6);
        await Assert.That(error.Message).Contains("record 2", StringComparison.Ordinal);
        await Assert.That(error.Message).Contains("'javascript'", StringComparison.Ordinal);
    }

    [Test]
    public async Task EmptyAfterBinding_GivesNoBlock()
    {
        await Assert.That(Bind("**{{ note }}**", """{ "note": "" }""")).IsEmpty();
    }

    [Test]
    [Arguments("Total {{ amount | nosuchfilter }}")]
    [Arguments("[pay](https://x.test/{{ id | nosuchfilter }})")]
    public async Task UnknownFilter_FailsWhenTheTemplateIsParsed(string body)
    {
        var error = Assert.ThrowsExactly<DocumentTemplateException>(() => Compiler(body));

        await Assert.That(error.Line).IsEqualTo(4);
    }

    [Test]
    [Arguments("Bad {{ not a path! }} here")]
    [Arguments("Bad }} here")]
    [Arguments("`{{ x`")]
    public async Task LeftoverBraces_AreMalformedPlaceholders(string body)
    {
        var error = Assert.ThrowsExactly<DocumentTemplateException>(() => Compiler($"Intro\n\n{body}"));

        await Assert.That(error.Message).Contains("Malformed placeholder", StringComparison.Ordinal);
        await Assert.That(error.Line).IsEqualTo(6);
    }

    [Test]
    public async Task Spans_ReachTheLayoutBlock_WithTheBlocksOwnStyleAdded()
    {
        var blocks = LayoutBlockMapper.Map(Bind("# Title *here*\n\n[a **b**](https://x.test)"), 10, new StandardFontMetrics(StandardFont.Helvetica));

        var heading = (await Assert.That(blocks[0]).IsTypeOf<TextBlock>())!;
        await Assert.That(heading.Spans.Select(span => (span.Text, span.Style))).IsEquivalentTo(new (string Text, FontStyle Style)[] { ("Title ", new FontStyle(true, false)), ("here", new FontStyle(true, true)) }, CollectionOrdering.Matching);
        var paragraph = (await Assert.That(blocks[1]).IsTypeOf<TextBlock>())!;
        await Assert.That(paragraph.Spans.Select(span => (span.Text, span.Style, span.Link))).IsEquivalentTo(new (string Text, FontStyle Style, string? Link)[] { ("a ", FontStyle.Regular, "https://x.test"), ("b", new FontStyle(true, false), "https://x.test") }, CollectionOrdering.Matching);
    }
}
