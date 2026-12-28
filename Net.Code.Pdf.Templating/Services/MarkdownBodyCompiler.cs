using System.Text;
using System.Text.RegularExpressions;
using Net.Code.Pdf.Templating.Diagnostics;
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
        MarkdownSettings? settings = null,
        BodyDiagnostics? diagnostics = null,
        List<MarkdownFootnoteNode>? footnotes = null)
    {
        var context = new Context(new MdPlaceholders(), firstLine, templateName, settings ?? MarkdownSettings.Default)
        {
            Diagnostics = diagnostics ?? new BodyDiagnostics(),
            Source = new BodySource(body.Split('\n'), firstLine),
        };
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
        var unresolved = new List<MdUnresolvedReference>();
        var (markdown, definitions) = MdFootnotes.Extract(protectedBody);
        var labels = definitions.Select(definition => definition.Label).ToHashSet(StringComparer.OrdinalIgnoreCase);
        try
        {
            document = MdBlockParser.Parse(markdown, unresolved, labels);
        }
        catch (MdSyntaxException ex)
        {
            throw context.Error(ex.Line, ex.Message);
        }
        catch (InvalidOperationException ex)
        {
            throw context.Error(1, ex.Message);
        }

        var nodes = CompileBlocks(document, context, depth: 0);
        WarnUnresolvedReferences(unresolved, context);
        foreach (var definition in definitions)
        {
            var note = CompileFootnote(definition, labels, context);
            footnotes?.Add(note);
        }

        return nodes;
    }

    // A note's text is one paragraph of inline Markdown; its lines count from the definition's line.
    private static MarkdownFootnoteNode CompileFootnote(MdFootnoteDefinition definition, IReadOnlySet<string> labels, Context context)
    {
        MdNode document;
        try
        {
            document = MdBlockParser.Parse(definition.Text, null, labels);
        }
        catch (MdSyntaxException ex)
        {
            throw context.Error(definition.Line + ex.Line - 1, ex.Message);
        }

        foreach (var node in document.Descendants())
        {
            node.StartLine += definition.Line - 1;
        }

        var blocks = document.Children.ToArray();
        if (blocks is not [{ Kind: MdKind.Paragraph } paragraph])
        {
            throw context.Error(
                definition.Line,
                $"Footnote '[^{context.Placeholders.Restore(definition.Label)}]' must be one paragraph of text.");
        }

        return new MarkdownFootnoteNode(context.Line(definition.Line), definition.Label, CompileInlines(paragraph, context));
    }

    // Brackets that print as text because no definition matches; not when a placeholder is inside ([{{ n }}]).
    private static void WarnUnresolvedReferences(List<MdUnresolvedReference> unresolved, Context context)
    {
        foreach (var reference in unresolved)
        {
            if (context.Placeholders.Split(reference.Text).Any(part => part.IsPlaceholder))
            {
                continue;
            }

            var text = context.Placeholders.Restore(reference.Text)!.ReplaceLineEndings(" ");
            var what = reference.Image ? "an image" : "a link";
            context.Diagnostics.Warn(
                null,
                TemplateWarningCodes.UndefinedReference,
                context.Line(reference.Line),
                $"'{text}' prints as text: it reads as {what} reference, but the template defines no link " +
                $"'[label]: url' for it. Escape the brackets ('{text.Replace("[", "\\[", StringComparison.Ordinal)}') to print it " +
                "without this warning, or add the definition.",
                WarningFixes.UndefinedReference(context.Source, reference.Line, context.Placeholders.Restore(reference.Text)!));
        }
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
            var entry = AddOutline(block, context);
            if (IsComment(block))
            {
                continue;
            }

            var node = CompileBlock(block, entry, context, depth);
            var extra = ExtraLinesBefore(block, entry, context);
            nodes.Add(extra == 0 ? node : node with { ExtraLinesBefore = extra });
        }

        return nodes;
    }

    // The longest run of blank lines between a block and its previous sibling, minus one (with blankLines: space).
    // Only empty lines count (inside a quote, a line of only '>' markers): a link reference definition between two
    // blank lines splits the run, so it adds nothing. With blankLines: collapse the extra lines have no effect, which
    // is a warning.
    private static int ExtraLinesBefore(MdNode block, BodyDiagnostics.Entry entry, Context context)
    {
        if (block.Previous is not { } previous)
        {
            return 0;
        }

        int longest = 0, run = 0, longestStart = 0;
        for (var line = previous.EndLine + 1; line < block.StartLine && line <= context.BodyLines.Length; line++)
        {
            run = IsBlankLine(context.BodyLines[line - 1]) ? run + 1 : 0;
            if (run > longest)
            {
                longest = run;
                longestStart = line - run + 1;
            }
        }

        if (context.Settings.BlankLines)
        {
            return Math.Max(0, longest - 1);
        }

        if (longest > 1)
        {
            context.Diagnostics.Warn(
                entry,
                TemplateWarningCodes.CollapsedBlankLines,
                context.Line(longestStart + 1),
                $"{longest} blank lines in a row count as one with 'markdown.blankLines: collapse'. Remove the extra " +
                "lines, or set 'blankLines: space' to make each extra blank line add a line of space.",
                WarningFixes.CollapsedBlankLines(context.Source, longestStart, longest));
        }

        return 0;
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

    private static MarkdownTemplateNode CompileBlock(MdNode block, BodyDiagnostics.Entry entry, Context context, int depth)
    {
        var line = block.StartLine;
        CheckColumns(block, context);
        Warn(block, entry, context);
        switch (block.Kind)
        {
            case MdKind.Paragraph:
                if (LoneImage(block) is { } image)
                {
                    var link = image.Parent is { Kind: MdKind.Link } around ? CompileLink(around, context) : null;
                    var path = context.Placeholders.Restore(image.Destination) ?? string.Empty;
                    var alt = PlainText(image, context);
                    if (alt.Length == 0)
                    {
                        AddDecorativeImage(line, "![", path, $"Write a description in the brackets ('![a description]({path})')", link is not null, context);
                    }

                    return new MarkdownImageNode(context.Line(line), path, alt)
                    {
                        Caption = image.Caption is { } caption ? CompileInlines(caption, context) : [],
                        Link = link
                    };
                }

                return new MarkdownParagraphNode(context.Line(line), CompileInlines(block, context));
            case MdKind.Heading:
                {
                    var spans = CompileInlines(block, context);
                    var id = TakeHeadingId(spans);
                    return new MarkdownHeadingNode(context.Line(line), block.Level, spans) { Id = id };
                }
            case MdKind.Directive when block.DirectiveName == "heading":
                {
                    var (level, look) = MarkdownTemplateParser.ParseHeading(DirectiveAttributes(block, context), context.Line(line), context.TemplateName);
                    var spans = block.FirstChild is { } text ? CompileInlines(text, context) : [];
                    if (spans.Count == 0)
                    {
                        throw context.Error(line, "Directive 'heading' needs the heading's text as its body.");
                    }

                    var id = TakeHeadingId(spans);
                    return new MarkdownHeadingNode(context.Line(line), level, spans) { Id = id, Look = look };
                }
            case MdKind.Directive:
                return CompileDirective(block, context);
            case MdKind.DirectiveBlock:
                {
                    var attributes = DirectiveAttributes(block, context);
                    CheckDepth(line, depth, context);
                    if (block.DirectiveName == "each")
                    {
                        var from = MarkdownTemplateParser.ParseEachFrom(attributes, context.Line(line), context.TemplateName);
                        return new MarkdownEachNode(context.Line(line), from, CompileBlocks(block, context, depth + 1));
                    }

                    if (block.DirectiveName == "group")
                    {
                        var group = MarkdownTemplateParser.ParseGroup(attributes, context.Line(line), context.TemplateName);
                        return new MarkdownGroupNode(context.Line(line), group, CompileBlocks(block, context, depth + 1));
                    }

                    if (block.DirectiveName == "columns")
                    {
                        var (gap, alignment) = MarkdownTemplateParser.ParseColumns(attributes, context.Line(line), context.TemplateName);
                        return new MarkdownColumnsNode(context.Line(line), gap, alignment, CompileBlocks(block, context, depth + 1));
                    }

                    if (block.DirectiveName == "column")
                    {
                        var width = MarkdownTemplateParser.ParseColumnWidth(attributes, context.Line(line), context.TemplateName);
                        return new MarkdownColumnNode(context.Line(line), width, CompileBlocks(block, context, depth + 1));
                    }

                    var condition = MarkdownTemplateParser.ParseIfCondition(attributes, context.Line(line), context.TemplateName);
                    return new MarkdownIfNode(context.Line(line), condition, CompileBlocks(block, context, depth + 1));
                }

            case MdKind.HtmlBlock when block.Literal?.TrimStart().StartsWith("<!--", StringComparison.Ordinal) == true:
                throw context.Error(line, block.Literal.Contains("-->", StringComparison.Ordinal)
                    ? "Text after a comment on the same line isn't read as Markdown: put it on a line of its own, after '-->'."
                    : "The comment '<!--' has no '-->'.");
            case MdKind.HtmlBlock:
                throw context.Error(line, $"HTML isn't supported in templates: '{FirstLine(context.Placeholders.Restore(block.Literal))}'.");
            case MdKind.List:
                {
                    CheckDepth(line, depth, context);
                    var data = block.ListData!;
                    var items = block.Children
                        .Select(item =>
                        {
                            var itemEntry = AddOutline(item, context);
                            return new MarkdownListItemNode(context.Line(item.StartLine), CompileBlocks(item, context, depth + 1))
                            {
                                ExtraLinesBefore = ExtraLinesBefore(item, itemEntry, context)
                            };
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

    // The :::group or :::column around a block that keeps it with other blocks; null for none.
    private static string? KeptIn(MdNode block, Context context)
    {
        for (var parent = block.Parent; parent is not null; parent = parent.Parent)
        {
            if (parent is { Kind: MdKind.DirectiveBlock, DirectiveName: "column" })
            {
                return "column";
            }

            if (parent is { Kind: MdKind.DirectiveBlock, DirectiveName: "group" } &&
                MarkdownTemplateParser.ParseGroup(DirectiveAttributes(parent, context), context.Line(parent.StartLine), context.TemplateName).KeepTogether)
            {
                return "group";
            }
        }

        return null;
    }

    private static readonly string[] NotInAColumn = ["pagebreak", "page", "toc", "footnotes", "columns"];

    // A :::columns holds :::column blocks only (in an :::if or :::each too), which hold what fits in part of a page.
    private static void CheckColumns(MdNode block, Context context)
    {
        var parent = block.Parent;
        while (parent is { Kind: MdKind.DirectiveBlock, DirectiveName: "if" or "each" })
        {
            parent = parent.Parent;
        }

        var inColumns = parent is { Kind: MdKind.DirectiveBlock, DirectiveName: "columns" };
        var isColumn = block is { Kind: MdKind.DirectiveBlock, DirectiveName: "column" };
        if (isColumn && !inColumns)
        {
            throw context.Error(block.StartLine, "Directive 'column' goes inside a ':::columns'.");
        }

        if (inColumns && !isColumn && block is not { Kind: MdKind.DirectiveBlock, DirectiveName: "if" or "each" })
        {
            throw context.Error(block.StartLine, "Directive 'columns' takes ':::column' blocks only: put this in one of them.");
        }

        if (block.DirectiveName is not { } name || !NotInAColumn.Contains(name))
        {
            return;
        }

        for (; parent is not null; parent = parent.Parent)
        {
            if (parent is { Kind: MdKind.DirectiveBlock, DirectiveName: "column" })
            {
                throw context.Error(block.StartLine, $"Directive '{DirectiveDisplayName(name)}' can't be inside a ':::column'.");
            }
        }
    }

    // <!-- a comment -->: not printed.
    private static bool IsComment(MdNode? node) =>
        node?.Literal is { } html && ((node.Kind == MdKind.HtmlInline && html.StartsWith("<!--", StringComparison.Ordinal)) ||
            (node.Kind == MdKind.HtmlBlock && html.TrimStart().StartsWith("<!--", StringComparison.Ordinal) && Comments().Replace(html, string.Empty).Trim().Length == 0));

    [System.Text.RegularExpressions.GeneratedRegex("<!--.*?-->", System.Text.RegularExpressions.RegexOptions.Singleline)]
    private static partial System.Text.RegularExpressions.Regex Comments();

    [System.Text.RegularExpressions.GeneratedRegex(@"\{[^{}#=]+=[^{}]*\}$")]
    private static partial System.Text.RegularExpressions.Regex HeadingAttributes();

    // The image that is alone in a paragraph, or alone in the link that is.
    private static MdNode? LoneImage(MdNode paragraph) => paragraph.FirstChild switch
    {
        { Kind: MdKind.Image, Next: null } image => image,
        { Kind: MdKind.Link, Next: null, FirstChild: { Kind: MdKind.Image, Next: null } image } => image,
        _ => null
    };

    /// <summary>
    /// Records an image without alternative text: decorative, so a tagged PDF writes it as an artifact, unless it is a
    /// link (<paramref name="linked"/>), which is described by its destination. Its range runs from <paramref name="start"/> (<c>![</c> or <c>:::</c>) to the end of the line.
    /// </summary>
    private static void AddDecorativeImage(int bodyLine, string start, string path, string instead, bool linked, Context context)
    {
        var column = Math.Max(0, context.Source.Text(bodyLine).IndexOf(start, StringComparison.Ordinal));
        var range = context.Source.Rest(bodyLine, column);
        context.Diagnostics.AddDecorativeImage(new TemplateWarning(
            TemplateWarningCodes.DecorativeImage,
            range.Line,
            linked
                ? $"The image '{path}' is a link without alternative text, so assistive technology reads its destination. {instead} that says where it leads."
                : $"The image '{path}' has no alternative text, so it is decorative: PDF/UA writes it as an artifact that " +
                  $"assistive technology skips. {instead} if the image carries meaning.")
        {
            Column = range.Column,
            EndLine = range.EndLine,
            EndColumn = range.EndColumn,
        });
    }

    // The warnings a block gives by itself: what CommonMark read differs from what the text looks like.
    private static void Warn(MdNode block, BodyDiagnostics.Entry entry, Context context)
    {
        switch (block.Kind)
        {
            case MdKind.Heading when block.IsSetext:
                {
                    var text = PlainText(block, context);
                    var underline = block.Level == 1 ? "===" : "---";
                    var instead = block.Level == 1
                        ? $"put a blank line before '{underline}' to print it as text after a paragraph"
                        : $"put a blank line before '{underline}' to get a divider (a thematic break) after a paragraph";
                    context.Diagnostics.Warn(
                        entry,
                        TemplateWarningCodes.SetextHeading,
                        context.Line(block.SetextLine),
                        $"The '{underline}' line directly under '{text}' makes it a level-{block.Level} heading; {instead}, " +
                        $"or write '{new string('#', block.Level)} {text}' if a heading is meant.",
                        WarningFixes.SetextHeading(context.Source, block.StartLine, block.SetextLine, block.Level));
                    break;
                }

            case MdKind.Heading when HeadingAttributes().Match(PlainText(block, context)) is { Success: true } attributes:
                context.Diagnostics.Warn(
                    entry,
                    TemplateWarningCodes.HeadingAttributes,
                    context.Line(block.StartLine),
                    $"'{attributes.Value}' prints as text: a '#' heading takes only an id ('{{#id}}'). For a look or a page " +
                    $"of its own write ':::heading level={block.Level}' with the attributes, or a style (styles.h{block.Level}).");
                break;

            case MdKind.List when block.ListData is { Ordered: true, Start: not 1 } data && block.FirstChild == block.LastChild:
                {
                    var marker = $"{data.Start}{data.Delimiter}";
                    context.Diagnostics.Warn(
                        entry,
                        TemplateWarningCodes.OrderedListStart,
                        context.Line(block.StartLine),
                        $"'{marker}' at the start of the line starts an ordered list numbered from {data.Start}. Write " +
                        $"'{data.Start}\\{data.Delimiter}' to print the text as written.",
                        WarningFixes.OrderedListStart(context.Source, block.StartLine, data.Start, data.Delimiter));
                    break;
                }

            case MdKind.CodeBlock when !block.IsFenced:
                context.Diagnostics.Warn(
                    entry,
                    TemplateWarningCodes.IndentedCode,
                    context.Line(block.StartLine),
                    "Text indented by four spaces or more is a code block (printed in the code font as typed). Remove " +
                    "the indentation to make it a paragraph, or fence it with ``` lines if a code block is meant.",
                    WarningFixes.IndentedCode(context.Source, block.StartLine, block.EndLine));
                break;
        }
    }

    // The block's line in the outline, indented by its nesting.
    private static BodyDiagnostics.Entry AddOutline(MdNode block, Context context)
    {
        var depth = 0;
        for (var parent = block.Parent; parent is not null && parent.Kind != MdKind.Document; parent = parent.Parent)
        {
            depth++;
        }

        var (kind, detail) = Describe(block, context);
        return context.Diagnostics.Add(context.Line(block.StartLine), depth, kind, detail);
    }

    private static (string Kind, string Detail) Describe(MdNode block, Context context)
    {
        switch (block.Kind)
        {
            case MdKind.Heading:
                return ($"heading {block.Level}", PlainText(block, context));
            case MdKind.Paragraph when LoneImage(block) is { } image:
                return ("image", context.Placeholders.Restore(image.Destination) ?? string.Empty);
            case MdKind.Paragraph:
                return ("paragraph", string.Empty);
            case MdKind.List:
                {
                    var data = block.ListData!;
                    var count = block.Children.Count();
                    var type = data.Ordered ? $"ordered from {data.Start}" : "bullet";
                    return ("list", $"{type}, {count} item{(count == 1 ? string.Empty : "s")}, {(data.Tight ? "tight" : "loose")}");
                }

            case MdKind.Item:
                return ("item", string.Empty);
            case MdKind.BlockQuote:
                return ("quote", string.Empty);
            case MdKind.CodeBlock:
                return ("code block", block.IsFenced ? Join("fenced", block.Info) : "indented");
            case MdKind.ThematicBreak:
                return ("thematic break", string.Empty);
            case MdKind.Table:
                return ("table", TableDetail(block));
            case MdKind.HtmlBlock when IsComment(block):
                return ("comment", string.Empty);
            case MdKind.HtmlBlock:
                return ("html", string.Empty);
            case MdKind.Directive or MdKind.DirectiveBlock:
                {
                    var name = DirectiveDisplayName(block.DirectiveName!);
                    var attributes = context.Placeholders.Restore(block.Info)?.Trim() ?? string.Empty;
                    return block.FirstChild is { Kind: MdKind.Table } table
                        ? ($":::{name}", Join(attributes, TableDetail(table)))
                        : ($":::{name}", attributes);
                }

            default:
                return (block.Kind.ToString().ToLowerInvariant(), string.Empty);
        }
    }

    private static string TableDetail(MdNode table)
    {
        var columns = table.Alignments?.Length ?? 0;
        var rows = Math.Max(0, table.Children.Count() - 1);
        return $"{columns} column{(columns == 1 ? string.Empty : "s")}, {rows} row{(rows == 1 ? string.Empty : "s")}";
    }

    private static string Join(string first, string? second) =>
        string.IsNullOrWhiteSpace(second) ? first : string.IsNullOrWhiteSpace(first) ? second.Trim() : $"{first}, {second.Trim()}";

    private static string DirectiveDisplayName(string name) => name switch
    {
        "pagebreak" => "pageBreak",
        _ => name,
    };

    // <br>, <br/> or <br />, in any case.
    private static bool IsBreakTag(string? html) =>
        html is not null && System.Text.RegularExpressions.Regex.IsMatch(html, @"^<br\s*/?>$", System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    // The text of a block's inlines (placeholders as written), on one line.
    private static string PlainText(MdNode block, Context context)
    {
        var text = new StringBuilder();
        foreach (var node in block.Descendants())
        {
            switch (node.Kind)
            {
                case MdKind.Text or MdKind.Code:
                    text.Append(node.Literal);
                    break;
                case MdKind.HtmlInline when IsComment(node):
                    break;
                case MdKind.HtmlInline when !IsBreakTag(node.Literal):
                    text.Append(node.Literal);
                    break;
                case MdKind.SoftBreak or MdKind.LineBreak or MdKind.HtmlInline:
                    text.Append(' ');
                    break;
            }
        }

        return context.Placeholders.Restore(text.ToString())!.Trim();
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
        if (directive.Name == "image" && (!attributes.TryGetValue("alt", out var alt) || string.IsNullOrWhiteSpace(alt)))
        {
            var path = attributes.GetValueOrDefault("path") ?? string.Empty;
            AddDecorativeImage(block.StartLine, ":::", path, "Add a description with alt=\"...\"", attributes.ContainsKey("link"), context);
        }

        if (directive.Name == "image" && attributes.GetValueOrDefault("float")?.ToLowerInvariant() is "true" or "section" && KeptIn(block, context) is { } around)
        {
            context.Diagnostics.Warn(
                null,
                TemplateWarningCodes.FloatIgnored,
                context.Line(block.StartLine),
                $"The image doesn't float: it stays with the other blocks of the ':::{around}' around it. Remove float, or put the image outside.");
        }

        // The body of a :::paragraph, and of a :::image (its caption), is inline Markdown (the block parser made it a
        // paragraph child).
        return directive.Name is "paragraph" or "image"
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

        if (IsComment(block.LastChild) && spans is [.., { Kind: TemplateSpanKind.Text } last])
        {
            spans[^1] = last with { Text = last.Text.TrimEnd(' ') };
        }

        return spans;
    }

    private static void CompileInline(MdNode node, TemplateSpanStyle style, TemplateLink? link, List<TemplateSpan> spans, Context context)
    {
        switch (node.Kind)
        {
            case MdKind.HtmlInline when IsComment(node):
                break;
            case MdKind.Text when IsComment(node.Previous) && node.Literal is [' ', ..] && spans is [] or [.., { Text: [.., ' '] }]:
                // The spaces around a comment are one.
                AddText(node.Literal!.TrimStart(' '), style, link, node.StartLine, spans, context);
                break;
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
            case MdKind.FootnoteReference:
                spans.Add(new TemplateSpan(TemplateSpanKind.FootnoteReference, node.Literal!, style, link, context.Line(node.StartLine)));
                break;
            case MdKind.HtmlInline when IsBreakTag(node.Literal):
                // <br>: the one tag accepted, a hard line break, also where a line can't end (a table cell).
                spans.Add(new TemplateSpan(TemplateSpanKind.LineBreak, string.Empty, style, link, context.Line(node.StartLine)));
                break;
            case MdKind.HtmlInline:
                throw context.Error(
                    node.StartLine,
                    $"HTML isn't supported in templates: '{context.Placeholders.Restore(node.Literal)}' (only <br>, a line break).");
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

    /// <summary>
    /// Removes an explicit id (<c>{#id}</c>, with the spaces before it) from the end of a heading's spans and returns
    /// it; null when the heading has none.
    /// </summary>
    private static string? TakeHeadingId(List<TemplateSpan> spans)
    {
        if (spans is not [.., { Kind: TemplateSpanKind.Text, Link: null } last] ||
            HeadingId().Match(last.Text) is not { Success: true } match)
        {
            return null;
        }

        var rest = last.Text[..match.Index];
        if (rest.Length == 0)
        {
            spans.RemoveAt(spans.Count - 1);
        }
        else
        {
            spans[^1] = last with { Text = rest };
        }

        return match.Groups[1].Value;
    }

    /// <summary>Whether a link destination points inside the document: <c>#</c> and an id.</summary>
    public static bool IsInternal(string destination) => destination.Length > 1 && destination[0] == '#';

    private static TemplateLink CompileLink(MdNode node, Context context) => CreateLink(
        context.Placeholders.Split(node.Destination ?? string.Empty).ToList(),
        context.Placeholders.Restore(node.Destination),
        context.Line(node.StartLine),
        message => context.Error(node.StartLine, message));

    /// <summary>
    /// A link to a destination, of which <paramref name="written"/> is the text in the template; <paramref name="error"/>
    /// makes the exception for one that isn't supported.
    /// </summary>
    public static TemplateLink CreateLink(
        IReadOnlyList<(bool IsPlaceholder, string Text)> destination,
        string? written,
        int lineNumber,
        Func<string, Exception> error)
    {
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
            return new TemplateLink(destination, lineNumber) { SchemeFromData = true };
        }

        if (!HasSupportedScheme(prefix.ToString(), out _) && !IsInternal(prefix.ToString()))
        {
            throw error($"Link to '{written}': only http, https and mailto links and links to a heading ('#id') are supported.");
        }

        return new TemplateLink(destination, lineNumber);
    }

    private static string FirstLine(string? text)
    {
        var value = text ?? string.Empty;
        var newline = value.IndexOf('\n', StringComparison.Ordinal);
        return newline < 0 ? value : value[..newline];
    }

    [GeneratedRegex("^[A-Za-z][A-Za-z0-9+.-]*$", RegexOptions.CultureInvariant)]
    private static partial Regex Scheme();

    [GeneratedRegex(@"[ \t]*\{#([A-Za-z0-9_.:-]+)\}[ \t]*$", RegexOptions.CultureInvariant)]
    private static partial Regex HeadingId();

    private sealed record Context(MdPlaceholders Placeholders, int FirstLine, string? TemplateName, MarkdownSettings Settings)
    {
        /// <summary>Where warnings and the outline go.</summary>
        public required BodyDiagnostics Diagnostics { get; init; }

        /// <summary>The body as written, for the ranges and fixes of warnings.</summary>
        public required BodySource Source { get; init; }

        /// <summary>The body's lines after the placeholder layer (same line count as the body).</summary>
        public string[] BodyLines { get; set; } = [];

        /// <summary>The template line of a body line.</summary>
        public int Line(int bodyLine) => FirstLine + bodyLine - 1;

        public DocumentTemplateException Error(int bodyLine, string message) =>
            MarkdownTemplateParser.CreateParseException(TemplateName, Line(bodyLine), message);
    }
}
