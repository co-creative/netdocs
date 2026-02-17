using System.Globalization;
using System.Text.RegularExpressions;
using Net.Code.Pdf.Templating.Models;

namespace Net.Code.Pdf.Templating.Services;

internal sealed partial class MarkdownTemplateDocumentCompiler
{
    private readonly MarkdownTemplateDefinition _definition;
    private readonly string? _templateName;

    public MarkdownTemplateDocumentCompiler(string templateContent, string? templateName)
    {
        _definition = MarkdownTemplateParser.Parse(templateContent, templateName);
        _templateName = templateName;

        ValidateStaticNodes(_definition.Nodes);
    }

    public DocumentTemplateSpec Compile(System.Text.Json.JsonElement record, int recordIndex)
    {
        var context = new BindingContext(record, null, recordIndex);
        var blocks = new List<DocumentBlockSpec>();

        BindNodes(_definition.Nodes, context, blocks);

        var documentTitle = string.IsNullOrWhiteSpace(_definition.DocumentTitleTemplate)
            ? null
            : Interpolate(_definition.DocumentTitleTemplate!, context, 1);

        return new DocumentTemplateSpec
        {
            DocumentTitle = documentTitle,
            Page = ClonePage(_definition.Page),
            Theme = CloneTheme(_definition.Theme),
            Blocks = blocks
        };
    }

    private void ValidateStaticNodes(IReadOnlyList<MarkdownTemplateNode> nodes)
    {
        foreach (var node in nodes)
        {
            switch (node)
            {
                case MarkdownDirectiveNode directiveNode:
                    ValidateDirectiveConfiguration(directiveNode);
                    break;
                case MarkdownIfNode ifNode:
                    ValidateConditionExpression(ifNode.Condition, ifNode.LineNumber);
                    ValidateStaticNodes(ifNode.Children);
                    break;
            }
        }
    }

    private void ValidateDirectiveConfiguration(MarkdownDirectiveNode node)
    {
        if (node.Name.Equals("paragraph", StringComparison.OrdinalIgnoreCase))
        {
            ParseParagraphDirectiveOptions(node);
            return;
        }

        if (node.Name.Equals("image", StringComparison.OrdinalIgnoreCase))
        {
            ParseImageDirectiveOptions(node);
            return;
        }

        if (node.Name.Equals("spacer", StringComparison.OrdinalIgnoreCase))
        {
            ParseSpacerDirectiveOptions(node);
            return;
        }

        if (node.Name.Equals("divider", StringComparison.OrdinalIgnoreCase))
        {
            EnsureOnlyAllowedAttributes(node, []);
            if (!string.IsNullOrWhiteSpace(node.Body))
            {
                throw CreateBindingException(node.LineNumber, "Directive 'divider' does not accept body content.");
            }

            return;
        }

        if (node.Name.Equals("pagebreak", StringComparison.OrdinalIgnoreCase))
        {
            EnsureOnlyAllowedAttributes(node, []);
            if (!string.IsNullOrWhiteSpace(node.Body))
            {
                throw CreateBindingException(node.LineNumber, "Directive 'pageBreak' does not accept body content.");
            }

            return;
        }

        if (node.Name.Equals("table", StringComparison.OrdinalIgnoreCase))
        {
            ParseTableDirectiveOptions(node);
            return;
        }

        throw CreateBindingException(node.LineNumber, $"Unsupported directive '{node.Name}'.");
    }

