using System.Text;
using System.Text.RegularExpressions;
using Net.Code.Pdf.Templating.Markdown;

namespace Net.Code.Pdf.Templating.Services;

/// <summary>
/// Compiles a template body, parsed as CommonMark (<see cref="MdBlockParser"/>) after the placeholder layer
/// (<see cref="MdPlaceholders"/>), into template nodes with styled spans. Every construct is compiled or rejected
/// with the template line: raw HTML, images inside text and links other than http, https and mailto are errors.
/// </summary>
internal static partial class MarkdownBodyCompiler
{
    private static readonly string[] LinkSchemes = ["http", "https", "mailto"];

    /// <summary>Compiles <paramref name="body"/>, whose first line is line <paramref name="firstLine"/> of the template.</summary>
    public static List<MarkdownTemplateNode> Compile(
        string body,
        int firstLine,
        string? templateName,
        MarkdownSettings? settings = null)
    {
        var context = new Context(new MdPlaceholders(), firstLine, templateName, settings ?? MarkdownSettings.Default);
        var reserved = MdPlaceholders.IndexOfReserved(body);
        if (reserved >= 0)
        {
            throw context.Error(
                1 + body.AsSpan(0, reserved).Count('\n'),
                $"The character U+{(int)body[reserved]:X4} is reserved (U+{(int)MdPlaceholders.First:X4} to U+{(int)MdPlaceholders.Last:X4} are used for placeholders).");
        }

        var protectedBody = context.Placeholders.Protect(body);
        CheckLeftoverBraces(body, protectedBody, context);
        context.BodyLines = protectedBody.Split('\n');

        MdNode document;
        try
        {
            document = MdBlockParser.Parse(protectedBody);
        }
        catch (MdSyntaxException ex)
        {
            throw context.Error(ex.Line, ex.Message);
        }
        catch (InvalidOperationException ex)
        {
            throw context.Error(1, ex.Message);
        }

        return CompileBlocks(document, context, depth: 0);
    }

    /// <summary>
    /// Whether a bound link destination has a scheme templates may link to (http, https, mailto);
    /// <paramref name="scheme"/> is the scheme found, empty when there is none.
    /// </summary>
    public static bool HasSupportedScheme(string destination, out string scheme)
    {
        var colon = destination.IndexOf(':', StringComparison.Ordinal);
        scheme = colon < 0 ? string.Empty : destination[..colon];
        return Scheme().IsMatch(scheme) && LinkSchemes.Contains(scheme, StringComparer.OrdinalIgnoreCase);
    }

    // Placeholders and escaped braces are gone from the protected body, so any '{{' or '}}' left is a malformed
    // placeholder or a stray brace pair (literal braces are written \{{ and \}}).
    private static void CheckLeftoverBraces(string body, string protectedBody, Context context)
    {
        var open = protectedBody.IndexOf("{{", StringComparison.Ordinal);
        var close = protectedBody.IndexOf("}}", StringComparison.Ordinal);
        var index = open < 0 ? close : close < 0 ? open : Math.Min(open, close);
        if (index < 0)
        {
            return;
        }

        // The layer keeps the line count, so the body line of the leftover is the same in both texts.
        var bodyLine = 1 + protectedBody.AsSpan(0, index).Count('\n');
        var sourceLine = body.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n')[bodyLine - 1];
        var fragment = MarkdownTemplateDocumentCompiler.FindMalformedPlaceholder(sourceLine) ?? sourceLine.Trim();
        throw context.Error(bodyLine, MarkdownTemplateDocumentCompiler.MalformedPlaceholderMessage(fragment));
    }

    private static List<MarkdownTemplateNode> CompileBlocks(MdNode parent, Context context, int depth)
    {
        var nodes = new List<MarkdownTemplateNode>();
        foreach (var block in parent.Children)
        {
            var node = CompileBlock(block, context, depth);
            var extra = ExtraLinesBefore(block, context);
            nodes.Add(extra == 0 ? node : node with { ExtraLinesBefore = extra });
        }

        return nodes;
    }

