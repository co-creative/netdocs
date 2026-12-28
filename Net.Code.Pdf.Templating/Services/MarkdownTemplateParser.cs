using System.Globalization;
using Net.Code.Pdf.Templating.Checks;
using Net.Code.Pdf.Templating.Models;
using Net.Code.Pdf.Templating.Rendering.Hyphenation;

namespace Net.Code.Pdf.Templating.Services;

internal static partial class MarkdownTemplateParser
{
    /// <summary>The deepest nesting of blocks (<c>:::if</c>) a template may have; deeper would risk the stack.</summary>
    public const int MaxNestingDepth = 64;

    /// <summary>The deepest heading level (<c>######</c>).</summary>
    internal const int MaxHeadingLevel = 6;

    /// <summary>The directive names, as the docs write them (names are matched ignoring case).</summary>
    internal static readonly string[] DirectiveNames = ["paragraph", "image", "spacer", "pageBreak", "page", "table", "group", "columns", "column", "heading", "divider", "if", "each", "toc", "footnotes"];

    // Front matter keys and sections per level (dotted parent path, lowercase; "" is the top), as the docs write them.
    internal static readonly IReadOnlyDictionary<string, string[]> FrontMatterKeys = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase)
    {
        [""] = ["documentTitle", "brand", "culture", "conformance", "tagged", "accessibility", "outline", "page", "theme", "fonts", "styles", "markdown", "data", "checks"],
        ["page"] = ["size", "width", "height", "margins", "marginTop", "marginRight", "marginBottom", "marginLeft", "marginInner", "marginOuter", "facingPages", "footnotes"],
        ["theme"] = ["fontName", "codeFontName", "fontSize", "textColor", "accentColor", "headerText", "footerText", "firstPageHeaderText", "firstPageFooterText", "pageNumberText", "lineHeight", "fallbackFonts", "hyphenate", "evenSpacing", "ligatures", "kernStandardFonts"],
        ["markdown"] = ["breaks", "blankLines"],
        ["styles"] = ["heading", "h1", "h2", "h3", "h4", "h5", "h6", "paragraph", "list", "quote", "image", "caption", "footnote", "code", "divider", "table"],
        ["styles.table"] = ["header", "body"],
        ["styles.heading"] = DocumentStyles.PropertiesOf("heading")!,
        ["styles.h1"] = DocumentStyles.PropertiesOf("h1")!,
        ["styles.h2"] = DocumentStyles.PropertiesOf("h2")!,
        ["styles.h3"] = DocumentStyles.PropertiesOf("h3")!,
        ["styles.h4"] = DocumentStyles.PropertiesOf("h4")!,
        ["styles.h5"] = DocumentStyles.PropertiesOf("h5")!,
        ["styles.h6"] = DocumentStyles.PropertiesOf("h6")!,
        ["styles.paragraph"] = DocumentStyles.PropertiesOf("paragraph")!,
        ["styles.list"] = DocumentStyles.PropertiesOf("list")!,
        ["styles.quote"] = DocumentStyles.PropertiesOf("quote")!,
        ["styles.image"] = DocumentStyles.PropertiesOf("image")!,
        ["styles.caption"] = DocumentStyles.PropertiesOf("caption")!,
        ["styles.footnote"] = DocumentStyles.PropertiesOf("footnote")!,
        ["styles.code"] = DocumentStyles.PropertiesOf("code")!,
        ["styles.divider"] = DocumentStyles.PropertiesOf("divider")!,
        ["styles.table.header"] = DocumentStyles.PropertiesOf("table.header")!,
        ["styles.table.body"] = DocumentStyles.PropertiesOf("table.body")!,
    };

    // Keys that moved into the styles section, with their new place.
    private static readonly Dictionary<string, string> MovedKeys = new(StringComparer.OrdinalIgnoreCase)
    {
        ["theme.headingFontName"] = "styles.heading.fontName",
        ["theme.headingColor"] = "styles.heading.color",
        ["defaults.paragraph.alignment"] = "styles.paragraph.alignment",
        ["defaults.heading.alignment"] = "styles.heading.alignment",
    };

    internal static readonly string[] FontStyles = ["regular", "bold", "italic", "boldItalic"];

    /// <summary>The values of <c>pages=</c> on a positioned <c>:::paragraph</c> or <c>:::image</c>.</summary>
    internal static readonly string[] PagesValues = ["this", "all", "following"];

    /// <summary>The style properties a <c>:::paragraph</c> takes.</summary>
    internal static readonly string[] ParagraphProperties = [.. DocumentStyles.TextProperties, "firstLineIndent"];

    /// <summary>The values of the <c>:::image</c> attribute <c>float</c>.</summary>
    internal static readonly string[] FloatValues = ["true", "section", "false"];

    /// <summary>The attributes of each directive (lowercased name), as the docs write them; names are case-sensitive.</summary>
    internal static readonly IReadOnlyDictionary<string, string[]> DirectiveAttributes = new Dictionary<string, string[]>(StringComparer.Ordinal)
    {
        ["paragraph"] = ["left", "top", "width", "height", "border", "padding", .. ParagraphProperties, "pages", "keepTogether", "keepWithNext"],
        ["image"] = ["path", "left", "top", "width", "height", "keepAspectRatio", "alignment", "spaceBefore", "spaceAfter", "alt", "pages", "keepWithNext", "float"],
        ["spacer"] = ["height"],
        ["pagebreak"] = ["side"],
        ["page"] = ["header", "footer", "pageNumber"],
        ["toc"] = ["levels"],
        ["footnotes"] = [],
        ["table"] = ["rowsFrom", "zebra", "header", "borders", "widths", "splitRows", "keepTogether", "keepWithNext"],
        ["group"] = ["keepTogether", "keepWithNext"],
        ["columns"] = ["gap", "alignment"],
        ["column"] = ["width"],
        ["heading"] = ["level", .. DocumentStyles.PropertiesOf("heading")!],
        ["divider"] = DocumentStyles.PropertiesOf("divider")!,
        ["if"] = ["condition"],
        ["each"] = ["from"],
    };

    /// <summary>The directives whose body is blocks.</summary>
    internal static bool HoldsBlocks(string directiveName) => directiveName is "if" or "each" or "group" or "columns" or "column";

    /// <summary>The values of the <c>:::columns</c> attribute <c>alignment</c>.</summary>
    internal static readonly string[] ColumnAlignments = ["top", "middle", "bottom"];

    /// <summary>The values of the <c>:::pageBreak</c> attribute <c>side</c>.</summary>
    internal static readonly string[] PageSides = ["right", "left"];

    /// <summary>The values of the <c>:::table</c> attribute <c>borders</c>.</summary>
    internal static readonly string[] TableBorderValues = ["grid", "rows", "none"];

    // What to write instead of an unknown front matter key or section: the names at its level, and the one it
    // probably meant.
    private static string SuggestFrontMatterKey(IReadOnlyList<string> path)
    {
        var parent = string.Join(".", path.Take(path.Count - 1));
        return FrontMatterKeys.TryGetValue(parent, out var keys)
            ? $" {(parent.Length == 0 ? "The front matter" : parent)} takes {string.Join(", ", keys)}." +
                KnownNames.DidYouMean(string.Join(".", path), path[^1], keys)
            : string.Empty;
    }

    /// <summary>
    /// Parses a template: the front matter (merged with its brand file, read through <paramref name="assets"/>), then
    /// the body as CommonMark with pipe tables and directives (<see cref="MarkdownBodyCompiler"/>).
    /// </summary>
    public static MarkdownTemplateDefinition Parse(string templateContent, string? templateName, IAssetProvider? assets = null)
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
        var look = ApplyBrand(frontMatter, lines, templateName, assets);

        var bodyLines = lines.Skip(frontMatter.BodyStartIndex).ToArray();
        var diagnostics = new BodyDiagnostics();
        var footnotes = new List<MarkdownFootnoteNode>();
        var nodes = MarkdownBodyCompiler.Compile(
            string.Join('\n', bodyLines.Select(line => line.Text)),
            frontMatter.BodyStartIndex + 1,
            templateName,
            frontMatter.Markdown,
            diagnostics,
            footnotes);

        return new MarkdownTemplateDefinition
        {
            DocumentTitleTemplate = frontMatter.DocumentTitleTemplate,
            DocumentTitleLine = frontMatter.Lines.GetValueOrDefault("documenttitle", 1),
            Page = look.FrontMatter.Page,
            Theme = look.FrontMatter.Theme,
            Fonts = look.FrontMatter.Fonts,
            Culture = look.FrontMatter.Culture,
            Conformance = frontMatter.Conformance,
            Tagged = frontMatter.Tagged,
            OutlineLevels = frontMatter.OutlineLevels,
            Accessibility = frontMatter.Accessibility,
            Styles = look.FrontMatter.Styles,
            Markdown = frontMatter.Markdown,
            Data = frontMatter.Data,
            Checks = frontMatter.Checks,
            Footnotes = footnotes,
            FrontMatterLines = look.FrontMatter.Lines,
            Brand = look.Brand,
            Look = look.Values,
            Nodes = nodes,
            Warnings = [.. look.Warnings, .. diagnostics.Warnings()],
            DecorativeImages = diagnostics.DecorativeImages(),
            Outline = diagnostics.Outline()
        };
    }

    private static FrontMatter ParseFrontMatter(IReadOnlyList<TemplateLine> lines, string? templateName)
    {
        if (lines.Count == 0 || !lines[0].Text.Equals("---", StringComparison.Ordinal))
        {
            return new FrontMatter(null, null, null, [], null, null, null, 0, null, NoStyles, MarkdownSettings.Default, null, [], new Dictionary<string, int>(), 0, null, false);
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

        return ParseFrontMatterLines(lines, 1, closingIndex, templateName, brandFile: false);
    }

    /// <summary>
    /// The front matter keys on lines <paramref name="start"/> up to (not including) <paramref name="end"/>. A brand
    /// file (<paramref name="brandFile"/>) only takes the look keys (<see cref="BrandKeys"/>).
    /// </summary>
    private static FrontMatter ParseFrontMatterLines(
        IReadOnlyList<TemplateLine> lines,
        int start,
        int end,
        string? templateName,
        bool brandFile)
    {
        var closingIndex = end;
        string? documentTitleTemplate = null;
        string? brand = null;
        var locked = false;
        PageDraft? page = null;
        ThemeDraft? theme = null;
        var fonts = new List<FontFamilyDraft>();
        var styles = new Dictionary<string, DocumentStyleSpec>(StringComparer.OrdinalIgnoreCase);
        CultureInfo? culture = null;
        PdfConformance? conformance = null;
        bool? tagged = null;
        var outlineLevels = 0;
        PdfAccessibility? accessibility = null;
        var markdown = MarkdownSettings.Default;
        DataShape? data = null;
        IReadOnlyList<TemplateCheck>? checks = null;

        // Line of every key and section (lower-case dotted path), so validation errors can point at their line.
        var keyLines = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var sectionStack = new List<(int Indent, string Name)>();

        for (var i = start; i < closingIndex; i++)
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

            if (brandFile && indent == 0)
            {
                EnsureBrandKey(trimmed, line.LineNumber, templateName);
            }

            if (indent == 0 && IsDataSection(trimmed))
            {
                if (data is not null)
                {
                    throw CreateParseException(templateName, line.LineNumber, "The front matter has more than one data section.");
                }

                if (!trimmed.EndsWith(':'))
                {
                    throw CreateParseException(
                        templateName,
                        line.LineNumber,
                        "The data section takes indented fields ('name: type' lines), not a value after 'data:'.");
                }

                // Every following line that is indented, blank or a comment belongs to the declaration.
                var dataLines = new List<TemplateLine>();
                while (i + 1 < closingIndex &&
                    (string.IsNullOrWhiteSpace(lines[i + 1].Text) || lines[i + 1].Text[0] is ' ' or '\t' or '#'))
                {
                    i++;
                    if (lines[i].Text.Contains('\t'))
                    {
                        throw CreateParseException(templateName, lines[i].LineNumber, "Tabs are not supported in front matter.");
                    }

                    dataLines.Add(lines[i]);
                }

                keyLines.TryAdd("data", line.LineNumber);
                data = DataDeclarationParser.Parse(dataLines, line.LineNumber, templateName);
                continue;
            }

            if (indent == 0 && IsSection(trimmed, "checks"))
            {
                if (checks is not null)
                {
                    throw CreateParseException(templateName, line.LineNumber, "The front matter has more than one checks section.");
                }

                if (!trimmed.EndsWith(':'))
                {
                    throw CreateParseException(
                        templateName,
                        line.LineNumber,
                        "The checks section takes a list of checks on the lines under it ('- pages: { max: 1 }'), not a value after 'checks:'.");
                }

                // Every following line that is indented, a list item, blank or a comment belongs to the checks.
                var checkLines = new List<TemplateLine>();
                while (i + 1 < closingIndex &&
                    (string.IsNullOrWhiteSpace(lines[i + 1].Text) || lines[i + 1].Text[0] is ' ' or '\t' or '#' ||
                        lines[i + 1].Text == "-" || lines[i + 1].Text.StartsWith("- ", StringComparison.Ordinal)))
                {
                    i++;
                    if (lines[i].Text.Contains('\t'))
                    {
                        throw CreateParseException(templateName, lines[i].LineNumber, "Tabs are not supported in front matter.");
                    }

                    checkLines.Add(lines[i]);
                }

                keyLines.TryAdd("checks", line.LineNumber);
                checks = ChecksParser.Parse(checkLines, line.LineNumber, templateName);
                continue;
            }

            if (trimmed.EndsWith(':'))
            {
                var sectionName = trimmed[..^1].Trim();
                if (sectionName.Length == 0)
                {
                    throw CreateParseException(templateName, line.LineNumber, "Front matter section name is empty.");
                }

                if (indent == 0 && sectionName.Equals("brand", StringComparison.OrdinalIgnoreCase))
                {
                    throw CreateParseException(templateName, line.LineNumber, "brand takes the path of a brand file ('brand: brand.yml').");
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

            if (fullPath.Length == 1 && key.Equals("brand", StringComparison.OrdinalIgnoreCase))
            {
                brand = ParseYamlScalar(rawValue);
                if (string.IsNullOrWhiteSpace(brand))
                {
                    throw CreateParseException(templateName, line.LineNumber, "brand takes the path of a brand file ('brand: brand.yml').");
                }

                continue;
            }

            if (brandFile && fullPath.Length == 1 && key.Equals("locked", StringComparison.OrdinalIgnoreCase))
            {
                locked = ParseYamlScalar(rawValue).ToLowerInvariant() switch
                {
                    "true" => true,
                    "false" => false,
                    var other => throw CreateParseException(templateName, line.LineNumber, $"locked takes 'true' or 'false', not '{other}'."),
                };
                continue;
            }

            if (fullPath.Length == 1 && key.Equals("culture", StringComparison.OrdinalIgnoreCase))
            {
                culture = ParseCulture(ParseYamlScalar(rawValue), line.LineNumber, templateName);
                continue;
            }

            if (fullPath.Length == 2 && fullPath[0].Equals("markdown", StringComparison.OrdinalIgnoreCase))
            {
                markdown = ApplyMarkdownSetting(markdown, key, ParseYamlScalar(rawValue), line.LineNumber, templateName);
                continue;
            }

            if (fullPath.Length == 1 && key.Equals("conformance", StringComparison.OrdinalIgnoreCase))
            {
                conformance = ParseConformance(ParseYamlScalar(rawValue), line.LineNumber, templateName);
                continue;
            }

            if (fullPath.Length == 1 && key.Equals("outline", StringComparison.OrdinalIgnoreCase))
            {
                outlineLevels = ParseYamlScalar(rawValue).ToLowerInvariant() switch
                {
                    "true" => MaxHeadingLevel,
                    "false" => 0,
                    var levels when int.TryParse(levels, NumberStyles.None, CultureInfo.InvariantCulture, out var n) && n is >= 1 and <= MaxHeadingLevel => n,
                    var other => throw CreateParseException(
                        templateName,
                        line.LineNumber,
                        $"outline takes 'true', 'false' or a number of heading levels from 1 to {MaxHeadingLevel}, not '{other}'."),
                };
                continue;
            }

            if (fullPath.Length == 1 && key.Equals("tagged", StringComparison.OrdinalIgnoreCase))
            {
                tagged = ParseYamlScalar(rawValue).ToLowerInvariant() switch
                {
                    "true" => true,
                    "false" => false,
                    var other => throw CreateParseException(templateName, line.LineNumber, $"tagged takes 'true' or 'false', not '{other}'."),
                };
                continue;
            }

            if (fullPath.Length == 1 && key.Equals("accessibility", StringComparison.OrdinalIgnoreCase))
            {
                var name = ParseYamlScalar(rawValue);
                accessibility = PdfAccessibilityNames.TryParse(name, out var standard)
                    ? standard
                    : throw CreateParseException(
                        templateName,
                        line.LineNumber,
                        $"accessibility '{name}' is not a known accessibility standard; use one of {PdfAccessibilityNames.AcceptedNames}.");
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
                styles);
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
            tagged,
            outlineLevels,
            accessibility,
            styles,
            markdown,
            data,
            checks ?? [],
            keyLines,
            closingIndex + 1,
            brand,
            locked);
    }

    private static MarkdownSettings ApplyMarkdownSetting(
        MarkdownSettings settings,
        string key,
        string value,
        int lineNumber,
        string? templateName)
    {
        switch (key.ToLowerInvariant())
        {
            case "breaks":
                return value.ToLowerInvariant() switch
                {
                    "true" => settings with { Breaks = true },
                    "false" => settings with { Breaks = false },
                    _ => throw CreateParseException(
                        templateName,
                        lineNumber,
                        $"markdown.breaks takes 'true' (a newline is a line break) or 'false' (a newline is a space), not '{value}'.")
                };
            case "blanklines":
                return value.ToLowerInvariant() switch
                {
                    "space" => settings with { BlankLines = true },
                    "collapse" => settings with { BlankLines = false },
                    _ => throw CreateParseException(
                        templateName,
                        lineNumber,
                        $"markdown.blankLines takes 'space' (each extra blank line adds a line of space) or 'collapse' (blank lines are one gap), not '{value}'.")
                };
            default:
                throw CreateParseException(
                    templateName,
                    lineNumber,
                    $"Unsupported front matter key 'markdown.{key}' (supported: markdown.breaks, markdown.blankLines)." +
                    NameSuggestion.DidYouMean(key, FrontMatterKeys["markdown"]));
        }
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

    // "data:" (or "data: value", which fails), ignoring case as the other keys do.
    internal static bool IsDataSection(string trimmed) => IsSection(trimmed, "data");

    // "name:" (or "name: value", which fails), ignoring case as the other keys do.
    internal static bool IsSection(string trimmed, string name)
    {
        var separator = trimmed.IndexOf(':');
        return separator > 0 && trimmed[..separator].Trim().Equals(name, StringComparison.OrdinalIgnoreCase);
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
                "Font declarations must be nested as 'fonts:', then '<family name>:', then 'regular: <font file>' " +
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
                    "Allowed: regular, bold, italic, boldItalic." + NameSuggestion.DidYouMean(key, FontStyles));
        }
    }

    /// <summary>The condition of a <c>:::if</c>, which is its only attribute.</summary>
    internal static string ParseIfCondition(IReadOnlyDictionary<string, string> attributes, int lineNumber, string? templateName)
    {
        EnsureOnlyAllowedDirectiveAttributes("if", attributes, DirectiveAttributes["if"], lineNumber, templateName);
        if (!attributes.TryGetValue("condition", out var condition) || string.IsNullOrWhiteSpace(condition))
        {
            throw CreateParseException(templateName, lineNumber, "Directive 'if' requires a non-empty condition attribute.");
        }

        return condition.Trim();
    }

    /// <summary>The attributes of a <c>:::group</c>: whether its blocks stay together (they do), and with the block after it.</summary>
    internal static DocumentGroupSpec ParseGroup(IReadOnlyDictionary<string, string> attributes, int lineNumber, string? templateName)
    {
        EnsureOnlyAllowedDirectiveAttributes("group", attributes, DirectiveAttributes["group"], lineNumber, templateName);
        bool? Boolean(string name) => attributes.TryGetValue(name, out var value)
            ? ParseBoolean(value, lineNumber, templateName, $"Directive 'group' attribute '{name}'")
            : null;
        return new DocumentGroupSpec(Boolean("keepTogether") ?? true, Boolean("keepWithNext"));
    }

    /// <summary>The space between the columns of a <c>:::columns</c> without <c>gap</c> (cm).</summary>
    internal const double DefaultColumnGapCm = 0.5;

    /// <summary>The attributes of a <c>:::columns</c>: the gap in cm and the vertical alignment.</summary>
    internal static (double GapCm, string Alignment) ParseColumns(IReadOnlyDictionary<string, string> attributes, int lineNumber, string? templateName)
    {
        EnsureOnlyAllowedDirectiveAttributes("columns", attributes, DirectiveAttributes["columns"], lineNumber, templateName);
        var gap = attributes.TryGetValue("gap", out var length)
            ? ParseLength(length, lineNumber, templateName, "Directive 'columns' attribute 'gap'")
            : DefaultColumnGapCm;
        if (!attributes.TryGetValue("alignment", out var value))
        {
            return (gap, ColumnAlignments[0]);
        }

        return (gap, ColumnAlignments.FirstOrDefault(known => known.Equals(value, StringComparison.OrdinalIgnoreCase))
            ?? throw CreateParseException(templateName, lineNumber, $"Directive 'columns' attribute 'alignment' takes {string.Join(", ", ColumnAlignments)}, not '{value}'."));
    }

    /// <summary>The width of a <c>:::column</c> in cm; null for a share of the rest.</summary>
    internal static double? ParseColumnWidth(IReadOnlyDictionary<string, string> attributes, int lineNumber, string? templateName)
    {
        EnsureOnlyAllowedDirectiveAttributes("column", attributes, DirectiveAttributes["column"], lineNumber, templateName);
        return attributes.TryGetValue("width", out var width)
            ? ParsePositive(width, lineNumber, templateName, "Directive 'column' attribute 'width'")
            : null;
    }

    /// <summary>The level of a <c>:::heading</c> and what it sets over its style.</summary>
    internal static (int Level, DocumentStyleSpec? Look) ParseHeading(IReadOnlyDictionary<string, string> attributes, int lineNumber, string? templateName)
    {
        EnsureOnlyAllowedDirectiveAttributes("heading", attributes, DirectiveAttributes["heading"], lineNumber, templateName);
        if (!attributes.TryGetValue("level", out var text) ||
            !int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var level) || level is < 1 or > MaxHeadingLevel)
        {
            throw CreateParseException(templateName, lineNumber, $"Directive 'heading' needs a level from 1 to {MaxHeadingLevel} ('level=1').");
        }

        DocumentStyleSpec? look = null;
        foreach (var name in DocumentStyles.PropertiesOf("heading")!)
        {
            if (attributes.TryGetValue(name, out var value))
            {
                look = ParseStyleValue(name, value, lineNumber, templateName, $"Directive 'heading' attribute '{name}'").Over(look);
            }
        }

        return (level, look);
    }

    /// <summary>The array path of a <c>:::each</c>, which is its only attribute.</summary>
    internal static string ParseEachFrom(IReadOnlyDictionary<string, string> attributes, int lineNumber, string? templateName)
    {
        EnsureOnlyAllowedDirectiveAttributes("each", attributes, DirectiveAttributes["each"], lineNumber, templateName);
        if (!attributes.TryGetValue("from", out var from) || string.IsNullOrWhiteSpace(from))
        {
            throw CreateParseException(templateName, lineNumber, "Directive 'each' requires a from attribute: the array to repeat for ('from=items').");
        }

        if (from.Contains("{{", StringComparison.Ordinal))
        {
            throw CreateParseException(templateName, lineNumber, $"Directive 'each' takes a field path in from ('from=items'), not a placeholder: '{from}'.");
        }

        return from.Trim();
    }

    /// <summary>A directive other than <c>:::if</c> and <c>:::each</c>, from its lowercased name, attributes and body lines.</summary>
    internal static MarkdownDirectiveNode CreateDirective(
        int lineNumber,
        string directiveName,
        IReadOnlyDictionary<string, string> attributes,
        IReadOnlyList<TemplateLine> bodyLines,
        string? templateName)
    {
        EnsureSupportedDirectiveName(directiveName, lineNumber, templateName);
        var body = string.Join("\n", bodyLines.Select(item => item.Text));
        return new MarkdownDirectiveNode(lineNumber, directiveName, attributes, body);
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
        if (DirectiveAttributes.ContainsKey(name))
        {
            return;
        }

        throw CreateParseException(
            templateName,
            lineNumber,
            $"Unsupported directive '{name}'. Supported directives: {string.Join(", ", DirectiveNames)}." +
            NameSuggestion.DidYouMean(name, DirectiveNames));
    }

    /// <summary>
    /// Fails on an attribute <paramref name="directiveName"/> doesn't have. Attribute names are case-sensitive, so a
    /// name in another case fails too, suggesting the right one.
    /// </summary>
    internal static string? UnsupportedAttributeMessage(
        string directiveName,
        IReadOnlyDictionary<string, string> attributes,
        IReadOnlyCollection<string> allowedAttributes)
    {
        foreach (var key in attributes.Keys)
        {
            if (!allowedAttributes.Contains(key, StringComparer.Ordinal))
            {
                var path = KnownNames.Attribute(directiveName, key);
                if (KnownNames.RenamedMessage(path, key) is { } renamed)
                {
                    return renamed;
                }

                var allowed = allowedAttributes.Count == 0 ? "none" : string.Join(", ", allowedAttributes);
                return $"Directive '{directiveName}' does not support attribute '{key}'. Allowed: {allowed}." +
                    KnownNames.DidYouMean(path, key, allowedAttributes);
            }
        }

        return null;
    }

    private static void EnsureOnlyAllowedDirectiveAttributes(
        string directiveName,
        IReadOnlyDictionary<string, string> attributes,
        IReadOnlyCollection<string> allowedAttributes,
        int lineNumber,
        string? templateName)
    {
        if (UnsupportedAttributeMessage(directiveName, attributes, allowedAttributes) is { } message)
        {
            throw CreateParseException(templateName, lineNumber, message);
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
            path.Equals("markdown", StringComparison.OrdinalIgnoreCase) ||
            path.Equals("styles", StringComparison.OrdinalIgnoreCase) ||
            path.Equals("styles.table", StringComparison.OrdinalIgnoreCase) ||
            (path.StartsWith("styles.", StringComparison.OrdinalIgnoreCase) && DocumentStyles.PropertiesOf(path["styles.".Length..]) is not null))
        {
            return;
        }

        if (MovedKeys.Keys.FirstOrDefault(key => key.StartsWith(path + ".", StringComparison.OrdinalIgnoreCase)) is { } movedKey &&
            path.StartsWith("defaults", StringComparison.OrdinalIgnoreCase))
        {
            throw CreateParseException(
                templateName,
                lineNumber,
                $"The defaults section moved into styles: {movedKey} is now {MovedKeys[movedKey]}.");
        }

        throw CreateParseException(
            templateName,
            lineNumber,
            $"Unsupported front matter section '{path}'." +
            SuggestFrontMatterKey(sectionStack.Select(section => section.Name).ToList()));
    }

    private static void ApplyFrontMatterValue(
        IReadOnlyList<string> fullPathSegments,
        string rawValue,
        int lineNumber,
        string? templateName,
        ref string? documentTitleTemplate,
        ref PageDraft? page,
        ref ThemeDraft? theme,
        Dictionary<string, DocumentStyleSpec> styles)
    {
        var fullPath = string.Join(".", fullPathSegments);
        if (MovedKeys.TryGetValue(fullPath, out var moved))
        {
            throw CreateParseException(templateName, lineNumber, $"{fullPath} moved to {moved}.");
        }

        if (KnownNames.RenamedMessage(fullPath, fullPathSegments[^1]) is { } renamed)
        {
            throw CreateParseException(templateName, lineNumber, renamed);
        }

        if (fullPathSegments[0].Equals("styles", StringComparison.OrdinalIgnoreCase))
        {
            ApplyStyleValue(fullPathSegments, rawValue, lineNumber, templateName, styles);
            return;
        }

        switch (fullPath.ToLowerInvariant())
        {
            case "documenttitle":
                documentTitleTemplate = ParseYamlScalar(rawValue);
                return;

            case "page.size":
                page ??= new PageDraft();
                page.Size = ParseYamlScalar(rawValue);
                return;

            case "page.width":
                page ??= new PageDraft();
                page.WidthCm = ParseYamlDouble(rawValue, lineNumber, templateName, fullPath);
                return;

            case "page.height":
                page ??= new PageDraft();
                page.HeightCm = ParseYamlDouble(rawValue, lineNumber, templateName, fullPath);
                return;

            case "page.margins":
                {
                    // CSS order: top, right, bottom, left; one number for all four.
                    var values = rawValue.Trim().StartsWith('[')
                        ? ParseYamlNumberArray(rawValue, lineNumber, templateName, fullPath, "one number or [top, right, bottom, left]", expectedCount: 4)
                        : [.. Enumerable.Repeat(ParseYamlDouble(rawValue, lineNumber, templateName, fullPath), 4)];
                    page ??= new PageDraft();
                    page.MarginTopCm = values[0];
                    page.MarginRightCm = values[1];
                    page.MarginBottomCm = values[2];
                    page.MarginLeftCm = values[3];
                    page.SidesKey = rawValue.Trim().StartsWith('[') ? "margins" : page.SidesKey;
                    return;
                }

            case "page.margintop":
                page ??= new PageDraft();
                page.MarginTopCm = ParseYamlDouble(rawValue, lineNumber, templateName, fullPath);
                return;

            case "page.marginbottom":
                page ??= new PageDraft();
                page.MarginBottomCm = ParseYamlDouble(rawValue, lineNumber, templateName, fullPath);
                return;

            case "page.marginleft":
                page ??= new PageDraft();
                page.MarginLeftCm = ParseYamlDouble(rawValue, lineNumber, templateName, fullPath);
                page.SidesKey = "marginLeft";
                return;

            case "page.margininner":
                page ??= new PageDraft();
                page.MarginLeftCm = ParseYamlDouble(rawValue, lineNumber, templateName, fullPath);
                page.MirroredKey = "marginInner";
                return;

            case "page.marginouter":
                page ??= new PageDraft();
                page.MarginRightCm = ParseYamlDouble(rawValue, lineNumber, templateName, fullPath);
                page.MirroredKey = "marginOuter";
                return;

            case "page.marginright":
                page ??= new PageDraft();
                page.MarginRightCm = ParseYamlDouble(rawValue, lineNumber, templateName, fullPath);
                page.SidesKey = "marginRight";
                return;

            case "page.facingpages":
                page ??= new PageDraft();
                page.FacingPages = ParseBoolean(rawValue, lineNumber, templateName, "page.facingPages");
                return;

            case "page.footnotes":
                page ??= new PageDraft();
                page.Footnotes = ParseFootnotePlace(rawValue, lineNumber, templateName);
                return;

            case "theme.fontname":
                theme ??= new ThemeDraft();
                theme.FontName = ParseYamlScalar(rawValue);
                return;

            case "theme.codefontname":
                theme ??= new ThemeDraft();
                theme.CodeFontName = ParseYamlScalar(rawValue);
                return;

            case "theme.fallbackfonts":
                theme ??= new ThemeDraft();
                theme.FallbackFonts = ParseYamlNameList(rawValue, lineNumber, templateName, "theme.fallbackFonts");
                return;

            case "theme.hyphenate":
                theme ??= new ThemeDraft();
                theme.Hyphenate = ParseHyphenate(rawValue, lineNumber, templateName, "theme.hyphenate");
                return;

            case "theme.evenspacing":
                theme ??= new ThemeDraft();
                theme.EvenSpacing = ParseBoolean(rawValue, lineNumber, templateName, "theme.evenSpacing");
                return;

            case "theme.ligatures":
                theme ??= new ThemeDraft();
                theme.Ligatures = ParseBoolean(rawValue, lineNumber, templateName, "theme.ligatures");
                return;

            case "theme.kernstandardfonts":
                theme ??= new ThemeDraft();
                theme.KernStandardFonts = ParseBoolean(rawValue, lineNumber, templateName, "theme.kernStandardFonts");
                return;

            case "theme.textcolor":
                theme ??= new ThemeDraft();
                theme.TextColor = ParseYamlScalar(rawValue);
                return;

            case "theme.fontsize":
                theme ??= new ThemeDraft();
                theme.FontSize = ParseYamlDouble(rawValue, lineNumber, templateName, fullPath);
                return;

            case "theme.lineheight":
                theme ??= new ThemeDraft();
                theme.LineHeight = ParseLineHeight(rawValue, lineNumber, templateName, "theme.lineHeight");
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

            case "theme.firstpageheadertext":
                theme ??= new ThemeDraft();
                theme.FirstPageHeaderText = ParseYamlScalar(rawValue);
                return;

            case "theme.firstpagefootertext":
                theme ??= new ThemeDraft();
                theme.FirstPageFooterText = ParseYamlScalar(rawValue);
                return;

            case "theme.pagenumbertext":
                theme ??= new ThemeDraft();
                theme.PageNumberText = ParseYamlScalar(rawValue);
                return;

            default:
                throw CreateParseException(
                    templateName,
                    lineNumber,
                    $"Unsupported front matter key '{fullPath}'." + SuggestFrontMatterKey(fullPathSegments));
        }
    }

    // A list of names: '[Name, "Other Name"]' (names quoted when they hold a comma), or one name.
    private static string[] ParseYamlNameList(string rawValue, int lineNumber, string? templateName, string key)
    {
        var trimmed = rawValue.Trim();
        var inner = trimmed.Length >= 2 && trimmed[0] == '[' && trimmed[^1] == ']' ? trimmed[1..^1] : trimmed;
        var names = new List<string>();
        var current = new System.Text.StringBuilder();
        char? quote = null;
        foreach (var c in inner)
        {
            if (quote is { } open)
            {
                if (c == open)
                {
                    quote = null;
                }
                else
                {
                    current.Append(c);
                }
            }
            else if (c is '"' or '\'')
            {
                quote = c;
            }
            else if (c == ',')
            {
                names.Add(current.ToString().Trim());
                current.Clear();
            }
            else
            {
                current.Append(c);
            }
        }

        if (quote is not null)
        {
            throw CreateParseException(templateName, lineNumber, $"{key} has an unclosed quote.");
        }

        names.Add(current.ToString().Trim());
        if (names.Any(name => name.Length == 0))
        {
            throw CreateParseException(templateName, lineNumber, $"{key} takes a list of font family names, such as '[Noto Sans, \"DejaVu Sans\"]'.");
        }

        return [.. names];
    }

    private static double[] ParseYamlNumberArray(
        string rawValue,
        int lineNumber,
        string? templateName,
        string key,
        string form,
        int expectedCount)
    {
        var trimmed = rawValue.Trim();
        if (trimmed.Length < 2 || trimmed[0] != '[' || trimmed[^1] != ']')
        {
            throw CreateParseException(
                templateName,
                lineNumber,
                $"{key} takes {form}.");
        }

        var inner = trimmed[1..^1].Trim();
        if (inner.Length == 0)
        {
            throw CreateParseException(templateName, lineNumber, $"{key} takes {form}.");
        }

        var parts = inner.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length != expectedCount)
        {
            throw CreateParseException(
                templateName,
                lineNumber,
                $"{key} takes {form}, not {parts.Length} values.");
        }

        var values = new double[expectedCount];
        for (var i = 0; i < parts.Length; i++)
        {
            if (!double.TryParse(parts[i], NumberStyles.Float, CultureInfo.InvariantCulture, out values[i]))
            {
                throw CreateParseException(
                    templateName,
                    lineNumber,
                    $"{key}: '{parts[i]}' is not a number.");
            }
        }

        return values;
    }

    private static readonly IReadOnlyDictionary<string, DocumentStyleSpec> NoStyles =
        new Dictionary<string, DocumentStyleSpec>(StringComparer.OrdinalIgnoreCase);

    // styles.<element>.<property>: value, or styles.<element>: { property: value, ... } (an inline entry).
    private static void ApplyStyleValue(
        IReadOnlyList<string> fullPathSegments,
        string rawValue,
        int lineNumber,
        string? templateName,
        Dictionary<string, DocumentStyleSpec> styles)
    {
        var rest = string.Join(".", fullPathSegments.Skip(1));
        var trimmed = rawValue.Trim();
        if (DocumentStyles.PropertiesOf(rest) is not null && trimmed.StartsWith('{'))
        {
            foreach (var (property, value) in ParseInlineMap(trimmed, $"styles.{rest}", lineNumber, templateName))
            {
                ApplyStyleProperty(rest, property, value, lineNumber, templateName, styles);
            }

            return;
        }

        var element = string.Join(".", fullPathSegments.Skip(1).SkipLast(1));
        if (fullPathSegments.Count < 3 || DocumentStyles.PropertiesOf(element) is null)
        {
            throw CreateParseException(
                templateName,
                lineNumber,
                $"Unsupported front matter key 'styles.{rest}'; the styles section takes " +
                $"{string.Join(", ", DocumentStyles.Elements.Select(entry => entry.Element))}." +
                NameSuggestion.DidYouMean(rest, DocumentStyles.Elements.Select(entry => entry.Element).ToArray()));
        }

        ApplyStyleProperty(element, fullPathSegments[^1], rawValue, lineNumber, templateName, styles);
    }

    private static void ApplyStyleProperty(
        string element,
        string property,
        string rawValue,
        int lineNumber,
        string? templateName,
        Dictionary<string, DocumentStyleSpec> styles)
    {
        element = DocumentStyles.NameOf(element);
        var properties = DocumentStyles.PropertiesOf(element)!;
        var name = properties.FirstOrDefault(candidate => candidate.Equals(property, StringComparison.OrdinalIgnoreCase));
        var key = $"styles.{element}.{name ?? property}";
        if (name is null)
        {
            throw CreateParseException(
                templateName,
                lineNumber,
                $"styles.{element} doesn't take '{property}'; it takes {string.Join(", ", properties)}." +
                NameSuggestion.DidYouMean(property, properties));
        }

        styles[element] = ParseStyleValue(name, rawValue, lineNumber, templateName, key).Over(styles.GetValueOrDefault(element));
    }

    /// <summary>One property of a style (its name as <see cref="DocumentStyles"/> writes it) from its text.</summary>
    internal static DocumentStyleSpec ParseStyleValue(string name, string rawValue, int lineNumber, string? templateName, string key) =>
    name switch
    {
        "fontName" => new DocumentStyleSpec { FontName = ParseYamlScalar(rawValue) },
        "fontSize" => new DocumentStyleSpec { FontSize = ParseYamlDouble(rawValue, lineNumber, templateName, key) },
        "bold" => new DocumentStyleSpec { Bold = ParseBoolean(rawValue, lineNumber, templateName, key) },
        "italic" => new DocumentStyleSpec { Italic = ParseBoolean(rawValue, lineNumber, templateName, key) },
        "color" => new DocumentStyleSpec { Color = ParseYamlScalar(rawValue) },
        "alignment" => new DocumentStyleSpec { Alignment = ParseYamlScalar(rawValue) },
        "spaceBefore" => new DocumentStyleSpec { SpaceBeforeCm = ParseYamlDouble(rawValue, lineNumber, templateName, key) },
        "spaceAfter" => new DocumentStyleSpec { SpaceAfterCm = ParseYamlDouble(rawValue, lineNumber, templateName, key) },
        "lineHeight" => new DocumentStyleSpec { LineHeight = ParseLineHeight(rawValue, lineNumber, templateName, key) },
        "hyphenate" => new DocumentStyleSpec { Hyphenate = ParseHyphenate(rawValue, lineNumber, templateName, key) },
        "evenSpacing" => new DocumentStyleSpec { EvenSpacing = ParseBoolean(rawValue, lineNumber, templateName, key) },
        "firstLineIndent" => new DocumentStyleSpec { FirstLineIndentCm = ParseLength(rawValue, lineNumber, templateName, key) },
        "padding" => new DocumentStyleSpec { PaddingCm = ParseLength(rawValue, lineNumber, templateName, key) },
        "boxSpaceBefore" => new DocumentStyleSpec { BoxSpaceBeforeCm = ParseLength(rawValue, lineNumber, templateName, key) },
        "boxSpaceAfter" => new DocumentStyleSpec { BoxSpaceAfterCm = ParseLength(rawValue, lineNumber, templateName, key) },
        "border" => new DocumentStyleSpec { Border = ParseQuoteBorder(rawValue, lineNumber, templateName, key) },
        "keepTogether" => new DocumentStyleSpec { KeepTogether = ParseBoolean(rawValue, lineNumber, templateName, key) },
        "keepWithNext" => new DocumentStyleSpec { KeepWithNext = ParseBoolean(rawValue, lineNumber, templateName, key) },
        "header" => new DocumentStyleSpec { ShowHeader = ParseBoolean(rawValue, lineNumber, templateName, key) },
        "footer" => new DocumentStyleSpec { ShowFooter = ParseBoolean(rawValue, lineNumber, templateName, key) },
        "pageNumber" => new DocumentStyleSpec { ShowPageNumber = ParseBoolean(rawValue, lineNumber, templateName, key) },
        "pageBreakBefore" => new DocumentStyleSpec { PageBreakBefore = ParsePageBreakBefore(rawValue, lineNumber, templateName, key) },
        "thickness" => new DocumentStyleSpec { Thickness = ParsePositive(rawValue, lineNumber, templateName, key) },
        "width" => new DocumentStyleSpec { WidthCm = ParsePositive(rawValue, lineNumber, templateName, key) },
        "text" => new DocumentStyleSpec { Text = ParseYamlScalar(rawValue) },
        "atPageTop" => new DocumentStyleSpec { AtPageTop = ParseBoolean(rawValue, lineNumber, templateName, key) },
        "borderColor" => new DocumentStyleSpec { BorderColor = ParseYamlScalar(rawValue) },
        _ => new DocumentStyleSpec { Background = ParseYamlScalar(rawValue) },
    };

    /// <summary>The values of <c>page.footnotes</c>.</summary>
    internal static readonly string[] FootnotePlaces = ["page", "end"];

    // Whether notes go at the bottom of their page. 'true' and 'false' are the values from before.
    private static bool ParseFootnotePlace(string rawValue, int lineNumber, string? templateName)
    {
        var value = ParseYamlScalar(rawValue);
        var place = FootnotePlaces.FirstOrDefault(known => known.Equals(value, StringComparison.OrdinalIgnoreCase));
        if (place is not null)
        {
            return place == FootnotePlaces[0];
        }

        throw CreateParseException(
            templateName,
            lineNumber,
            KnownNames.OldFootnotesMessage(value) ??
            $"page.footnotes takes {string.Join(" or ", FootnotePlaces)} (at the bottom of the page, or at the end), not '{value}'.");
    }

    /// <summary>The values of <c>pageBreakBefore</c> in a heading style.</summary>
    internal static readonly string[] PageBreakBeforeValues = ["true", "right", "left", "false"];

    private static string ParsePageBreakBefore(string rawValue, int lineNumber, string? templateName, string keyName)
    {
        var value = ParseYamlScalar(rawValue);
        return PageBreakBeforeValues.FirstOrDefault(known => known.Equals(value, StringComparison.OrdinalIgnoreCase))
            ?? throw CreateParseException(templateName, lineNumber, $"{keyName} takes {string.Join(", ", PageBreakBeforeValues)}, not '{value}'.");
    }

    // '{ a: 1, b: "x, y" }': the pairs in order, values as written (quotes kept for ParseYamlScalar).
    private static List<(string Key, string Value)> ParseInlineMap(string text, string label, int lineNumber, string? templateName)
    {
        if (!text.EndsWith('}'))
        {
            throw CreateParseException(templateName, lineNumber, $"{label}: an inline entry ends with '}}'.");
        }

        var pairs = new List<(string, string)>();
        var body = text[1..^1];
        var start = 0;
        char? quote = null;
        for (var i = 0; i <= body.Length; i++)
        {
            if (i < body.Length && quote is { } open)
            {
                quote = body[i] == open ? null : quote;
                continue;
            }

            if (i < body.Length && body[i] is '"' or '\'')
            {
                quote = body[i];
                continue;
            }

            if (i < body.Length && body[i] != ',')
            {
                continue;
            }

            var pair = body[start..i].Trim();
            start = i + 1;
            if (pair.Length == 0)
            {
                continue;
            }

            var colon = pair.IndexOf(':');
            if (colon <= 0)
            {
                throw CreateParseException(templateName, lineNumber, $"{label}: '{pair}' is not a 'key: value' pair.");
            }

            pairs.Add((pair[..colon].Trim(), pair[(colon + 1)..].Trim()));
        }

        return pairs;
    }

    /// <summary>The limits of a line height, as a multiple of the font size.</summary>
    internal const double MinimumLineHeight = 1, MaximumLineHeight = 3;

    private static double ParseLineHeight(string rawValue, int lineNumber, string? templateName, string keyName)
    {
        var value = ParseYamlDouble(rawValue, lineNumber, templateName, keyName);
        return value is >= MinimumLineHeight and <= MaximumLineHeight
            ? value
            : throw CreateParseException(templateName, lineNumber,
                $"{keyName} takes a multiple of the font size from 1 to 3 (such as 1.4), not '{ParseYamlScalar(rawValue)}'.");
    }

    // 'true', 'false' or a language with hyphenation patterns, in lower case except for a region ('en-GB').
    private static string ParseHyphenate(string rawValue, int lineNumber, string? templateName, string keyName)
    {
        var value = ParseYamlScalar(rawValue);
        if (value.ToLowerInvariant() is HyphenationLanguages.On or HyphenationLanguages.Off)
        {
            return value.ToLowerInvariant();
        }

        return HyphenationLanguages.PatternsOf(value) is not null
            ? value
            : throw CreateParseException(templateName, lineNumber,
                $"{keyName} takes 'true' (the language of 'culture'), 'false' or a language with hyphenation patterns " +
                $"({string.Join(", ", HyphenationLanguages.Names)}), not '{value}'.");
    }

    private static bool ParseBoolean(string rawValue, int lineNumber, string? templateName, string keyName) =>
        ParseYamlScalar(rawValue).ToLowerInvariant() switch
        {
            "true" => true,
            "false" => false,
            var other => throw CreateParseException(templateName, lineNumber, $"{keyName} takes 'true' or 'false', not '{other}'."),
        };

    // A length in cm that is zero or more.
    private static double ParseLength(string rawValue, int lineNumber, string? templateName, string keyName)
    {
        var value = ParseYamlDouble(rawValue, lineNumber, templateName, keyName);
        return value >= 0 ? value : throw CreateParseException(templateName, lineNumber, $"{keyName} can't be negative.");
    }

    private static double ParsePositive(string rawValue, int lineNumber, string? templateName, string keyName)
    {
        var value = ParseYamlDouble(rawValue, lineNumber, templateName, keyName);
        return value > 0 && double.IsFinite(value) ? value : throw CreateParseException(templateName, lineNumber, $"{keyName} must be greater than zero.");
    }

    /// <summary>The values of <c>styles.quote.border</c>.</summary>
    internal static readonly string[] QuoteBorders = ["left", "box", "none"];

    private static string ParseQuoteBorder(string rawValue, int lineNumber, string? templateName, string keyName)
    {
        var value = ParseYamlScalar(rawValue);
        return QuoteBorders.FirstOrDefault(border => border.Equals(value, StringComparison.OrdinalIgnoreCase))
            ?? throw CreateParseException(templateName, lineNumber,
                $"{keyName} takes {string.Join(", ", QuoteBorders)}, not '{value}'." + NameSuggestion.DidYouMean(value, QuoteBorders));
    }

    private static double ParseYamlDouble(string rawValue, int lineNumber, string? templateName, string keyName)
    {
        var value = ParseYamlScalar(rawValue);
        if (!double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var number))
        {
            throw CreateParseException(
                templateName,
                lineNumber,
                $"{keyName} takes a number, not '{value}'.");
        }

        return number;
    }

    internal static string ParseYamlScalar(string rawValue)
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
        bool? Tagged,
        int OutlineLevels,
        PdfAccessibility? Accessibility,
        IReadOnlyDictionary<string, DocumentStyleSpec> Styles,
        MarkdownSettings Markdown,
        DataShape? Data,
        IReadOnlyList<TemplateCheck> Checks,
        IReadOnlyDictionary<string, int> Lines,
        int BodyStartIndex,
        string? Brand,
        bool Locked);

    private sealed class PageDraft
    {
        public string? Size { get; set; }

        public double? WidthCm { get; set; }

        public double? HeightCm { get; set; }

        public double? MarginTopCm { get; set; }

        public double? MarginBottomCm { get; set; }

        public double? MarginLeftCm { get; set; }

        public double? MarginRightCm { get; set; }

        public bool? FacingPages { get; set; }

        public bool? Footnotes { get; set; }

        public string? SidesKey { get; set; }

        public string? MirroredKey { get; set; }

        public DocumentPageSpec ToSpec()
        {
            return new DocumentPageSpec
            {
                Size = Size,
                WidthCm = WidthCm,
                HeightCm = HeightCm,
                MarginTopCm = MarginTopCm,
                MarginBottomCm = MarginBottomCm,
                MarginLeftCm = MarginLeftCm,
                MarginRightCm = MarginRightCm,
                FacingPages = FacingPages,
                Footnotes = Footnotes,
                SidesKey = SidesKey,
                MirroredKey = MirroredKey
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

        public string? TextColor { get; set; }

        public double? FontSize { get; set; }

        public string? AccentColor { get; set; }

        public string? HeaderText { get; set; }

        public string? FooterText { get; set; }

        public string? FirstPageHeaderText { get; set; }

        public string? FirstPageFooterText { get; set; }

        public string? PageNumberText { get; set; }

        public double? LineHeight { get; set; }

        public IReadOnlyList<string>? FallbackFonts { get; set; }

        public string? Hyphenate { get; set; }

        public bool? EvenSpacing { get; set; }

        public bool? Ligatures { get; set; }

        public bool? KernStandardFonts { get; set; }

        public DocumentThemeSpec ToSpec()
        {
            return new DocumentThemeSpec
            {
                FontName = FontName,
                CodeFontName = CodeFontName,
                TextColor = TextColor,
                FontSize = FontSize,
                AccentColor = AccentColor,
                HeaderText = HeaderText,
                FooterText = FooterText,
                FirstPageHeaderText = FirstPageHeaderText,
                FirstPageFooterText = FirstPageFooterText,
                PageNumberText = PageNumberText,
                LineHeight = LineHeight,
                FallbackFonts = FallbackFonts,
                Hyphenate = Hyphenate,
                EvenSpacing = EvenSpacing,
                Ligatures = Ligatures,
                KernStandardFonts = KernStandardFonts,
            };
        }
    }
}