    private void BindNodes(
        IReadOnlyList<MarkdownTemplateNode> nodes,
        BindingContext context,
        ICollection<DocumentBlockSpec> blocks)
    {
        foreach (var node in nodes)
        {
            switch (node)
            {
                case MarkdownParagraphNode paragraphNode:
                {
                    var text = Interpolate(paragraphNode.Text, context, paragraphNode.LineNumber);
                    if (string.IsNullOrWhiteSpace(text))
                    {
                        continue;
                    }

                    blocks.Add(new DocumentBlockSpec
                    {
                        Type = DocumentBlockTypes.Paragraph,
                        Text = text,
                        Alignment = _definition.DefaultParagraphAlignment
                    });
                    break;
                }
                case MarkdownHeadingNode headingNode:
                {
                    var text = Interpolate(headingNode.Text, context, headingNode.LineNumber);
                    if (string.IsNullOrWhiteSpace(text))
                    {
                        continue;
                    }

                    blocks.Add(new DocumentBlockSpec
                    {
                        Type = DocumentBlockTypes.Heading,
                        Text = text,
                        Level = headingNode.Level
                    });
                    break;
                }
                case MarkdownDirectiveNode directiveNode:
                    blocks.Add(BindDirective(directiveNode, context));
                    break;
                case MarkdownIfNode ifNode:
                    if (EvaluateCondition(ifNode.Condition, context, ifNode.LineNumber))
                    {
                        BindNodes(ifNode.Children, context, blocks);
                    }

                    break;
                default:
                    throw CreateBindingException(node.LineNumber, $"Unsupported node '{node.GetType().Name}'.");
            }
        }
    }

    private DocumentBlockSpec BindDirective(MarkdownDirectiveNode node, BindingContext context)
    {
        if (node.Name.Equals("paragraph", StringComparison.OrdinalIgnoreCase))
        {
            var options = ParseParagraphDirectiveOptions(node);
            var text = Interpolate(NormalizeDirectiveBody(node.Body), context, node.LineNumber);

            return new DocumentBlockSpec
            {
                Type = DocumentBlockTypes.Paragraph,
                Text = text,
                LeftCm = options.LeftCm,
                TopCm = options.TopCm,
                WidthCm = options.WidthCm,
                HeightCm = options.HeightCm,
                Border = options.Border,
                PaddingCm = options.PaddingCm,
                FontSize = options.FontSize,
                Bold = options.Bold,
                Italic = options.Italic,
                Alignment = options.Alignment ?? _definition.DefaultParagraphAlignment
            };
        }

        if (node.Name.Equals("image", StringComparison.OrdinalIgnoreCase))
        {
            var options = ParseImageDirectiveOptions(node);
            return new DocumentBlockSpec
            {
                Type = DocumentBlockTypes.Image,
                ImagePath = Interpolate(options.Path, context, node.LineNumber),
                LeftCm = options.LeftCm,
                TopCm = options.TopCm,
                WidthCm = options.WidthCm,
                HeightCm = options.HeightCm,
                KeepAspectRatio = options.KeepAspectRatio,
                Alignment = options.Alignment
            };
        }

        if (node.Name.Equals("spacer", StringComparison.OrdinalIgnoreCase))
        {
            var options = ParseSpacerDirectiveOptions(node);
            return new DocumentBlockSpec
            {
                Type = DocumentBlockTypes.Spacer,
                SpacingCm = options.SpacingCm
            };
        }

        if (node.Name.Equals("divider", StringComparison.OrdinalIgnoreCase))
        {
            return new DocumentBlockSpec
            {
                Type = DocumentBlockTypes.Divider
            };
        }

        if (node.Name.Equals("pagebreak", StringComparison.OrdinalIgnoreCase))
        {
            return new DocumentBlockSpec
            {
                Type = DocumentBlockTypes.PageBreak
            };
        }

        if (node.Name.Equals("table", StringComparison.OrdinalIgnoreCase))
        {
            var options = ParseTableDirectiveOptions(node);
            var tableTemplate = node.TableTemplate
                ?? throw CreateBindingException(node.LineNumber, "Table directive is missing parsed table metadata.");

            if (!TryResolvePath(options.RowsFrom, context, out var rowsSource))
            {
                throw CreateBindingException(
                    node.LineNumber,
                    context.RecordIndex,
                    $"Table rows source '{options.RowsFrom}' could not be resolved.");
            }

            if (rowsSource.ValueKind != System.Text.Json.JsonValueKind.Array)
            {
                throw CreateBindingException(
                    node.LineNumber,
                    context.RecordIndex,
                    $"Table rows source '{options.RowsFrom}' must resolve to a JSON array.");
            }

            var columns = tableTemplate.Columns.Select(column => new DocumentTableColumnSpec
            {
                Header = Interpolate(column.Header, context, node.LineNumber),
                Align = column.Align,
                WidthCm = column.WidthCm
            }).ToList();

            var rows = new List<List<string>>();
            foreach (var rowRecord in rowsSource.EnumerateArray())
            {
                var rowContext = context with { Local = rowRecord };
                var row = new List<string>(tableTemplate.Cells.Count);

                foreach (var cellTemplate in tableTemplate.Cells)
                {
                    row.Add(Interpolate(cellTemplate, rowContext, node.LineNumber));
                }

                rows.Add(row);
            }

            return new DocumentBlockSpec
            {
                Type = DocumentBlockTypes.Table,
                Columns = columns,
                Rows = rows,
                Zebra = options.Zebra
            };
        }

        throw CreateBindingException(node.LineNumber, $"Unsupported directive '{node.Name}'.");
    }