    // The longest run of blank lines between a block and its previous sibling, minus one (with blankLines: space).
    // Only empty lines count (inside a quote, a line of only '>' markers): a link reference definition between two
    // blank lines splits the run, so it adds nothing.
    private static int ExtraLinesBefore(MdNode block, Context context)
    {
        if (!context.Settings.BlankLines || block.Previous is not { } previous)
        {
            return 0;
        }

        int longest = 0, run = 0;
        for (var line = previous.EndLine + 1; line < block.StartLine && line <= context.BodyLines.Length; line++)
        {
            run = IsBlankLine(context.BodyLines[line - 1]) ? run + 1 : 0;
            longest = Math.Max(longest, run);
        }

        return Math.Max(0, longest - 1);
    }

    private static bool IsBlankLine(string line)
    {
        foreach (var c in line)
        {
            if (c is not (' ' or '\t' or '>'))
            {
                return false;
            }
        }

        return true;
    }

    private static MarkdownTemplateNode CompileBlock(MdNode block, Context context, int depth)
    {
        var line = block.StartLine;
        switch (block.Kind)
        {
            case MdKind.Paragraph:
                if (block.FirstChild is { Kind: MdKind.Image } image && image.Next is null)
                {
                    return new MarkdownImageNode(context.Line(line), context.Placeholders.Restore(image.Destination) ?? string.Empty);
                }

                return new MarkdownParagraphNode(context.Line(line), CompileInlines(block, context));
            case MdKind.Heading:
                return new MarkdownHeadingNode(context.Line(line), block.Level, CompileInlines(block, context));
            case MdKind.Directive:
                return CompileDirective(block, context);
            case MdKind.DirectiveBlock:
            {
                var attributes = DirectiveAttributes(block, context);
                var condition = MarkdownTemplateParser.ParseIfCondition(attributes, context.Line(line), context.TemplateName);
                CheckDepth(line, depth, context);

                return new MarkdownIfNode(context.Line(line), condition, CompileBlocks(block, context, depth + 1));
            }

            case MdKind.HtmlBlock:
                throw context.Error(line, $"HTML isn't supported in templates: '{FirstLine(context.Placeholders.Restore(block.Literal))}'.");
            case MdKind.List:
            {
                CheckDepth(line, depth, context);
                var data = block.ListData!;
                var items = block.Children
                    .Select(item => new MarkdownListItemNode(context.Line(item.StartLine), CompileBlocks(item, context, depth + 1))
                    {
                        ExtraLinesBefore = ExtraLinesBefore(item, context)
                    })
                    .ToList();
                return new MarkdownListNode(
                    context.Line(line),
                    data.Ordered,
                    data.Start,
                    data.Delimiter,
                    data.Tight,
                    1 + CountAncestors(block, MdKind.List),
                    items);
            }

            case MdKind.BlockQuote:
                CheckDepth(line, depth, context);
                return new MarkdownQuoteNode(context.Line(line), CompileBlocks(block, context, depth + 1));
            case MdKind.CodeBlock:
            {
                var literal = block.Literal ?? string.Empty;
                var spans = new List<TemplateSpan>();
                AddText(literal.EndsWith('\n') ? literal[..^1] : literal, TemplateSpanStyle.Code, null, line, spans, context);
                return new MarkdownCodeNode(context.Line(line), spans);
            }

            case MdKind.ThematicBreak:
                return new MarkdownThematicBreakNode(context.Line(line));
            case MdKind.Table:
                return CompileTable(block, context);
            default:
                throw context.Error(line, $"Unexpected Markdown block '{block.Kind}'.");
        }
    }

