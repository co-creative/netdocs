using System.Globalization;
using Net.Code.Pdf.Templating.Abstractions;
using Net.Code.Pdf.Templating.Models;

namespace Net.Code.Pdf.Templating.Services;

internal static class MarkdownTemplateParser
{
    /// <summary>The deepest nesting of blocks (<c>:::if</c>) a template may have; deeper would risk the stack.</summary>
    public const int MaxNestingDepth = 64;

    // commonMarkBody: read the body as CommonMark (MarkdownBodyCompiler); a switch until inline rendering is complete.
    public static MarkdownTemplateDefinition Parse(string templateContent, string? templateName, bool commonMarkBody = false)
    {
        ArgumentNullException.ThrowIfNull(templateContent);

        if (string.IsNullOrWhiteSpace(templateContent))
        {
            throw CreateParseException(templateName, 1, "The template is empty.");
        }

        var normalized = templateContent
            .Replace("\r\n", "\n", StringComparison.Ordinal)
            .Replace('\r', '\n');
        var rawLines = normalized.Split('\n');

        if (rawLines.Length != 0 && rawLines[0].Length != 0 && rawLines[0][0] == '\uFEFF')
        {
            rawLines[0] = rawLines[0][1..];
        }

        var lines = rawLines
            .Select((text, index) => new TemplateLine(text, index + 1))
            .ToArray();

        var frontMatter = ParseFrontMatter(lines, templateName);

        var bodyLines = lines.Skip(frontMatter.BodyStartIndex).ToArray();
        List<MarkdownTemplateNode> nodes;
        if (commonMarkBody)
        {
            nodes = MarkdownBodyCompiler.Compile(
                string.Join('\n', bodyLines.Select(line => line.Text)),
                frontMatter.BodyStartIndex + 1,
                templateName);
        }
        else
        {
            var cursor = 0;
            nodes = ParseNodes(bodyLines, ref cursor, stopOnDirectiveClose: false, templateName, depth: 0);

            if (cursor != bodyLines.Length)
            {
                var line = bodyLines[cursor].LineNumber;
                throw CreateParseException(templateName, line, "Unexpected trailing content.");
            }
        }

        return new MarkdownTemplateDefinition
        {
            DocumentTitleTemplate = frontMatter.DocumentTitleTemplate,
            DocumentTitleLine = frontMatter.Lines.GetValueOrDefault("documenttitle", 1),
            Page = frontMatter.Page,
            Theme = frontMatter.Theme,
            Fonts = frontMatter.Fonts,
            Culture = frontMatter.Culture,
            Conformance = frontMatter.Conformance,
            DefaultParagraphAlignment = frontMatter.DefaultParagraphAlignment,
            FrontMatterLines = frontMatter.Lines,
            Nodes = nodes
        };
    }