    private ParagraphDirectiveOptions ParseParagraphDirectiveOptions(MarkdownDirectiveNode node)
    {
        EnsureOnlyAllowedAttributes(
            node,
            ["left", "leftCm", "top", "topCm", "width", "widthCm", "height", "heightCm", "border", "padding", "paddingCm", "fontSize", "bold", "italic", "alignment"]);

        return new ParagraphDirectiveOptions(
            ParseNullableDoubleAttribute(node, "left", "leftCm"),
            ParseNullableDoubleAttribute(node, "top", "topCm"),
            ParseNullableDoubleAttribute(node, "width", "widthCm"),
            ParseNullableDoubleAttribute(node, "height", "heightCm"),
            ParseNullableBooleanAttribute(node, "border"),
            ParseNullableDoubleAttribute(node, "padding", "paddingCm"),
            ParseNullableDoubleAttribute(node, "fontSize"),
            ParseNullableBooleanAttribute(node, "bold"),
            ParseNullableBooleanAttribute(node, "italic"),
            ParseNullableStringAttribute(node, "alignment"));
    }

    private ImageDirectiveOptions ParseImageDirectiveOptions(MarkdownDirectiveNode node)
    {
        EnsureOnlyAllowedAttributes(
            node,
            ["path", "imagePath", "left", "leftCm", "top", "topCm", "width", "widthCm", "height", "heightCm", "keepAspectRatio", "alignment"]);

        if (!TryGetAttribute(node.Attributes, out var path, "path", "imagePath") || string.IsNullOrWhiteSpace(path))
        {
            throw CreateBindingException(node.LineNumber, "Directive 'image' requires a non-empty path attribute.");
        }

        if (!string.IsNullOrWhiteSpace(node.Body))
        {
            throw CreateBindingException(node.LineNumber, "Directive 'image' does not accept body content.");
        }

        return new ImageDirectiveOptions(
            path,
            ParseNullableDoubleAttribute(node, "left", "leftCm"),
            ParseNullableDoubleAttribute(node, "top", "topCm"),
            ParseNullableDoubleAttribute(node, "width", "widthCm"),
            ParseNullableDoubleAttribute(node, "height", "heightCm"),
            ParseNullableBooleanAttribute(node, "keepAspectRatio"),
            ParseNullableStringAttribute(node, "alignment"));
    }

    private SpacerDirectiveOptions ParseSpacerDirectiveOptions(MarkdownDirectiveNode node)
    {
        EnsureOnlyAllowedAttributes(node, ["spacingCm", "spacing"]);

        var spacing = ParseNullableDoubleAttribute(node, "spacingCm", "spacing");
        if (spacing is null)
        {
            throw CreateBindingException(node.LineNumber, "Directive 'spacer' requires spacingCm or spacing.");
        }

        if (!string.IsNullOrWhiteSpace(node.Body))
        {
            throw CreateBindingException(node.LineNumber, "Directive 'spacer' does not accept body content.");
        }

        return new SpacerDirectiveOptions(spacing.Value);
    }

