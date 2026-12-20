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

    [Fact]
    public void Emphasis_GivesStyledSpans()
    {
        var spans = Paragraph("Pay *before* the **due date**");

        Assert.Equal(
            [("Pay ", TemplateSpanStyle.None), ("before", TemplateSpanStyle.Italic), (" the ", TemplateSpanStyle.None), ("due date", TemplateSpanStyle.Bold)],
            spans.Select(span => (span.Text, span.Style)));
        Assert.All(spans, span => Assert.Equal(TemplateSpanKind.Text, span.Kind));
    }

    [Theory]
    [InlineData("5 \\* 3", "5 * 3")]
    [InlineData("a * b", "a * b")]
    public void LiteralAsterisk_StaysRegularText(string markdown, string text)
    {
        var span = Assert.Single(Paragraph(markdown));

        Assert.Equal(text, span.Text);
        Assert.Equal(TemplateSpanStyle.None, span.Style);
    }

    [Fact]
    public void NestedEmphasisAndCode_CombineStyles()
    {
        var spans = Paragraph("***both*** and `code`");

        Assert.Equal(TemplateSpanStyle.Bold | TemplateSpanStyle.Italic, spans[0].Style);
        Assert.Equal(("code", TemplateSpanStyle.Code), (spans[^1].Text, spans[^1].Style));
    }

    [Fact]
    public void BoldPlaceholder_IsAPlaceholderSpan()
    {
        var span = Assert.Single(Paragraph("**{{ name }}**"));

        Assert.Equal((TemplateSpanKind.Placeholder, "{{ name }}", TemplateSpanStyle.Bold), (span.Kind, span.Text, span.Style));
    }

    [Fact]
    public void PlaceholderInsideAWord_IsBold()
    {
        var spans = Paragraph("a**{{ x }}**b");

        Assert.Equal(
            [(TemplateSpanKind.Text, "a", TemplateSpanStyle.None), (TemplateSpanKind.Placeholder, "{{ x }}", TemplateSpanStyle.Bold), (TemplateSpanKind.Text, "b", TemplateSpanStyle.None)],
            spans.Select(span => (span.Kind, span.Text, span.Style)));
    }

    [Theory]
    [InlineData("\\{\\{ x \\}\\}")]
    [InlineData("&#123;&#123; x &#125;&#125;")]
    [InlineData("\\{{ x \\}}")]
    public void BracesFromMarkdownOrEscapes_AreLiteralText(string markdown)
    {
        var span = Assert.Single(Paragraph(markdown));

        Assert.Equal((TemplateSpanKind.Text, "{{ x }}"), (span.Kind, span.Text));
    }

    [Fact]
    public void EscapedBackslashBeforeBraces_IsOneLiteralBackslash()
    {
        var spans = Paragraph("C:\\out\\\\{{ file }} and \\\\\\{{ lit \\}}");

        Assert.Equal(
            [(TemplateSpanKind.Text, @"C:\out\"), (TemplateSpanKind.Placeholder, "{{ file }}"), (TemplateSpanKind.Text, @" and \{{ lit }}")],
            spans.Select(span => (span.Kind, span.Text)));
    }

    [Fact]
    public void PlaceholderInACodeSpan_IsAPlaceholderInTheCodeStyle()
    {
        var span = Assert.Single(Paragraph("`{{ code }}`"));

        Assert.Equal((TemplateSpanKind.Placeholder, TemplateSpanStyle.Code), (span.Kind, span.Style));
    }

    [Fact]
    public void HardAndSoftBreaks_AreLineBreaksByDefault()
    {
        var spans = Paragraph("one\\\ntwo\nthree");

        Assert.Equal(
            [(TemplateSpanKind.Text, "one"), (TemplateSpanKind.LineBreak, ""), (TemplateSpanKind.Text, "two"),
             (TemplateSpanKind.LineBreak, ""), (TemplateSpanKind.Text, "three")],
            spans.Select(span => (span.Kind, span.Text)));
        Assert.Equal(FirstLine + 2, spans[^1].LineNumber);
    }

    [Fact]
    public void SoftBreak_IsASpace_WithBreaksFalse()
    {
        var spans = Compile("one\\\ntwo\nthree", CommonMark).OfType<MarkdownParagraphNode>().First().Spans;

        Assert.Equal(
            [(TemplateSpanKind.Text, "one"), (TemplateSpanKind.LineBreak, ""), (TemplateSpanKind.Text, "two three")],
            spans.Select(span => (span.Kind, span.Text)));
        Assert.Equal(FirstLine + 1, spans[^1].LineNumber);
    }

    [Fact]
    public void SoftBreaks_InHeadingsQuotesAndItems_AreLineBreaks()
    {
        var nodes = Compile("Total\ndue\n===\n\n> a\n> b\n\n- c\n  d");

        Assert.Contains(Assert.IsType<MarkdownHeadingNode>(nodes[0]).Spans, span => span.Kind == TemplateSpanKind.LineBreak);
        var quoted = Assert.IsType<MarkdownParagraphNode>(Assert.Single(Assert.IsType<MarkdownQuoteNode>(nodes[1]).Children));
        Assert.Contains(quoted.Spans, span => span.Kind == TemplateSpanKind.LineBreak);
        var item = Assert.Single(Assert.IsType<MarkdownListNode>(nodes[2]).Items);
        Assert.Contains(Assert.IsType<MarkdownParagraphNode>(Assert.Single(item.Children)).Spans, span => span.Kind == TemplateSpanKind.LineBreak);
    }

    [Theory]
    [InlineData("a\n\nb", 0)]
    [InlineData("a\n\n\nb", 1)]
    [InlineData("a\n\n\n\nb", 2)]
    [InlineData("a\n   \n \n\nb", 2)]
    [InlineData("a\n\n[x]: https://example.com\n\nb", 0)]
    [InlineData("a\n\n\n[x]: https://example.com\n\nb", 1)]
    [InlineData("```\ncode\n```\n\n\nb", 1)]
    [InlineData(":::spacer\n:::\n\n\n\nb", 2)]
    public void ExtraLinesBefore_CountTheLongestRunOfBlankLines(string markdown, int expected)
    {
        var nodes = Compile(markdown);

        Assert.Equal(0, nodes[0].ExtraLinesBefore);
        Assert.Equal(expected, nodes[^1].ExtraLinesBefore);
    }

    [Fact]
    public void ExtraLinesBefore_InsideQuotesListsAndIf()
    {
        var nodes = Compile("> a\n>\n>\n> b\n\n- c\n\n\n- d\n\n:::if condition=\"x\"\ne\n\n\n\nf\n:::");

        Assert.Equal(1, Assert.IsType<MarkdownQuoteNode>(nodes[0]).Children[1].ExtraLinesBefore);
        Assert.Equal(1, Assert.IsType<MarkdownListNode>(nodes[1]).Items[1].ExtraLinesBefore);
        Assert.Equal(2, Assert.IsType<MarkdownIfNode>(nodes[2]).Children[1].ExtraLinesBefore);
    }

    [Fact]
    public void ExtraLinesBefore_AreZero_WithBlankLinesCollapse()
    {
        var nodes = Compile("a\n\n\n\nb", CommonMark);

        Assert.Equal(0, nodes[1].ExtraLinesBefore);
    }

    [Fact]
    public void Heading_GivesSpansAndLevel()
    {
        var nodes = Compile("text\n\n## Total *due*");
        var heading = Assert.IsType<MarkdownHeadingNode>(nodes[1]);

        Assert.Equal((2, FirstLine + 2), (heading.Level, heading.LineNumber));
        Assert.Equal(TemplateSpanStyle.Italic, heading.Spans[^1].Style);
    }

    [Fact]
    public void PlaceholderAsLinkDestination_IsCheckedAfterBinding()
    {
        var span = Assert.Single(Paragraph("[Pay online]({{ paymentUrl }})"));

        Assert.NotNull(span.Link);
        Assert.True(span.Link.SchemeFromData);
        Assert.Equal([(true, "{{ paymentUrl }}")], span.Link.Destination);
    }

    [Theory]
    [InlineData("[site](https://example.com)")]
    [InlineData("[site](HTTP://example.com/{{ id }})")]
    [InlineData("<https://example.com>")]
    [InlineData("<info@example.com>")]
    [InlineData("[mail](mailto:info@example.com)")]
    [InlineData("[site][ref]\n\n[ref]: https://example.com")]
    public void SupportedLinks_Compile(string markdown)
    {
        var span = Paragraph(markdown).First(span => span.Link is not null);

        Assert.False(span.Link!.SchemeFromData);
    }

    [Theory]
    [InlineData("[see totals](#totals)")]
    [InlineData("[run](javascript:alert(1))")]
    [InlineData("[doc](../terms.pdf)")]
    [InlineData("[ftp](ftp://example.com)")]
    [InlineData("[empty]()")]
    [InlineData("[see][ref]\n\n[ref]: #totals")]
    public void UnsupportedLinks_FailWithTheLine(string markdown)
    {
        var exception = CompileFails("intro\n\n" + markdown);

        Assert.Contains("only http, https and mailto links are supported", exception.Message);
        Assert.Equal(FirstLine + 2, exception.Line);
    }

    [Theory]
    [InlineData("Line<br>break")]
    [InlineData("Line<br/>break")]
    [InlineData("Line<BR />break")]
    public void BreakTag_IsALineBreak(string markdown)
    {
        var spans = Paragraph(markdown);

        Assert.Equal(
            [(TemplateSpanKind.Text, "Line"), (TemplateSpanKind.LineBreak, ""), (TemplateSpanKind.Text, "break")],
            spans.Select(span => (span.Kind, span.Text)));
    }

    [Theory]
    [InlineData("<div class=\"note\">\nHello\n</div>", FirstLine)]
    [InlineData("Line<b>bold</b>", FirstLine)]
    [InlineData("first\nLine<br class=x>break", FirstLine + 1)]
    public void Html_FailsWithTheLine(string markdown, int line)
    {
        var exception = CompileFails(markdown);

        Assert.Contains("HTML isn't supported", exception.Message);
        Assert.Equal(line, exception.Line);
    }

    [Fact]
    public void MarkdownCharactersInAPlaceholder_AreNotMarkdown()
    {
        var spans = Paragraph("Note: {{ note | default:\"*urgent* <b>\" }}");

        Assert.Equal(TemplateSpanKind.Placeholder, spans[^1].Kind);
    }

    [Theory]
    [InlineData("Signed ![](sig.png) by us")]
    [InlineData("**![logo](logo.png)**")]
    [InlineData("[![logo](logo.png)](https://example.com)")]
    [InlineData("# ![logo](logo.png)")]
    public void ImageInsideText_Fails(string markdown)
    {
        Assert.Contains("Images must be alone in their paragraph", CompileFails(markdown).Message);
    }

    [Fact]
    public void PipeTables_KeepAlignmentsHeaderAndInlineCells()
    {
        var table = Assert.IsType<MarkdownTableNode>(Assert.Single(Compile(
            "| Item | Amount |\n|------|-------:|\n| **a \\| b** | {{ amount | currency:EUR }} |\n| `c` | 2 |")));

        Assert.Equal(FirstLine, table.LineNumber);
        Assert.Equal([null, "Right"], table.Columns.Select(column => column.Align));
        Assert.Equal("Item", Assert.Single(table.Columns[0].Header).Text);
        Assert.Equal([FirstLine + 2, FirstLine + 3], table.Rows.Select(row => row.LineNumber));

        var bold = Assert.Single(table.Rows[0].Cells[0]);
        Assert.Equal(("a | b", TemplateSpanStyle.Bold), (bold.Text, bold.Style));
        Assert.Equal(TemplateSpanKind.Placeholder, Assert.Single(table.Rows[0].Cells[1]).Kind);
        Assert.Equal(TemplateSpanStyle.Code, Assert.Single(table.Rows[1].Cells[0]).Style);
    }

    [Fact]
    public void Lists_KeepTheirKindStartTightnessAndLevel()
    {
        var list = Assert.IsType<MarkdownListNode>(Assert.Single(Compile("3) a\n4) b\n   - c")));

        Assert.True(list.Ordered);
        Assert.Equal(3, list.Start);
        Assert.Equal(')', list.Delimiter);
        Assert.True(list.Tight);
        Assert.Equal(1, list.Level);
        Assert.Equal(2, list.Items.Count);
        var nested = Assert.IsType<MarkdownListNode>(list.Items[1].Children[1]);
        Assert.False(nested.Ordered);
        Assert.Equal(2, nested.Level);
        Assert.False(Assert.IsType<MarkdownListNode>(Assert.Single(Compile("- a\n\n- b"))).Tight);
    }

    [Fact]
    public void BlockQuote_HoldsItsBlocks()
    {
        var quote = Assert.IsType<MarkdownQuoteNode>(Assert.Single(Compile("> # Title\n> text\n>> inner")));

        Assert.IsType<MarkdownHeadingNode>(quote.Children[0]);
        Assert.IsType<MarkdownParagraphNode>(quote.Children[1]);
        Assert.IsType<MarkdownQuoteNode>(quote.Children[2]);
    }

    [Theory]
    [InlineData(">")]
    [InlineData("- ")]
    public void DeeplyNestedContainers_FailWithTheNestingLimit_WithoutExhaustingTheStack(string marker)
    {
        var body = string.Concat(Enumerable.Repeat(marker, 100_000)) + "text";

        Assert.Contains("nested more than", CompileFails(body).Message);
    }

    [Theory]
    [InlineData("```js\nlet a = {{ x }};\n\n```", "let a = |{{ x }}|;\n")]
    [InlineData("    indented\n      more", "indented\n  more")]
    public void CodeBlock_KeepsItsTextAndPlaceholders_WithoutTheFinalLineBreak(string markdown, string expected)
    {
        var code = Assert.IsType<MarkdownCodeNode>(Assert.Single(Compile(markdown)));

        Assert.All(code.Spans, span => Assert.Equal(TemplateSpanStyle.Code, span.Style));
        Assert.Equal(expected, string.Join('|', code.Spans.Select(span => span.Text)));
    }

    [Theory]
    [InlineData("---")]
    [InlineData("***")]
    [InlineData(" _ _ _")]
    public void ThematicBreak_IsADivider(string markdown)
    {
        Assert.IsType<MarkdownThematicBreakNode>(Assert.Single(Compile(markdown)));
    }

    [Theory]
    [InlineData("![Logo](../assets/logo.png)", "../assets/logo.png")]
    [InlineData("![]({{ logo }})", "{{ logo }}")]
    [InlineData("![Logo](<my logo.png> \"title\")", "my logo.png")]
    public void ImageAloneInItsParagraph_IsAFlowImage(string markdown, string path)
    {
        Assert.Equal(path, Assert.IsType<MarkdownImageNode>(Assert.Single(Compile(markdown))).Path);
    }

    [Fact]
    public void SetextHeading_IsAHeading()
    {
        var heading = Assert.IsType<MarkdownHeadingNode>(Assert.Single(Compile("Title\n---")));

        Assert.Equal(2, heading.Level);
    }

    [Fact]
    public void EveryBlockKind_IsCompiledOrRejected()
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
            [MdKind.HtmlBlock] = "<!-- comment -->",
            [MdKind.Table] = "| a |\n|---|",
        };

        var blockKinds = Enum.GetValues<MdKind>()
            .Where(kind => new MdNode(kind, 1).IsBlock && kind is not (MdKind.Document or MdKind.Item or MdKind.TableRow or MdKind.TableCell));
        foreach (var kind in blockKinds)
        {
            Assert.True(samples.TryGetValue(kind, out var markdown), $"No sample for {kind}.");
            Assert.Equal(kind, MdBlockParser.Parse(markdown).FirstChild!.Kind);
            try
            {
                Assert.NotEmpty(MarkdownBodyCompiler.Compile(markdown, FirstLine, "t.md"));
            }
            catch (DocumentTemplateException ex)
            {
                Assert.Equal(FirstLine, ex.Line);
            }
        }
    }

    [Fact]
    public void DirectiveInterruptsAParagraph()
    {
        var nodes = Compile("Some text\n:::spacer height=1\n:::\nmore");

        Assert.Equal(
            [typeof(MarkdownParagraphNode), typeof(MarkdownDirectiveNode), typeof(MarkdownParagraphNode)],
            nodes.Select(node => node.GetType()));
        var spacer = (MarkdownDirectiveNode)nodes[1];
        Assert.Equal(("spacer", "1", FirstLine + 1), (spacer.Name, spacer.Attributes["height"], spacer.LineNumber));
    }

    [Fact]
    public void DirectiveBody_IsKeptAsRawLines()
    {
        var directive = Assert.IsType<MarkdownDirectiveNode>(
            Assert.Single(Compile(":::paragraph align=right\n  **{{ name }}** \\{{ x \\}}\n- not a list\n:::")));

        Assert.Equal("  **{{ name }}** \\{{ x \\}}\n- not a list", directive.Body);
        Assert.Equal("right", directive.Attributes["align"]);
    }

    [Fact]
    public void DirectiveAttributes_KeepPlaceholders()
    {
        var directive = Assert.IsType<MarkdownDirectiveNode>(Assert.Single(Compile(":::image path=\"{{ logo }}\" width=3\n:::")));

        Assert.Equal("{{ logo }}", directive.Attributes["path"]);
    }

    [Fact]
    public void IfBlock_HoldsMarkdownAndNestedIfs()
    {
        var node = Assert.IsType<MarkdownIfNode>(Assert.Single(Compile(
            ":::if condition=a\n# Title\n:::if condition=!b\ntext\n:::\nafter\n:::\n")));

        Assert.Equal("a", node.Condition);
        Assert.Equal(
            [typeof(MarkdownHeadingNode), typeof(MarkdownIfNode), typeof(MarkdownParagraphNode)],
            node.Children.Select(child => child.GetType()));
        Assert.Equal(FirstLine + 5, node.Children[2].LineNumber);
    }

    [Fact]
    public void ClosingLineInACodeFence_IsCode()
    {
        var document = MdBlockParser.Parse(":::if condition=a\n```\n:::\n```\n:::\n");

        var block = document.FirstChild!;
        Assert.Equal((MdKind.DirectiveBlock, false), (block.Kind, block.Open));
        Assert.Equal(":::\n", Assert.Single(block.Children).Literal);
    }

    [Theory]
    [InlineData("- item\n  :::paragraph\n  text\n  :::", FirstLine + 1)]
    [InlineData("> :::spacer height=1", FirstLine)]
    [InlineData("> quote\n> :::pageBreak", FirstLine + 1)]
    public void DirectiveInAListOrQuote_Fails(string markdown, int line)
    {
        var exception = CompileFails(markdown);

        Assert.Contains("Directives can't be nested in lists or quotes", exception.Message);
        Assert.Equal(line, exception.Line);
    }

    [Fact]
    public void DirectiveAfterALazyQuoteLine_IsAtTheTopLevel()
    {
        Assert.Equal(MdKind.Directive, MdBlockParser.Parse("> quote\n:::spacer height=1\n:::").LastChild!.Kind);
    }

    [Theory]
    [InlineData("text\n:::", FirstLine + 1, "Unexpected directive closing line")]
    [InlineData("intro\n:::paragraph\ntext", FirstLine + 1, "Directive 'paragraph' is missing a closing ':::' line")]
    [InlineData(":::if condition=a\ntext", FirstLine, "Directive 'if' is missing a closing ':::' line")]
    [InlineData(":::if\ntext\n:::", FirstLine, "requires a non-empty condition")]
    [InlineData(":::unknown\n:::", FirstLine, "Unsupported directive 'unknown'")]
    public void MalformedDirectives_FailWithTheLine(string markdown, int line, string message)
    {
        var exception = CompileFails(markdown);

        Assert.Contains(message, exception.Message);
        Assert.Equal(line, exception.Line);
    }

    [Fact]
    public void PlaceholderOverTwoLines_KeepsLaterLineNumbers()
    {
        var nodes = Compile("a {{\n x }} b\n\n# Next");

        Assert.Equal(FirstLine + 3, nodes[1].LineNumber);
        Assert.Equal(TemplateSpanKind.Placeholder, ((MarkdownParagraphNode)nodes[0]).Spans[1].Kind);
    }

    [Fact]
    public void ReservedCharacter_Fails()
    {
        var exception = CompileFails("ok\n\uE000");

        Assert.Contains("is reserved", exception.Message);
        Assert.Equal(FirstLine + 1, exception.Line);
    }

    private static List<TemplateSpan> Paragraph(string markdown) =>
        Compile(markdown).OfType<MarkdownParagraphNode>().First().Spans.ToList();

    private static readonly MarkdownSettings CommonMark = new(Breaks: false, BlankLines: false);

    private static List<MarkdownTemplateNode> Compile(string markdown, MarkdownSettings? settings = null) =>
        MarkdownBodyCompiler.Compile(markdown, FirstLine, "t.md", settings);

    private static DocumentTemplateException CompileFails(string markdown) =>
        Assert.Throws<DocumentTemplateException>(() => MarkdownBodyCompiler.Compile(markdown, FirstLine, "t.md"));
}