    private static FrontMatter ParseFrontMatter(IReadOnlyList<TemplateLine> lines, string? templateName)
    {
        if (lines.Count == 0 || !lines[0].Text.Equals("---", StringComparison.Ordinal))
        {
            return new FrontMatter(null, null, null, [], null, null, null, new Dictionary<string, int>(), 0);
        }

        var closingIndex = -1;
        for (var i = 1; i < lines.Count; i++)
        {
            if (lines[i].Text.Equals("---", StringComparison.Ordinal))
            {
                closingIndex = i;
                break;
            }
        }

        if (closingIndex < 0)
        {
            throw CreateParseException(
                templateName,
                lines[0].LineNumber,
                "Front matter is missing a closing '---' delimiter.");
        }

        string? documentTitleTemplate = null;
        PageDraft? page = null;
        ThemeDraft? theme = null;
        var fonts = new List<FontFamilyDraft>();
        string? defaultParagraphAlignment = null;
        CultureInfo? culture = null;
        PdfConformance? conformance = null;

        // Line of every key and section (lower-case dotted path), so validation errors can point at their line.
        var keyLines = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var sectionStack = new List<(int Indent, string Name)>();

        for (var i = 1; i < closingIndex; i++)
        {
            var line = lines[i];
            var raw = line.Text;

            if (string.IsNullOrWhiteSpace(raw))
            {
                continue;
            }

            if (raw.Contains('\t'))
            {
                throw CreateParseException(templateName, line.LineNumber, "Tabs are not supported in front matter.");
            }

            var indent = CountLeadingSpaces(raw);
            var trimmed = raw[indent..].Trim();

            if (trimmed.Length == 0 || trimmed.StartsWith('#'))
            {
                continue;
            }

            while (sectionStack.Count != 0 && sectionStack[^1].Indent >= indent)
            {
                sectionStack.RemoveAt(sectionStack.Count - 1);
            }

            if (trimmed.EndsWith(':'))
            {
                var sectionName = trimmed[..^1].Trim();
                if (sectionName.Length == 0)
                {
                    throw CreateParseException(templateName, line.LineNumber, "Front matter section name is empty.");
                }

                sectionStack.Add((indent, sectionName));
                ValidateFrontMatterSection(sectionStack, line.LineNumber, templateName);
                keyLines.TryAdd(KeyPath(sectionStack.Select(item => item.Name)), line.LineNumber);
                if (IsFontsSection(sectionStack) && sectionStack.Count == 2)
                {
                    GetOrAddFontFamily(fonts, ParseYamlScalar(sectionName));
                }

                continue;
            }

            var separatorIndex = trimmed.IndexOf(':');
            if (separatorIndex <= 0)
            {
                throw CreateParseException(
                    templateName,
                    line.LineNumber,
                    "Front matter entries must follow 'key: value' format.");
            }

            var key = trimmed[..separatorIndex].Trim();
            var rawValue = trimmed[(separatorIndex + 1)..].Trim();
            if (key.Length == 0)
            {
                throw CreateParseException(templateName, line.LineNumber, "Front matter key is empty.");
            }

            var fullPath = sectionStack.Select(item => item.Name).Append(key).ToArray();
            keyLines.TryAdd(KeyPath(fullPath), line.LineNumber);

            if (IsFontsSection(sectionStack))
            {
                ApplyFontValue(sectionStack, key, rawValue, line.LineNumber, templateName, fonts);
                continue;
            }

            if (fullPath.Length == 1 && key.Equals("culture", StringComparison.OrdinalIgnoreCase))
            {
                culture = ParseCulture(ParseYamlScalar(rawValue), line.LineNumber, templateName);
                continue;
            }

            if (fullPath.Length == 1 && key.Equals("conformance", StringComparison.OrdinalIgnoreCase))
            {
                conformance = ParseConformance(ParseYamlScalar(rawValue), line.LineNumber, templateName);
                continue;
            }

            ApplyFrontMatterValue(
                fullPath,
                rawValue,
                line.LineNumber,
                templateName,
                ref documentTitleTemplate,
                ref page,
                ref theme,
                ref defaultParagraphAlignment);
        }

        var pageSpec = page?.ToSpec();
        var themeSpec = theme?.ToSpec();
        var fontSpecs = fonts.Select(font => font.ToSpec()).ToArray();

        return new FrontMatter(
            documentTitleTemplate,
            pageSpec,
            themeSpec,
            fontSpecs,
            culture,
            conformance,
            defaultParagraphAlignment,
            keyLines,
            closingIndex + 1);
    }

    /// <summary>The dotted, unquoted path of a front matter key, as validation messages name it.</summary>
    private static string KeyPath(IEnumerable<string> segments)
    {
        return string.Join(".", segments.Select(ParseYamlScalar));
    }