    private TableDirectiveOptions ParseTableDirectiveOptions(MarkdownDirectiveNode node)
    {
        EnsureOnlyAllowedAttributes(node, ["rowsFrom", "zebra"]);

        if (!TryGetAttribute(node.Attributes, out var rowsFrom, "rowsFrom") || string.IsNullOrWhiteSpace(rowsFrom))
        {
            throw CreateBindingException(node.LineNumber, "Directive 'table' requires rowsFrom.");
        }

        if (node.TableTemplate is null)
        {
            throw CreateBindingException(node.LineNumber, "Directive 'table' body is invalid.");
        }

        if (node.TableTemplate.Cells.Count != node.TableTemplate.Columns.Count)
        {
            throw CreateBindingException(
                node.LineNumber,
                $"Table directive defines {node.TableTemplate.Columns.Count} columns but {node.TableTemplate.Cells.Count} cell templates.");
        }

        return new TableDirectiveOptions(
            rowsFrom,
            ParseNullableBooleanAttribute(node, "zebra"));
    }

    private bool EvaluateCondition(string conditionExpression, BindingContext context, int lineNumber)
    {
        var (path, negate) = ParseConditionExpression(conditionExpression, lineNumber);
        if (!TryResolvePath(path, context, out var resolved))
        {
            throw CreateBindingException(
                lineNumber,
                context.RecordIndex,
                $"Condition path '{path}' could not be resolved.");
        }

        var result = ConvertToBoolean(resolved, lineNumber, context.RecordIndex, path);
        return negate ? !result : result;
    }

    private static (string Path, bool Negate) ParseConditionExpression(string expression, int lineNumber)
    {
        var trimmed = expression.Trim();
        if (trimmed.Length == 0)
        {
            throw new InvalidOperationException($"Markdown template binding failed at line {lineNumber}: Condition is empty.");
        }

        if (trimmed.StartsWith("not ", StringComparison.OrdinalIgnoreCase))
        {
            var path = trimmed[4..].Trim();
            if (path.Length == 0)
            {
                throw new InvalidOperationException(
                    $"Markdown template binding failed at line {lineNumber}: Condition path is empty.");
            }

            return (path, true);
        }

        if (trimmed.StartsWith('!'))
        {
            var path = trimmed[1..].Trim();
            if (path.Length == 0)
            {
                throw new InvalidOperationException(
                    $"Markdown template binding failed at line {lineNumber}: Condition path is empty.");
            }

            return (path, true);
        }

        return (trimmed, false);
    }

    private void ValidateConditionExpression(string conditionExpression, int lineNumber)
    {
        _ = ParseConditionExpression(conditionExpression, lineNumber);
    }

    private bool ConvertToBoolean(
        System.Text.Json.JsonElement resolved,
        int lineNumber,
        int? recordIndex,
        string sourcePath)
    {
        switch (resolved.ValueKind)
        {
            case System.Text.Json.JsonValueKind.True:
                return true;
            case System.Text.Json.JsonValueKind.False:
                return false;
            case System.Text.Json.JsonValueKind.Null:
            case System.Text.Json.JsonValueKind.Undefined:
                return false;
            case System.Text.Json.JsonValueKind.String:
            {
                var raw = resolved.GetString();
                if (bool.TryParse(raw, out var parsed))
                {
                    return parsed;
                }

                throw CreateBindingException(
                    lineNumber,
                    recordIndex,
                    $"Condition path '{sourcePath}' must resolve to a boolean value.");
            }
            case System.Text.Json.JsonValueKind.Number:
                if (resolved.TryGetDecimal(out var decimalValue))
                {
                    return decimalValue != 0;
                }

                return true;
            default:
                throw CreateBindingException(
                    lineNumber,
                    recordIndex,
                    $"Condition path '{sourcePath}' must resolve to a primitive value.");
        }
    }

    private string Interpolate(string input, BindingContext context, int lineNumber)
    {
        return PlaceholderPattern().Replace(input, match =>
        {
            var path = match.Groups[1].Value;
            if (!TryResolvePath(path, context, out var resolved))
            {
                throw CreateBindingException(
                    lineNumber,
                    context.RecordIndex,
                    $"Field '{path}' could not be resolved.");
            }

            return ConvertToString(resolved, lineNumber, context.RecordIndex, path);
        });
    }