    // The first row is the header row; the delimiter row set the alignments.
    private static MarkdownTableNode CompileTable(MdNode table, Context context)
    {
        var rows = table.Children.ToList();
        var header = rows[0].Children.ToList();
        var columns = table.Alignments!
            .Select((alignment, index) => new MarkdownTableColumn(
                alignment == MdAlignment.None ? null : alignment.ToString(),
                CompileInlines(header[index], context)))
            .ToList();
        var body = rows.Skip(1)
            .Select(row => new MarkdownTableRow(
                context.Line(row.StartLine),
                row.Children.Select(cell => (IReadOnlyList<TemplateSpan>)CompileInlines(cell, context)).ToList()))
            .ToList();
        return new MarkdownTableNode(context.Line(table.StartLine), columns, body);
    }

    // Conditions, lists and quotes together nest at most MaxNestingDepth levels deep.
    private static void CheckDepth(int line, int depth, Context context)
    {
        if (depth >= MarkdownTemplateParser.MaxNestingDepth)
        {
            throw context.Error(line, $"Blocks are nested more than {MarkdownTemplateParser.MaxNestingDepth} levels deep.");
        }
    }

    private static int CountAncestors(MdNode node, MdKind kind)
    {
        var count = 0;
        for (var parent = node.Parent; parent is not null; parent = parent.Parent)
        {
            if (parent.Kind == kind)
            {
                count++;
            }
        }

        return count;
    }

    private static MarkdownDirectiveNode CompileDirective(MdNode block, Context context)
    {
        var attributes = DirectiveAttributes(block, context);

        // A :::table around a pipe table (the block parser made it the directive's child).
        if (block.FirstChild is { Kind: MdKind.Table } table)
        {
            return new MarkdownDirectiveNode(
                context.Line(block.StartLine),
                "table",
                attributes,
                string.Empty,
                Table: CompileTable(table, context));
        }

        var bodyLines = string.IsNullOrEmpty(block.Literal)
            ? []
            : block.Literal.Split('\n')
                .Select((text, index) => new MarkdownTemplateParser.TemplateLine(
                    context.Placeholders.Restore(text)!,
                    context.Line(block.StartLine + 1 + index)))
                .ToList();
        var directive = MarkdownTemplateParser.CreateDirective(
            context.Line(block.StartLine),
            block.DirectiveName!,
            attributes,
            bodyLines,
            context.TemplateName);

        // A :::paragraph body is inline Markdown (the block parser made it a paragraph child).
        return directive.Name == "paragraph"
            ? directive with { Spans = block.FirstChild is { } paragraph ? CompileInlines(paragraph, context) : [] }
            : directive;
    }

    private static Dictionary<string, string> DirectiveAttributes(MdNode block, Context context) =>
        MarkdownTemplateParser.ParseDirectiveAttributes(
            context.Placeholders.Restore(block.Info) ?? string.Empty,
            context.Line(block.StartLine),
            context.TemplateName);

    private static List<TemplateSpan> CompileInlines(MdNode block, Context context)
    {
        var spans = new List<TemplateSpan>();
        foreach (var child in block.Children)
        {
            CompileInline(child, TemplateSpanStyle.None, null, spans, context);
        }

        return spans;
    }