    private static CultureInfo ParseCulture(string name, int lineNumber, string? templateName)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            throw CreateParseException(templateName, lineNumber, "culture is empty; use an IETF tag such as nl-BE.");
        }

        try
        {
            return CultureInfo.GetCultureInfo(name.Trim(), predefinedOnly: true);
        }
        catch (CultureNotFoundException)
        {
            throw CreateParseException(
                templateName,
                lineNumber,
                $"culture '{name}' is not a known culture; use an IETF tag such as nl-BE (and don't run with " +
                "invariant globalization).");
        }
    }

    private static PdfConformance ParseConformance(string name, int lineNumber, string? templateName)
    {
        if (PdfConformanceNames.TryParse(name, out var conformance))
        {
            return conformance;
        }

        throw CreateParseException(
            templateName,
            lineNumber,
            $"conformance '{name}' is not a known conformance level; use one of {PdfConformanceNames.AcceptedNames}.");
    }

    private static bool IsFontsSection(IReadOnlyList<(int Indent, string Name)> sectionStack)
    {
        return sectionStack.Count != 0 && sectionStack[0].Name.Equals("fonts", StringComparison.OrdinalIgnoreCase);
    }

    private static FontFamilyDraft GetOrAddFontFamily(List<FontFamilyDraft> fonts, string name)
    {
        var existing = fonts.Find(font => font.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
        if (existing is not null)
        {
            return existing;
        }

        var draft = new FontFamilyDraft(name);
        fonts.Add(draft);
        return draft;
    }

    private static void ApplyFontValue(
        IReadOnlyList<(int Indent, string Name)> sectionStack,
        string key,
        string rawValue,
        int lineNumber,
        string? templateName,
        List<FontFamilyDraft> fonts)
    {
        if (sectionStack.Count != 2)
        {
            throw CreateParseException(
                templateName,
                lineNumber,
                "Font declarations must be nested as 'fonts:', then '<family name>:', then 'regular: <file.ttf>' " +
                "(and optionally bold, italic, boldItalic).");
        }

        var family = GetOrAddFontFamily(fonts, ParseYamlScalar(sectionStack[1].Name));
        var path = ParseYamlScalar(rawValue);

        switch (key.ToLowerInvariant())
        {
            case "regular":
                family.Regular = path;
                return;
            case "bold":
                family.Bold = path;
                return;
            case "italic":
                family.Italic = path;
                return;
            case "bolditalic":
                family.BoldItalic = path;
                return;
            default:
                throw CreateParseException(
                    templateName,
                    lineNumber,
                    $"Unsupported font style '{key}' for font family '{family.Name}'. " +
                    "Allowed: regular, bold, italic, boldItalic.");
        }
    }

    private static List<MarkdownTemplateNode> ParseNodes(
        IReadOnlyList<TemplateLine> lines,
        ref int cursor,
        bool stopOnDirectiveClose,
        string? templateName,
        int depth)
    {
        var nodes = new List<MarkdownTemplateNode>();
        var paragraphLines = new List<TemplateLine>();

        void FlushParagraph()
        {
            if (paragraphLines.Count == 0)
            {
                return;
            }

            var lineNumber = paragraphLines[0].LineNumber;
            var text = CollapseMarkdownParagraph(paragraphLines.Select(line => line.Text));
            if (!string.IsNullOrWhiteSpace(text))
            {
                nodes.Add(new MarkdownParagraphNode(lineNumber, text));
            }

            paragraphLines.Clear();
        }

        while (cursor < lines.Count)
        {
            var line = lines[cursor];
            var trimmed = line.Text.Trim();

            if (trimmed.Equals(":::", StringComparison.Ordinal))
            {
                FlushParagraph();

                if (!stopOnDirectiveClose)
                {
                    throw CreateParseException(templateName, line.LineNumber, "Unexpected directive closing token.");
                }

                cursor++;
                return nodes;
            }

            if (trimmed.StartsWith(":::", StringComparison.Ordinal))
            {
                FlushParagraph();
                var directive = ParseDirective(lines, ref cursor, templateName, depth);
                nodes.Add(directive);
                continue;
            }

            if (TryParseHeading(line.Text, out var level, out var headingText))
            {
                FlushParagraph();
                nodes.Add(new MarkdownHeadingNode(line.LineNumber, level, headingText));
                cursor++;
                continue;
            }

            if (trimmed.Length == 0)
            {
                FlushParagraph();
                cursor++;
                continue;
            }

            paragraphLines.Add(line);
            cursor++;
        }

        FlushParagraph();

        if (stopOnDirectiveClose)
        {
            var lineNumber = lines.Count == 0 ? 1 : lines[^1].LineNumber;
            throw CreateParseException(templateName, lineNumber, "Missing closing ':::' for directive block.");
        }

        return nodes;
    }

    private static MarkdownTemplateNode ParseDirective(
        IReadOnlyList<TemplateLine> lines,
        ref int cursor,
        string? templateName,
        int depth)
    {
        var line = lines[cursor];
        var payload = line.Text.Trim()[3..].Trim();
        if (payload.Length == 0)
        {
            throw CreateParseException(templateName, line.LineNumber, "Directive name is missing.");
        }

        var separatorIndex = payload.IndexOfAny([' ', '\t']);
        var name = separatorIndex < 0 ? payload : payload[..separatorIndex];
        var attributesRaw = separatorIndex < 0 ? string.Empty : payload[(separatorIndex + 1)..];
        var directiveName = name.ToLowerInvariant();

        var attributes = ParseDirectiveAttributes(attributesRaw, line.LineNumber, templateName);
        cursor++;

        if (directiveName.Equals("if", StringComparison.Ordinal))
        {
            var condition = ParseIfCondition(attributes, line.LineNumber, templateName);
            if (depth >= MaxNestingDepth)
            {
                throw CreateParseException(
                    templateName,
                    line.LineNumber,
                    $"Blocks are nested more than {MaxNestingDepth} levels deep.");
            }

            var childNodes = ParseNodes(lines, ref cursor, stopOnDirectiveClose: true, templateName, depth + 1);
            return new MarkdownIfNode(line.LineNumber, condition, childNodes);
        }

        EnsureSupportedDirectiveName(directiveName, line.LineNumber, templateName);
        var bodyLines = new List<TemplateLine>();
        var foundClosing = false;
        while (cursor < lines.Count)
        {
            var current = lines[cursor];
            if (current.Text.Trim().Equals(":::", StringComparison.Ordinal))
            {
                foundClosing = true;
                cursor++;
                break;
            }

            bodyLines.Add(current);
            cursor++;
        }

        if (!foundClosing)
        {
            throw CreateParseException(
                templateName,
                line.LineNumber,
                $"Directive '{directiveName}' is missing a closing ':::' token.");
        }

        return CreateDirective(line.LineNumber, directiveName, attributes, bodyLines, templateName);
    }

    /// <summary>The condition of a <c>:::if</c>, which is its only attribute.</summary>
    internal static string ParseIfCondition(IReadOnlyDictionary<string, string> attributes, int lineNumber, string? templateName)
    {
        EnsureOnlyAllowedDirectiveAttributes("if", attributes, ["condition"], lineNumber, templateName);
        if (!attributes.TryGetValue("condition", out var condition) || string.IsNullOrWhiteSpace(condition))
        {
            throw CreateParseException(templateName, lineNumber, "Directive 'if' requires a non-empty condition attribute.");
        }

        return condition.Trim();
    }

    /// <summary>A directive other than <c>:::if</c>, from its lowercased name, attributes and body lines.</summary>
    internal static MarkdownDirectiveNode CreateDirective(
        int lineNumber,
        string directiveName,
        IReadOnlyDictionary<string, string> attributes,
        IReadOnlyList<TemplateLine> bodyLines,
        string? templateName)
    {
        EnsureSupportedDirectiveName(directiveName, lineNumber, templateName);
        var body = string.Join("\n", bodyLines.Select(item => item.Text));
        var tableTemplate = directiveName.Equals("table", StringComparison.Ordinal)
            ? ParseTableTemplate(bodyLines, lineNumber, templateName)
            : null;
        return new MarkdownDirectiveNode(lineNumber, directiveName, attributes, body, tableTemplate);
    }

    private static MarkdownTableTemplate ParseTableTemplate(
        IReadOnlyList<TemplateLine> bodyLines,
        int directiveLineNumber,
        string? templateName)
    {
        var columns = new List<TableColumnDraft>();
        var cells = new List<string>();
        TableSection section = TableSection.None;
        TableColumnDraft? currentColumn = null;

        foreach (var line in bodyLines)
        {
            var trimmed = line.Text.Trim();
            if (trimmed.Length == 0)
            {
                continue;
            }

            if (trimmed.Equals("columns:", StringComparison.OrdinalIgnoreCase))
            {
                section = TableSection.Columns;
                currentColumn = null;
                continue;
            }

            if (trimmed.Equals("cells:", StringComparison.OrdinalIgnoreCase))
            {
                section = TableSection.Cells;
                currentColumn = null;
                continue;
            }

            if (section == TableSection.None)
            {
                throw CreateParseException(
                    templateName,
                    line.LineNumber,
                    "Table body must start with 'columns:' and 'cells:' sections.");
            }

            if (section == TableSection.Columns)
            {
                if (trimmed.StartsWith("- ", StringComparison.Ordinal))
                {
                    currentColumn = new TableColumnDraft(line.LineNumber);
                    columns.Add(currentColumn);

                    var remainder = trimmed[2..].Trim();
                    if (remainder.Length != 0)
                    {
                        ApplyTableColumnProperty(currentColumn, remainder, line.LineNumber, templateName);
                    }

                    continue;
                }

                if (currentColumn is null)
                {
                    throw CreateParseException(
                        templateName,
                        line.LineNumber,
                        "Table column properties must follow a '- ' column entry.");
                }

                ApplyTableColumnProperty(currentColumn, trimmed, line.LineNumber, templateName);
                continue;
            }

            if (!trimmed.StartsWith("- ", StringComparison.Ordinal))
            {
                throw CreateParseException(templateName, line.LineNumber, "Table cells must be declared as list items.");
            }

            var rawCell = trimmed[2..].Trim();
            if (rawCell.Length == 0)
            {
                throw CreateParseException(templateName, line.LineNumber, "Table cell template cannot be empty.");
            }

            cells.Add(ParseYamlScalar(rawCell));
        }

        if (columns.Count == 0)
        {
            throw CreateParseException(
                templateName,
                directiveLineNumber,
                "Table directive must declare at least one column in the 'columns:' section.");
        }

        if (cells.Count == 0)
        {
            throw CreateParseException(
                templateName,
                directiveLineNumber,
                "Table directive must declare at least one cell template in the 'cells:' section.");
        }

        // Headers are optional here: a table with header=false doesn't need them, which the compiler checks.
        var finalizedColumns = columns
            .Select(column => new MarkdownTableColumnTemplate(
                column.Header,
                column.Align,
                column.WidthCm,
                column.LineNumber))
            .ToArray();

        return new MarkdownTableTemplate(finalizedColumns, cells);
    }

    private static void ApplyTableColumnProperty(
        TableColumnDraft column,
        string expression,
        int lineNumber,
        string? templateName)
    {
        var separatorIndex = expression.IndexOf(':');
        if (separatorIndex <= 0)
        {
            throw CreateParseException(templateName, lineNumber, "Table column entries must use 'key: value' syntax.");
        }

        var key = expression[..separatorIndex].Trim();
        var rawValue = expression[(separatorIndex + 1)..].Trim();
        if (key.Length == 0)
        {
            throw CreateParseException(templateName, lineNumber, "Table column key is empty.");
        }

        var value = ParseYamlScalar(rawValue);

        if (key.Equals("header", StringComparison.OrdinalIgnoreCase))
        {
            column.Header = value;
            return;
        }

        if (key.Equals("align", StringComparison.OrdinalIgnoreCase))
        {
            column.Align = value;
            return;
        }

        if (key.Equals("widthCm", StringComparison.OrdinalIgnoreCase))
        {
            if (!double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var width))
            {
                throw CreateParseException(templateName, lineNumber, "Table column widthCm must be a number.");
            }

            column.WidthCm = width;
            return;
        }

        throw CreateParseException(
            templateName,
            lineNumber,
            $"Unsupported table column property '{key}'. Supported keys: header, align, widthCm.");
    }

    internal static Dictionary<string, string> ParseDirectiveAttributes(
        string raw,
        int lineNumber,
        string? templateName)
    {
        var attributes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var index = 0;

        while (index < raw.Length)
        {
            while (index < raw.Length && char.IsWhiteSpace(raw[index]))
            {
                index++;
            }

            if (index >= raw.Length)
            {
                break;
            }

            var keyStart = index;
            while (index < raw.Length && (char.IsLetterOrDigit(raw[index]) || raw[index] is '_' or '-'))
            {
                index++;
            }

            if (index == keyStart)
            {
                throw CreateParseException(
                    templateName,
                    lineNumber,
                    "Directive attributes must use 'key=value' syntax.");
            }

            var key = raw[keyStart..index];

            if (index >= raw.Length || raw[index] != '=')
            {
                throw CreateParseException(
                    templateName,
                    lineNumber,
                    $"Directive attribute '{key}' is missing '='.");
            }

            index++;
            if (index >= raw.Length)
            {
                throw CreateParseException(
                    templateName,
                    lineNumber,
                    $"Directive attribute '{key}' is missing a value.");
            }

            string value;
            if (raw[index] is '"' or '\'')
            {
                var quote = raw[index];
                index++;
                var valueStart = index;
                var escaped = false;

                while (index < raw.Length)
                {
                    var current = raw[index];
                    if (!escaped && current == quote)
                    {
                        break;
                    }

                    escaped = current == '\\' && !escaped;
                    if (current != '\\')
                    {
                        escaped = false;
                    }

                    index++;
                }

                if (index >= raw.Length || raw[index] != quote)
                {
                    throw CreateParseException(
                        templateName,
                        lineNumber,
                        $"Directive attribute '{key}' has an unterminated quoted value.");
                }

                value = raw[valueStart..index];
                value = value.Replace($"\\{quote}", quote.ToString(), StringComparison.Ordinal)
                    .Replace("\\\\", "\\", StringComparison.Ordinal);
                index++;
            }
            else
            {
                var valueStart = index;
                while (index < raw.Length && !char.IsWhiteSpace(raw[index]))
                {
                    index++;
                }

                value = raw[valueStart..index];
            }

            if (!attributes.TryAdd(key, value))
            {
                throw CreateParseException(
                    templateName,
                    lineNumber,
                    $"Directive attribute '{key}' is specified more than once.");
            }
        }

        return attributes;
    }

    private static void EnsureSupportedDirectiveName(string name, int lineNumber, string? templateName)
    {
        if (name.Equals("paragraph", StringComparison.Ordinal) ||
            name.Equals("image", StringComparison.Ordinal) ||
            name.Equals("spacer", StringComparison.Ordinal) ||
            name.Equals("divider", StringComparison.Ordinal) ||
            name.Equals("pagebreak", StringComparison.Ordinal) ||
            name.Equals("table", StringComparison.Ordinal))
        {
            return;
        }

        throw CreateParseException(
            templateName,
            lineNumber,
            $"Unsupported directive '{name}'. Supported directives: paragraph, image, spacer, divider, pageBreak, table, if.");
    }

    private static void EnsureOnlyAllowedDirectiveAttributes(
        string directiveName,
        IReadOnlyDictionary<string, string> attributes,
        IReadOnlyCollection<string> allowedAttributes,
        int lineNumber,
        string? templateName)
    {
        foreach (var key in attributes.Keys)
        {
            if (!allowedAttributes.Contains(key, StringComparer.OrdinalIgnoreCase))
            {
                var allowedList = string.Join(", ", allowedAttributes);
                throw CreateParseException(
                    templateName,
                    lineNumber,
                    $"Directive '{directiveName}' does not support attribute '{key}'. Allowed: {allowedList}.");
            }
        }
    }

    private static void ValidateFrontMatterSection(
        IReadOnlyList<(int Indent, string Name)> sectionStack,
        int lineNumber,
        string? templateName)
    {
        if (IsFontsSection(sectionStack) && sectionStack.Count <= 2)
        {
            return;
        }

        var path = string.Join(".", sectionStack.Select(section => section.Name));
        if (path.Equals("page", StringComparison.OrdinalIgnoreCase) ||
            path.Equals("theme", StringComparison.OrdinalIgnoreCase) ||
            path.Equals("defaults", StringComparison.OrdinalIgnoreCase) ||
            path.Equals("defaults.paragraph", StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        throw CreateParseException(
            templateName,
            lineNumber,
            $"Unsupported front matter section '{path}'.");
    }

    private static void ApplyFrontMatterValue(
        IEnumerable<string> fullPathSegments,
        string rawValue,
        int lineNumber,
        string? templateName,
        ref string? documentTitleTemplate,
        ref PageDraft? page,
        ref ThemeDraft? theme,
        ref string? defaultParagraphAlignment)
    {
        var fullPath = string.Join(".", fullPathSegments);

        switch (fullPath.ToLowerInvariant())
        {
            case "documenttitle":
                documentTitleTemplate = ParseYamlScalar(rawValue);
                return;

            case "page.size":
                page ??= new PageDraft();
                page.Size = ParseYamlScalar(rawValue);
                return;

            case "page.marginscm":
            {
                var values = ParseYamlNumberArray(rawValue, lineNumber, templateName, expectedCount: 4);
                page ??= new PageDraft();
                page.MarginTopCm = values[0];
                page.MarginLeftCm = values[1];
                page.MarginBottomCm = values[2];
                page.MarginRightCm = values[3];
                return;
            }

            case "page.margintopcm":
                page ??= new PageDraft();
                page.MarginTopCm = ParseYamlDouble(rawValue, lineNumber, templateName, fullPath);
                return;

            case "page.marginbottomcm":
                page ??= new PageDraft();
                page.MarginBottomCm = ParseYamlDouble(rawValue, lineNumber, templateName, fullPath);
                return;

            case "page.marginleftcm":
                page ??= new PageDraft();
                page.MarginLeftCm = ParseYamlDouble(rawValue, lineNumber, templateName, fullPath);
                return;

            case "page.marginrightcm":
                page ??= new PageDraft();
                page.MarginRightCm = ParseYamlDouble(rawValue, lineNumber, templateName, fullPath);
                return;

            case "theme.fontname":
                theme ??= new ThemeDraft();
                theme.FontName = ParseYamlScalar(rawValue);
                return;

            case "theme.codefontname":
                theme ??= new ThemeDraft();
                theme.CodeFontName = ParseYamlScalar(rawValue);
                return;

            case "theme.fontsize":
                theme ??= new ThemeDraft();
                theme.FontSize = ParseYamlDouble(rawValue, lineNumber, templateName, fullPath);
                return;

            case "theme.accentcolor":
                theme ??= new ThemeDraft();
                theme.AccentColor = ParseYamlScalar(rawValue);
                return;

            case "theme.headertext":
                theme ??= new ThemeDraft();
                theme.HeaderText = ParseYamlScalar(rawValue);
                return;

            case "theme.footertext":
                theme ??= new ThemeDraft();
                theme.FooterText = ParseYamlScalar(rawValue);
                return;

            case "theme.pagenumbertext":
                theme ??= new ThemeDraft();
                theme.PageNumberText = ParseYamlScalar(rawValue);
                return;

            case "defaults.paragraph.alignment":
                defaultParagraphAlignment = ParseYamlScalar(rawValue);
                return;

            default:
                throw CreateParseException(
                    templateName,
                    lineNumber,
                    $"Unsupported front matter key '{fullPath}'.");
        }
    }

    private static bool TryParseHeading(string line, out int level, out string text)
    {
        level = 0;
        text = string.Empty;

        var trimmed = line.TrimStart();
        if (!trimmed.StartsWith('#'))
        {
            return false;
        }

        var hashCount = 0;
        while (hashCount < trimmed.Length && trimmed[hashCount] == '#')
        {
            hashCount++;
        }

        if (hashCount == 0 || hashCount >= trimmed.Length || trimmed[hashCount] != ' ')
        {
            return false;
        }

        level = hashCount;
        text = trimmed[(hashCount + 1)..].Trim();
        return true;
    }

    private static double[] ParseYamlNumberArray(
        string rawValue,
        int lineNumber,
        string? templateName,
        int expectedCount)
    {
        var trimmed = rawValue.Trim();
        if (trimmed.Length < 2 || trimmed[0] != '[' || trimmed[^1] != ']')
        {
            throw CreateParseException(
                templateName,
                lineNumber,
                "Array values must use '[value1, value2, ...]' syntax.");
        }

        var inner = trimmed[1..^1].Trim();
        if (inner.Length == 0)
        {
            throw CreateParseException(templateName, lineNumber, "Array value cannot be empty.");
        }

        var parts = inner.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length != expectedCount)
        {
            throw CreateParseException(
                templateName,
                lineNumber,
                $"Expected {expectedCount} array values but found {parts.Length}.");
        }

        var values = new double[expectedCount];
        for (var i = 0; i < parts.Length; i++)
        {
            if (!double.TryParse(parts[i], NumberStyles.Float, CultureInfo.InvariantCulture, out values[i]))
            {
                throw CreateParseException(
                    templateName,
                    lineNumber,
                    $"Array value '{parts[i]}' is not a valid number.");
            }
        }

        return values;
    }

    private static double ParseYamlDouble(string rawValue, int lineNumber, string? templateName, string keyName)
    {
        var value = ParseYamlScalar(rawValue);
        if (!double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var number))
        {
            throw CreateParseException(
                templateName,
                lineNumber,
                $"Front matter key '{keyName}' expects a numeric value.");
        }

        return number;
    }

    private static string ParseYamlScalar(string rawValue)
    {
        var trimmed = rawValue.Trim();
        if (trimmed.Length >= 2 &&
            ((trimmed[0] == '"' && trimmed[^1] == '"') || (trimmed[0] == '\'' && trimmed[^1] == '\'')))
        {
            var value = trimmed[1..^1];
            if (trimmed[0] == '"')
            {
                value = value.Replace("\\\"", "\"", StringComparison.Ordinal)
                    .Replace("\\\\", "\\", StringComparison.Ordinal);
            }
            else
            {
                value = value.Replace("\\'", "'", StringComparison.Ordinal)
                    .Replace("\\\\", "\\", StringComparison.Ordinal);
            }

            return value;
        }

        return trimmed;
    }

    private static string CollapseMarkdownParagraph(IEnumerable<string> lines)
    {
        var parts = lines
            .Select(line => line.Trim())
            .Where(part => part.Length != 0);
        return string.Join(" ", parts);
    }

    private static int CountLeadingSpaces(string value)
    {
        var count = 0;
        while (count < value.Length && value[count] == ' ')
        {
            count++;
        }

        return count;
    }

    internal static DocumentTemplateException CreateParseException(string? templateName, int lineNumber, string message)
    {
        var location = string.IsNullOrWhiteSpace(templateName)
            ? $"line {lineNumber}"
            : $"'{templateName}' line {lineNumber}";
        return new DocumentTemplateException(
            $"Markdown template parsing failed at {location}: {message}",
            templateName,
            lineNumber,
            record: null);
    }

    internal readonly record struct TemplateLine(string Text, int LineNumber);

    private sealed record FrontMatter(
        string? DocumentTitleTemplate,
        DocumentPageSpec? Page,
        DocumentThemeSpec? Theme,
        IReadOnlyList<DocumentFontFamilySpec> Fonts,
        CultureInfo? Culture,
        PdfConformance? Conformance,
        string? DefaultParagraphAlignment,
        IReadOnlyDictionary<string, int> Lines,
        int BodyStartIndex);

    private sealed class TableColumnDraft(int lineNumber)
    {
        public int LineNumber { get; } = lineNumber;

        public string? Header { get; set; }

        public string? Align { get; set; }

        public double? WidthCm { get; set; }
    }

    private enum TableSection
    {
        None,
        Columns,
        Cells
    }

    private sealed class PageDraft
    {
        public string? Size { get; set; }

        public double? MarginTopCm { get; set; }

        public double? MarginBottomCm { get; set; }

        public double? MarginLeftCm { get; set; }

        public double? MarginRightCm { get; set; }

        public DocumentPageSpec ToSpec()
        {
            return new DocumentPageSpec
            {
                Size = Size,
                MarginTopCm = MarginTopCm,
                MarginBottomCm = MarginBottomCm,
                MarginLeftCm = MarginLeftCm,
                MarginRightCm = MarginRightCm
            };
        }
    }

    private sealed class FontFamilyDraft(string name)
    {
        public string Name { get; } = name;

        public string? Regular { get; set; }

        public string? Bold { get; set; }

        public string? Italic { get; set; }

        public string? BoldItalic { get; set; }

        public DocumentFontFamilySpec ToSpec()
        {
            return new DocumentFontFamilySpec
            {
                Name = Name,
                Regular = Regular,
                Bold = Bold,
                Italic = Italic,
                BoldItalic = BoldItalic
            };
        }
    }

    private sealed class ThemeDraft
    {
        public string? FontName { get; set; }

        public string? CodeFontName { get; set; }

        public double? FontSize { get; set; }

        public string? AccentColor { get; set; }

        public string? HeaderText { get; set; }

        public string? FooterText { get; set; }

        public string? PageNumberText { get; set; }

        public DocumentThemeSpec ToSpec()
        {
            return new DocumentThemeSpec
            {
                FontName = FontName,
                CodeFontName = CodeFontName,
                FontSize = FontSize,
                AccentColor = AccentColor,
                HeaderText = HeaderText,
                FooterText = FooterText,
                PageNumberText = PageNumberText
            };
        }
    }
}
