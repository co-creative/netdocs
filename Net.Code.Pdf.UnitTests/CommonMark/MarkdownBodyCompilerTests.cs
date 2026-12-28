using Net.Code.Pdf.Templating;
using Net.Code.Pdf.Templating.Markdown;
using Net.Code.Pdf.Templating.Services;

namespace Net.Code.Pdf.UnitTests.CommonMark;

/// <summary>
/// The compiler from the CommonMark tree to template nodes (specs/markdown-templates/spec.md): styled spans,
/// placeholders kept apart from literal text, directives where Markdown has none, and errors with the template line.
/// </summary>
public sealed class MarkdownBodyCompilerTests
{
    // The body starts at template line 10 (after a front matter), so every line in an error is offset by 9.
    private const int FirstLine = 10;

    [Test]
    public async Task Emphasis_GivesStyledSpans()
    {
        var spans = Paragraph("Pay *before* the **due date**");

        await Assert.That(spans.Select(span => (span.Text, span.Style))).IsEquivalentTo(new (string Text, TemplateSpanStyle Style)[] { ("Pay ", TemplateSpanStyle.None), ("before", TemplateSpanStyle.Italic), (" the ", TemplateSpanStyle.None), ("due date", TemplateSpanStyle.Bold) }, CollectionOrdering.Matching);
        foreach (var span in spans)
        {
            await Assert.That(span.Kind).IsEqualTo(TemplateSpanKind.Text);
        }
    }

    [Test]
    [Arguments("5 \\* 3", "5 * 3")]
    [Arguments("a * b", "a * b")]
    public async Task LiteralAsterisk_StaysRegularText(string markdown, string text)
    {
        var span = await Assert.That(Paragraph(markdown)).HasSingleItem();

        await Assert.That(span.Text).IsEqualTo(text);
        await Assert.That(span.Style).IsEqualTo(TemplateSpanStyle.None);
    }

    [Test]
    public async Task NestedEmphasisAndCode_CombineStyles()
    {
        var spans = Paragraph("***both*** and `code`");

        await Assert.That(spans[0].Style).IsEqualTo(TemplateSpanStyle.Bold | TemplateSpanStyle.Italic);
        await Assert.That((spans[^1].Text, spans[^1].Style)).IsEqualTo(("code", TemplateSpanStyle.Code));
    }

    [Test]
    public async Task BoldPlaceholder_IsAPlaceholderSpan()
    {
        var span = await Assert.That(Paragraph("**{{ name }}**")).HasSingleItem();

        await Assert.That((span.Kind, span.Text, span.Style)).IsEqualTo((TemplateSpanKind.Placeholder, "{{ name }}", TemplateSpanStyle.Bold));
    }

    [Test]
    public async Task PlaceholderInsideAWord_IsBold()
    {
        var spans = Paragraph("a**{{ x }}**b");

        await Assert.That(spans.Select(span => (span.Kind, span.Text, span.Style))).IsEquivalentTo(new (TemplateSpanKind Kind, string Text, TemplateSpanStyle Style)[] { (TemplateSpanKind.Text, "a", TemplateSpanStyle.None), (TemplateSpanKind.Placeholder, "{{ x }}", TemplateSpanStyle.Bold), (TemplateSpanKind.Text, "b", TemplateSpanStyle.None) }, CollectionOrdering.Matching);
    }

    [Test]
    [Arguments("\\{\\{ x \\}\\}")]
    [Arguments("&#123;&#123; x &#125;&#125;")]
    [Arguments("\\{{ x \\}}")]
    public async Task BracesFromMarkdownOrEscapes_AreLiteralText(string markdown)
    {
        var span = await Assert.That(Paragraph(markdown)).HasSingleItem();

        await Assert.That((span.Kind, span.Text)).IsEqualTo((TemplateSpanKind.Text, "{{ x }}"));
    }