    private static void CompileInline(MdNode node, TemplateSpanStyle style, TemplateLink? link, List<TemplateSpan> spans, Context context)
    {
        switch (node.Kind)
        {
            case MdKind.Text:
            case MdKind.Code:
                AddText(node.Literal ?? string.Empty, node.Kind == MdKind.Code ? style | TemplateSpanStyle.Code : style, link, node.StartLine, spans, context);
                break;
            case MdKind.SoftBreak when context.Settings.Breaks:
                spans.Add(new TemplateSpan(TemplateSpanKind.LineBreak, string.Empty, style, link, context.Line(node.StartLine)));
                break;
            case MdKind.SoftBreak:
                AddText(" ", style, link, node.StartLine, spans, context);
                break;
            case MdKind.LineBreak:
                spans.Add(new TemplateSpan(TemplateSpanKind.LineBreak, string.Empty, style, link, context.Line(node.StartLine)));
                break;
            case MdKind.Emphasis:
            case MdKind.Strong:
                var nested = style | (node.Kind == MdKind.Emphasis ? TemplateSpanStyle.Italic : TemplateSpanStyle.Bold);
                foreach (var child in node.Children)
                {
                    CompileInline(child, nested, link, spans, context);
                }

                break;
            case MdKind.Link:
                var target = CompileLink(node, context);
                foreach (var child in node.Children)
                {
                    CompileInline(child, style, target, spans, context);
                }

                break;
            case MdKind.Image:
                throw context.Error(
                    node.StartLine,
                    "Images must be alone in their paragraph: write '![alt](path)' on a line of its own, or use :::image.");
            case MdKind.HtmlInline:
                throw context.Error(node.StartLine, $"HTML isn't supported in templates: '{context.Placeholders.Restore(node.Literal)}'.");
            default:
                throw context.Error(node.StartLine, $"Unexpected Markdown inline '{node.Kind}'.");
        }
    }

    // Literal text and placeholders; consecutive literal text in the same style and link becomes one span.
    private static void AddText(string text, TemplateSpanStyle style, TemplateLink? link, int line, List<TemplateSpan> spans, Context context)
    {
        foreach (var (isPlaceholder, part) in context.Placeholders.Split(text))
        {
            if (!isPlaceholder && spans is [.., { Kind: TemplateSpanKind.Text } last] && last.Style == style && last.Link == link)
            {
                spans[^1] = last with { Text = last.Text + part };
                continue;
            }

            spans.Add(new TemplateSpan(
                isPlaceholder ? TemplateSpanKind.Placeholder : TemplateSpanKind.Text,
                part,
                style,
                link,
                context.Line(line)));
        }
    }

    private static TemplateLink CompileLink(MdNode node, Context context)
    {
        var destination = context.Placeholders.Split(node.Destination ?? string.Empty).ToList();
        var prefix = new StringBuilder();
        foreach (var (isPlaceholder, text) in destination)
        {
            if (isPlaceholder)
            {
                break;
            }

            prefix.Append(text);
        }

        var hasPlaceholder = destination.Any(part => part.IsPlaceholder);
        var colon = prefix.ToString().IndexOf(':', StringComparison.Ordinal);
        if (colon < 0 && hasPlaceholder)
        {
            // The scheme comes from the data: checked when the record is bound.
            return new TemplateLink(destination, context.Line(node.StartLine)) { SchemeFromData = true };
        }

        if (!HasSupportedScheme(prefix.ToString(), out _))
        {
            throw context.Error(
                node.StartLine,
                $"Link to '{context.Placeholders.Restore(node.Destination)}': only http, https and mailto links are supported.");
        }

        return new TemplateLink(destination, context.Line(node.StartLine));
    }

    private static string FirstLine(string? text)
    {
        var value = text ?? string.Empty;
        var newline = value.IndexOf('\n', StringComparison.Ordinal);
        return newline < 0 ? value : value[..newline];
    }

    [GeneratedRegex("^[A-Za-z][A-Za-z0-9+.-]*$", RegexOptions.CultureInvariant)]
    private static partial Regex Scheme();

    private sealed record Context(MdPlaceholders Placeholders, int FirstLine, string? TemplateName, MarkdownSettings Settings)
    {
        /// <summary>The body's lines after the placeholder layer (same line count as the body).</summary>
        public string[] BodyLines { get; set; } = [];

        /// <summary>The template line of a body line.</summary>
        public int Line(int bodyLine) => FirstLine + bodyLine - 1;

        public DocumentTemplateException Error(int bodyLine, string message) =>
            MarkdownTemplateParser.CreateParseException(TemplateName, Line(bodyLine), message);
    }
}