    private string ConvertToString(
        System.Text.Json.JsonElement resolved,
        int lineNumber,
        int? recordIndex,
        string sourcePath)
    {
        switch (resolved.ValueKind)
        {
            case System.Text.Json.JsonValueKind.String:
                return resolved.GetString() ?? string.Empty;
            case System.Text.Json.JsonValueKind.Number:
            case System.Text.Json.JsonValueKind.True:
            case System.Text.Json.JsonValueKind.False:
                return resolved.GetRawText();
            case System.Text.Json.JsonValueKind.Null:
            case System.Text.Json.JsonValueKind.Undefined:
                return string.Empty;
            default:
                throw CreateBindingException(
                    lineNumber,
                    recordIndex,
                    $"Field '{sourcePath}' resolves to an unsupported value type '{resolved.ValueKind}'.");
        }
    }

    private bool TryResolvePath(string path, BindingContext context, out System.Text.Json.JsonElement resolved)
    {
        var effectivePath = path.StartsWith("record.", StringComparison.OrdinalIgnoreCase)
            ? path["record.".Length..]
            : path;

        if (context.Local is System.Text.Json.JsonElement local &&
            TryResolveFromElement(local, effectivePath, out resolved))
        {
            return true;
        }

        return TryResolveFromElement(context.Root, effectivePath, out resolved);
    }

    private static bool TryResolveFromElement(
        System.Text.Json.JsonElement source,
        string path,
        out System.Text.Json.JsonElement resolved)
    {
        resolved = source;

        var segments = path.Split('.', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (segments.Length == 0)
        {
            return false;
        }

        foreach (var segment in segments)
        {
            if (resolved.ValueKind == System.Text.Json.JsonValueKind.Object)
            {
                if (!TryGetPropertyCaseInsensitive(resolved, segment, out resolved))
                {
                    return false;
                }

                continue;
            }

            if (resolved.ValueKind == System.Text.Json.JsonValueKind.Array &&
                int.TryParse(segment, NumberStyles.Integer, CultureInfo.InvariantCulture, out var index))
            {
                if (index < 0 || index >= resolved.GetArrayLength())
                {
                    return false;
                }

                resolved = resolved[index];
                continue;
            }

            return false;
        }

        return true;
    }

    private static bool TryGetPropertyCaseInsensitive(
        System.Text.Json.JsonElement element,
        string propertyName,
        out System.Text.Json.JsonElement value)
    {
        foreach (var property in element.EnumerateObject())
        {
            if (property.NameEquals(propertyName) ||
                property.Name.Equals(propertyName, StringComparison.OrdinalIgnoreCase))
            {
                value = property.Value;
                return true;
            }
        }

        value = default;
        return false;
    }

    private void EnsureOnlyAllowedAttributes(MarkdownDirectiveNode node, IReadOnlyCollection<string> allowedAttributes)
    {
        foreach (var key in node.Attributes.Keys)
        {
            if (!allowedAttributes.Contains(key, StringComparer.OrdinalIgnoreCase))
            {
                var allowed = string.Join(", ", allowedAttributes);
                throw CreateBindingException(
                    node.LineNumber,
                    $"Directive '{node.Name}' does not support attribute '{key}'. Allowed: {allowed}.");
            }
        }
    }

    private static string NormalizeDirectiveBody(string body)
    {
        var lines = body
            .Replace("\r\n", "\n", StringComparison.Ordinal)
            .Replace('\r', '\n')
            .Split('\n')
            .ToList();

        while (lines.Count != 0 && string.IsNullOrWhiteSpace(lines[0]))
        {
            lines.RemoveAt(0);
        }

        while (lines.Count != 0 && string.IsNullOrWhiteSpace(lines[^1]))
        {
            lines.RemoveAt(lines.Count - 1);
        }

        if (lines.Count == 0)
        {
            return string.Empty;
        }

        var minIndent = lines
            .Where(line => !string.IsNullOrWhiteSpace(line))
            .Select(line => line.Length - line.TrimStart(' ').Length)
            .DefaultIfEmpty(0)
            .Min();

        var normalized = lines.Select(line =>
            line.Length >= minIndent ? line[minIndent..].TrimEnd() : line.TrimEnd());
        return string.Join("\n", normalized);
    }

    private double? ParseNullableDoubleAttribute(MarkdownDirectiveNode node, params string[] names)
    {
        if (!TryGetAttribute(node.Attributes, out var value, names))
        {
            return null;
        }

        if (!double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var number))
        {
            var label = string.Join("/", names);
            throw CreateBindingException(node.LineNumber, $"Directive '{node.Name}' attribute '{label}' must be numeric.");
        }

        return number;
    }