    [Test]
    public async Task EscapedBackslashBeforeBraces_IsOneLiteralBackslash()
    {
        var spans = Paragraph("C:\\out\\\\{{ file }} and \\\\\\{{ lit \\}}");

        await Assert.That(spans.Select(span => (span.Kind, span.Text))).IsEquivalentTo(new (TemplateSpanKind Kind, string Text)[] { (TemplateSpanKind.Text, @"C:\out\"), (TemplateSpanKind.Placeholder, "{{ file }}"), (TemplateSpanKind.Text, @" and \{{ lit }}") }, CollectionOrdering.Matching);
    }

    [Test]
    public async Task PlaceholderInACodeSpan_IsAPlaceholderInTheCodeStyle()
    {
        var span = await Assert.That(Paragraph("`{{ code }}`")).HasSingleItem();

        await Assert.That((span.Kind, span.Style)).IsEqualTo((TemplateSpanKind.Placeholder, TemplateSpanStyle.Code));
    }

    [Test]
    public async Task HardAndSoftBreaks_AreLineBreaksByDefault()
    {
        var spans = Paragraph("one\\\ntwo\nthree");

        await Assert.That(spans.Select(span => (span.Kind, span.Text))).IsEquivalentTo(new (TemplateSpanKind Kind, string Text)[] { (TemplateSpanKind.Text, "one"), (TemplateSpanKind.LineBreak, ""), (TemplateSpanKind.Text, "two"),
             (TemplateSpanKind.LineBreak, ""), (TemplateSpanKind.Text, "three") }, CollectionOrdering.Matching);
        await Assert.That(spans[^1].LineNumber).IsEqualTo(FirstLine + 2);
    }

    [Test]
    public async Task SoftBreak_IsASpace_WithBreaksFalse()
    {
        var spans = Compile("one\\\ntwo\nthree", CommonMark).OfType<MarkdownParagraphNode>().First().Spans;

        await Assert.That(spans.Select(span => (span.Kind, span.Text))).IsEquivalentTo(new (TemplateSpanKind Kind, string Text)[] { (TemplateSpanKind.Text, "one"), (TemplateSpanKind.LineBreak, ""), (TemplateSpanKind.Text, "two three") }, CollectionOrdering.Matching);
        await Assert.That(spans[^1].LineNumber).IsEqualTo(FirstLine + 1);
    }

    [Test]
    public async Task SoftBreaks_InHeadingsQuotesAndItems_AreLineBreaks()
    {
        var nodes = Compile("Total\ndue\n===\n\n> a\n> b\n\n- c\n  d");

        await Assert.That((await Assert.That(nodes[0]).IsTypeOf<MarkdownHeadingNode>())!.Spans).Contains(span => span.Kind == TemplateSpanKind.LineBreak);
        var quoted = (await Assert.That(await Assert.That((await Assert.That(nodes[1]).IsTypeOf<MarkdownQuoteNode>())!.Children).HasSingleItem()).IsTypeOf<MarkdownParagraphNode>())!;
        await Assert.That(quoted.Spans).Contains(span => span.Kind == TemplateSpanKind.LineBreak);
        var item = await Assert.That((await Assert.That(nodes[2]).IsTypeOf<MarkdownListNode>())!.Items).HasSingleItem();
        await Assert.That((await Assert.That(await Assert.That(item.Children).HasSingleItem()).IsTypeOf<MarkdownParagraphNode>())!.Spans).Contains(span => span.Kind == TemplateSpanKind.LineBreak);
    }

    [Test]
    [Arguments("a\n\nb", 0)]
    [Arguments("a\n\n\nb", 1)]
    [Arguments("a\n\n\n\nb", 2)]
    [Arguments("a\n   \n \n\nb", 2)]
    [Arguments("a\n\n[x]: https://example.com\n\nb", 0)]
    [Arguments("a\n\n\n[x]: https://example.com\n\nb", 1)]
    [Arguments("```\ncode\n```\n\n\nb", 1)]
    [Arguments(":::spacer\n:::\n\n\n\nb", 2)]
    public async Task ExtraLinesBefore_CountTheLongestRunOfBlankLines(string markdown, int expected)
    {
        var nodes = Compile(markdown);

        await Assert.That(nodes[0].ExtraLinesBefore).IsEqualTo(0);
        await Assert.That(nodes[^1].ExtraLinesBefore).IsEqualTo(expected);
    }

    [Test]
    public async Task ExtraLinesBefore_InsideQuotesListsAndIf()
    {
        var nodes = Compile("> a\n>\n>\n> b\n\n- c\n\n\n- d\n\n:::if condition=\"x\"\ne\n\n\n\nf\n:::");

        await Assert.That((await Assert.That(nodes[0]).IsTypeOf<MarkdownQuoteNode>())!.Children[1].ExtraLinesBefore).IsEqualTo(1);
        await Assert.That((await Assert.That(nodes[1]).IsTypeOf<MarkdownListNode>())!.Items[1].ExtraLinesBefore).IsEqualTo(1);
        await Assert.That((await Assert.That(nodes[2]).IsTypeOf<MarkdownIfNode>())!.Children[1].ExtraLinesBefore).IsEqualTo(2);
    }

    [Test]
    public async Task ExtraLinesBefore_AreZero_WithBlankLinesCollapse()
    {
        var nodes = Compile("a\n\n\n\nb", CommonMark);

        await Assert.That(nodes[1].ExtraLinesBefore).IsEqualTo(0);
    }

    [Test]
    public async Task Heading_GivesSpansAndLevel()
    {
        var nodes = Compile("text\n\n## Total *due*");
        var heading = (await Assert.That(nodes[1]).IsTypeOf<MarkdownHeadingNode>())!;

        await Assert.That((heading.Level, heading.LineNumber)).IsEqualTo((2, FirstLine + 2));
        await Assert.That(heading.Spans[^1].Style).IsEqualTo(TemplateSpanStyle.Italic);
    }

    [Test]
    public async Task PlaceholderAsLinkDestination_IsCheckedAfterBinding()
    {
        var span = await Assert.That(Paragraph("[Pay online]({{ paymentUrl }})")).HasSingleItem();

        Assert.NotNull(span.Link);
        await Assert.That(span.Link.SchemeFromData).IsTrue();
        await Assert.That(span.Link.Destination).IsEquivalentTo(new (bool IsPlaceholder, string Text)[] { (true, "{{ paymentUrl }}") }, CollectionOrdering.Matching);
    }

    [Test]
    [Arguments("[site](https://example.com)")]
    [Arguments("[site](HTTP://example.com/{{ id }})")]
    [Arguments("<https://example.com>")]
    [Arguments("<info@example.com>")]
    [Arguments("[mail](mailto:info@example.com)")]
    [Arguments("[site][ref]\n\n[ref]: https://example.com")]
    public async Task SupportedLinks_Compile(string markdown)
    {
        var span = Paragraph(markdown).First(span => span.Link is not null);

        await Assert.That(span.Link!.SchemeFromData).IsFalse();
    }

    [Test]
    [Arguments("[run](javascript:alert(1))")]
    [Arguments("[doc](../terms.pdf)")]
    [Arguments("[ftp](ftp://example.com)")]
    [Arguments("[empty]()")]
    [Arguments("[see][ref]\n\n[ref]: ftp://example.com")]
    public async Task UnsupportedLinks_FailWithTheLine(string markdown)
    {
        var exception = CompileFails("intro\n\n" + markdown);

        await Assert.That(exception.Message).Contains("only http, https and mailto links and links to a heading ('#id') are supported");
        await Assert.That(exception.Line).IsEqualTo(FirstLine + 2);
    }

    [Test]
    [Arguments("Line<br>break")]
    [Arguments("Line<br/>break")]
    [Arguments("Line<BR />break")]
    public async Task BreakTag_IsALineBreak(string markdown)
    {
        var spans = Paragraph(markdown);

        await Assert.That(spans.Select(span => (span.Kind, span.Text))).IsEquivalentTo(new (TemplateSpanKind Kind, string Text)[] { (TemplateSpanKind.Text, "Line"), (TemplateSpanKind.LineBreak, ""), (TemplateSpanKind.Text, "break") }, CollectionOrdering.Matching);
    }

    [Test]
    [Arguments("<div class=\"note\">\nHello\n</div>", FirstLine)]
    [Arguments("Line<b>bold</b>", FirstLine)]
    [Arguments("first\nLine<br class=x>break", FirstLine + 1)]
    public async Task Html_FailsWithTheLine(string markdown, int line)
    {
        var exception = CompileFails(markdown);

        await Assert.That(exception.Message).Contains("HTML isn't supported");
        await Assert.That(exception.Line).IsEqualTo(line);
    }

    [Test]
    public async Task MarkdownCharactersInAPlaceholder_AreNotMarkdown()
    {
        var spans = Paragraph("Note: {{ note | default:\"*urgent* <b>\" }}");

        await Assert.That(spans[^1].Kind).IsEqualTo(TemplateSpanKind.Placeholder);
    }

    [Test]
    [Arguments("Signed ![](sig.png) by us")]
    [Arguments("**![logo](logo.png)**")]
    [Arguments("[![logo](logo.png) text](https://example.com)")]
    [Arguments("# ![logo](logo.png)")]
    public async Task ImageInsideText_Fails(string markdown)
    {
        await Assert.That(CompileFails(markdown).Message).Contains("Images must be alone in their paragraph");
    }

    [Test]
    public async Task PipeTables_KeepAlignmentsHeaderAndInlineCells()
    {
        var table = (await Assert.That(await Assert.That(Compile(
            "| Item | Amount |\n|------|-------:|\n| **a \\| b** | {{ amount | currency:EUR }} |\n| `c` | 2 |")).HasSingleItem()).IsTypeOf<MarkdownTableNode>())!;

        await Assert.That(table.LineNumber).IsEqualTo(FirstLine);
        await Assert.That(table.Columns.Select(column => column.Align)).IsEquivalentTo(new string?[] { null, "Right" }, CollectionOrdering.Matching);
        await Assert.That((await Assert.That(table.Columns[0].Header).HasSingleItem()).Text).IsEqualTo("Item");
        await Assert.That(table.Rows.Select(row => row.LineNumber)).IsEquivalentTo([FirstLine + 2, FirstLine + 3], CollectionOrdering.Matching);

        var bold = await Assert.That(table.Rows[0].Cells[0]).HasSingleItem();
        await Assert.That((bold.Text, bold.Style)).IsEqualTo(("a | b", TemplateSpanStyle.Bold));
        await Assert.That((await Assert.That(table.Rows[0].Cells[1]).HasSingleItem()).Kind).IsEqualTo(TemplateSpanKind.Placeholder);
        await Assert.That((await Assert.That(table.Rows[1].Cells[0]).HasSingleItem()).Style).IsEqualTo(TemplateSpanStyle.Code);
    }

    [Test]
    public async Task Lists_KeepTheirKindStartTightnessAndLevel()
    {
        var list = (await Assert.That(await Assert.That(Compile("3) a\n4) b\n   - c")).HasSingleItem()).IsTypeOf<MarkdownListNode>())!;

        await Assert.That(list.Ordered).IsTrue();
        await Assert.That(list.Start).IsEqualTo(3);
        await Assert.That(list.Delimiter).IsEqualTo(')');
        await Assert.That(list.Tight).IsTrue();
        await Assert.That(list.Level).IsEqualTo(1);
        await Assert.That(list.Items.Count).IsEqualTo(2);
        var nested = (await Assert.That(list.Items[1].Children[1]).IsTypeOf<MarkdownListNode>())!;
        await Assert.That(nested.Ordered).IsFalse();
        await Assert.That(nested.Level).IsEqualTo(2);
        await Assert.That((await Assert.That(await Assert.That(Compile("- a\n\n- b")).HasSingleItem()).IsTypeOf<MarkdownListNode>())!.Tight).IsFalse();
    }

    [Test]
    public async Task BlockQuote_HoldsItsBlocks()
    {
        var quote = (await Assert.That(await Assert.That(Compile("> # Title\n> text\n>> inner")).HasSingleItem()).IsTypeOf<MarkdownQuoteNode>())!;

        await Assert.That(quote.Children[0]).IsTypeOf<MarkdownHeadingNode>();
        await Assert.That(quote.Children[1]).IsTypeOf<MarkdownParagraphNode>();
        await Assert.That(quote.Children[2]).IsTypeOf<MarkdownQuoteNode>();
    }

    [Test]
    [Arguments(">")]
    [Arguments("- ")]
    public async Task DeeplyNestedContainers_FailWithTheNestingLimit_WithoutExhaustingTheStack(string marker)
    {
        var body = string.Concat(Enumerable.Repeat(marker, 100_000)) + "text";

        await Assert.That(CompileFails(body).Message).Contains("nested more than");
    }

    [Test]
    [Arguments("```js\nlet a = {{ x }};\n\n```", "let a = |{{ x }}|;\n")]
    [Arguments("    indented\n      more", "indented\n  more")]
    public async Task CodeBlock_KeepsItsTextAndPlaceholders_WithoutTheFinalLineBreak(string markdown, string expected)
    {
        var code = (await Assert.That(await Assert.That(Compile(markdown)).HasSingleItem()).IsTypeOf<MarkdownCodeNode>())!;

        foreach (var span in code.Spans)
        {
            await Assert.That(span.Style).IsEqualTo(TemplateSpanStyle.Code);
        }
        await Assert.That(string.Join('|', code.Spans.Select(span => span.Text))).IsEqualTo(expected);
    }

    [Test]
    [Arguments("---")]
    [Arguments("***")]
    [Arguments(" _ _ _")]
    public async Task ThematicBreak_IsADivider(string markdown)
    {
        await Assert.That(await Assert.That(Compile(markdown)).HasSingleItem()).IsTypeOf<MarkdownThematicBreakNode>();
    }

    [Test]
    [Arguments("![Logo](../assets/logo.png)", "../assets/logo.png")]
    [Arguments("![]({{ logo }})", "{{ logo }}")]
    [Arguments("![Logo](<my logo.png> \"title\")", "my logo.png")]
    public async Task ImageAloneInItsParagraph_IsAFlowImage(string markdown, string path)
    {
        await Assert.That((await Assert.That(await Assert.That(Compile(markdown)).HasSingleItem()).IsTypeOf<MarkdownImageNode>())!.Path).IsEqualTo(path);
    }

    [Test]
    public async Task SetextHeading_IsAHeading()
    {
        var heading = (await Assert.That(await Assert.That(Compile("Title\n---")).HasSingleItem()).IsTypeOf<MarkdownHeadingNode>())!;

        await Assert.That(heading.Level).IsEqualTo(2);
    }

    [Test]
    public async Task EveryBlockKind_IsCompiledOrRejected()
    {
        var samples = new Dictionary<MdKind, string>
        {
            [MdKind.Paragraph] = "text",
            [MdKind.Heading] = "# title",
            [MdKind.Directive] = ":::spacer height=1\n:::",
            [MdKind.DirectiveBlock] = ":::if condition=x\ntext\n:::",
            [MdKind.BlockQuote] = "> quote",
            [MdKind.List] = "- item",
            [MdKind.ThematicBreak] = "***",
            [MdKind.CodeBlock] = "~~~\ncode\n~~~",
            [MdKind.HtmlBlock] = "<div>html</div>",
            [MdKind.Table] = "| a |\n|---|",
        };

        var blockKinds = Enum.GetValues<MdKind>()
            .Where(kind => new MdNode(kind, 1).IsBlock && kind is not (MdKind.Document or MdKind.Item or MdKind.TableRow or MdKind.TableCell));
        foreach (var kind in blockKinds)
        {
            await Assert.That(samples.TryGetValue(kind, out var markdown)).IsTrue().Because($"No sample for {kind}.");
            await Assert.That(MdBlockParser.Parse(markdown!).FirstChild!.Kind).IsEqualTo(kind);
            try
            {
                await Assert.That(MarkdownBodyCompiler.Compile(markdown!, FirstLine, "t.md")).IsNotEmpty();
            }
            catch (DocumentTemplateException ex)
            {
                await Assert.That(ex.Line).IsEqualTo(FirstLine);
            }
        }
    }

    [Test]
    public async Task DirectiveInterruptsAParagraph()
    {
        var nodes = Compile("Some text\n:::spacer height=1\n:::\nmore");

        await Assert.That(nodes.Select(node => node.GetType())).IsEquivalentTo([typeof(MarkdownParagraphNode), typeof(MarkdownDirectiveNode), typeof(MarkdownParagraphNode)], CollectionOrdering.Matching);
        var spacer = (MarkdownDirectiveNode)nodes[1];
        await Assert.That((spacer.Name, spacer.Attributes["height"], spacer.LineNumber)).IsEqualTo(("spacer", "1", FirstLine + 1));
    }

    [Test]
    public async Task DirectiveBody_IsKeptAsRawLines()
    {
        var directive = (await Assert.That(await Assert.That(Compile(":::paragraph align=right\n  **{{ name }}** \\{{ x \\}}\n- not a list\n:::")).HasSingleItem()).IsTypeOf<MarkdownDirectiveNode>())!;

        await Assert.That(directive.Body).IsEqualTo("  **{{ name }}** \\{{ x \\}}\n- not a list");
        await Assert.That(directive.Attributes["align"]).IsEqualTo("right");
    }

    [Test]
    public async Task DirectiveAttributes_KeepPlaceholders()
    {
        var directive = (await Assert.That(await Assert.That(Compile(":::image path=\"{{ logo }}\" width=3\n:::")).HasSingleItem()).IsTypeOf<MarkdownDirectiveNode>())!;

        await Assert.That(directive.Attributes["path"]).IsEqualTo("{{ logo }}");
    }

    [Test]
    public async Task IfBlock_HoldsMarkdownAndNestedIfs()
    {
        var node = (await Assert.That(await Assert.That(Compile(
            ":::if condition=a\n# Title\n:::if condition=!b\ntext\n:::\nafter\n:::\n")).HasSingleItem()).IsTypeOf<MarkdownIfNode>())!;

        await Assert.That(node.Condition).IsEqualTo("a");
        await Assert.That(node.Children.Select(child => child.GetType())).IsEquivalentTo([typeof(MarkdownHeadingNode), typeof(MarkdownIfNode), typeof(MarkdownParagraphNode)], CollectionOrdering.Matching);
        await Assert.That(node.Children[2].LineNumber).IsEqualTo(FirstLine + 5);
    }

    [Test]
    public async Task ClosingLineInACodeFence_IsCode()
    {
        var document = MdBlockParser.Parse(":::if condition=a\n```\n:::\n```\n:::\n");

        var block = document.FirstChild!;
        await Assert.That((block.Kind, block.Open)).IsEqualTo((MdKind.DirectiveBlock, false));
        await Assert.That((await Assert.That(block.Children).HasSingleItem()).Literal).IsEqualTo(":::\n");
    }

    [Test]
    [Arguments("- item\n  :::paragraph\n  text\n  :::", FirstLine + 1)]
    [Arguments("> :::spacer height=1", FirstLine)]
    [Arguments("> quote\n> :::pageBreak", FirstLine + 1)]
    public async Task DirectiveInAListOrQuote_Fails(string markdown, int line)
    {
        var exception = CompileFails(markdown);

        await Assert.That(exception.Message).Contains("Directives can't be nested in lists or quotes");
        await Assert.That(exception.Line).IsEqualTo(line);
    }

    [Test]
    public async Task DirectiveAfterALazyQuoteLine_IsAtTheTopLevel()
    {
        await Assert.That(MdBlockParser.Parse("> quote\n:::spacer height=1\n:::").LastChild!.Kind).IsEqualTo(MdKind.Directive);
    }

    [Test]
    [Arguments("text\n:::", FirstLine + 1, "Unexpected directive closing line")]
    [Arguments("intro\n:::paragraph\ntext", FirstLine + 1, "Directive 'paragraph' is missing a closing ':::' line")]
    [Arguments(":::if condition=a\ntext", FirstLine, "Directive 'if' is missing a closing ':::' line")]
    [Arguments(":::if\ntext\n:::", FirstLine, "requires a non-empty condition")]
    [Arguments(":::unknown\n:::", FirstLine, "Unsupported directive 'unknown'")]
    public async Task MalformedDirectives_FailWithTheLine(string markdown, int line, string message)
    {
        var exception = CompileFails(markdown);

        await Assert.That(exception.Message).Contains(message);
        await Assert.That(exception.Line).IsEqualTo(line);
    }

    [Test]
    public async Task PlaceholderOverTwoLines_KeepsLaterLineNumbers()
    {
        var nodes = Compile("a {{\n x }} b\n\n# Next");

        await Assert.That(nodes[1].LineNumber).IsEqualTo(FirstLine + 3);
        await Assert.That(((MarkdownParagraphNode)nodes[0]).Spans[1].Kind).IsEqualTo(TemplateSpanKind.Placeholder);
    }

    [Test]
    public async Task ReservedCharacter_Fails()
    {
        var exception = CompileFails("ok\n\uE000");

        await Assert.That(exception.Message).Contains("is reserved");
        await Assert.That(exception.Line).IsEqualTo(FirstLine + 1);
    }

    private static List<TemplateSpan> Paragraph(string markdown) =>
        Compile(markdown).OfType<MarkdownParagraphNode>().First().Spans.ToList();

    private static readonly MarkdownSettings CommonMark = new(Breaks: false, BlankLines: false);

    private static List<MarkdownTemplateNode> Compile(string markdown, MarkdownSettings? settings = null) =>
        MarkdownBodyCompiler.Compile(markdown, FirstLine, "t.md", settings);

    private static DocumentTemplateException CompileFails(string markdown) =>
        Assert.ThrowsExactly<DocumentTemplateException>(() => MarkdownBodyCompiler.Compile(markdown, FirstLine, "t.md"));
}