    private bool? ParseNullableBooleanAttribute(MarkdownDirectiveNode node, params string[] names)
    {
        if (!TryGetAttribute(node.Attributes, out var value, names))
        {
            return null;
        }

        if (!bool.TryParse(value, out var parsed))
        {
            var label = string.Join("/", names);
            throw CreateBindingException(node.LineNumber, $"Directive '{node.Name}' attribute '{label}' must be true or false.");
        }

        return parsed;
    }

    private static string? ParseNullableStringAttribute(MarkdownDirectiveNode node, params string[] names)
    {
        return TryGetAttribute(node.Attributes, out var value, names) ? value : null;
    }

    private static bool TryGetAttribute(
        IReadOnlyDictionary<string, string> attributes,
        out string value,
        params string[] names)
    {
        foreach (var name in names)
        {
            if (attributes.TryGetValue(name, out var resolved))
            {
                value = resolved ?? string.Empty;
                return true;
            }
        }

        value = string.Empty;
        return false;
    }

    private static DocumentPageSpec? ClonePage(DocumentPageSpec? page)
    {
        if (page is null)
        {
            return null;
        }

        return new DocumentPageSpec
        {
            Size = page.Size,
            MarginTopCm = page.MarginTopCm,
            MarginBottomCm = page.MarginBottomCm,
            MarginLeftCm = page.MarginLeftCm,
            MarginRightCm = page.MarginRightCm
        };
    }

    private static DocumentThemeSpec? CloneTheme(DocumentThemeSpec? theme)
    {
        if (theme is null)
        {
            return null;
        }

        return new DocumentThemeSpec
        {
            FontName = theme.FontName,
            FontSize = theme.FontSize,
            AccentColor = theme.AccentColor,
            HeaderText = theme.HeaderText,
            FooterText = theme.FooterText
        };
    }

    private InvalidOperationException CreateBindingException(int lineNumber, string message)
    {
        return CreateBindingException(lineNumber, null, message);
    }

    private InvalidOperationException CreateBindingException(int lineNumber, int? recordIndex, string message)
    {
        var templateLabel = string.IsNullOrWhiteSpace(_templateName) ? "template" : $"'{_templateName}'";
        var recordText = recordIndex.HasValue ? $" for record {recordIndex.Value + 1}" : string.Empty;
        return new InvalidOperationException(
            $"Markdown template binding failed in {templateLabel} at line {lineNumber}{recordText}: {message}");
    }

    [GeneratedRegex(@"\{\{\s*([A-Za-z0-9_.-]+)\s*\}\}", RegexOptions.CultureInvariant)]
    private static partial Regex PlaceholderPattern();

    private readonly record struct BindingContext(
        System.Text.Json.JsonElement Root,
        System.Text.Json.JsonElement? Local,
        int RecordIndex);

    private readonly record struct ParagraphDirectiveOptions(
        double? LeftCm,
        double? TopCm,
        double? WidthCm,
        double? HeightCm,
        bool? Border,
        double? PaddingCm,
        double? FontSize,
        bool? Bold,
        bool? Italic,
        string? Alignment);

    private readonly record struct ImageDirectiveOptions(
        string Path,
        double? LeftCm,
        double? TopCm,
        double? WidthCm,
        double? HeightCm,
        bool? KeepAspectRatio,
        string? Alignment);

    private readonly record struct SpacerDirectiveOptions(double SpacingCm);

    private readonly record struct TableDirectiveOptions(string RowsFrom, bool? Zebra);
}
