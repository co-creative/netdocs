using System.Globalization;
using System.Text;
using Net.Code.Pdf.Templating.Models;

namespace Net.Code.Pdf.Templating.Services;

/// <summary>
/// Brand files: the look keys (<see cref="BrandKeys"/>) in a YAML file a template names with <c>brand:</c>. The brand's
/// values apply first and the template's override them key by key, each override a <c>BRAND_OVERRIDE</c> warning (an
/// error when the brand is locked).
/// </summary>
internal static partial class MarkdownTemplateParser
{
    /// <summary>The top-level keys a brand file takes, as the docs write them.</summary>
    internal static readonly string[] BrandKeys = ["page", "fonts", "theme", "styles", "culture", "locked"];

    // A key at the top of a brand file must be a look key: content keys describe the document, so they stay in the template.
    private static void EnsureBrandKey(string trimmed, int lineNumber, string? brandName)
    {
        var separator = trimmed.IndexOf(':');
        var key = ParseYamlScalar(separator > 0 ? trimmed[..separator] : trimmed);
        if (BrandKeys.Contains(key, StringComparer.OrdinalIgnoreCase))
        {
            return;
        }

        throw CreateParseException(
            brandName,
            lineNumber,
            $"A brand file can't set '{key}'; it takes {string.Join(", ", BrandKeys)}. Content keys (documentTitle, " +
            "conformance, tagged, accessibility, markdown, data, checks) stay in the template, and a brand file can't name another brand." +
            NameSuggestion.DidYouMean(key, BrandKeys));
    }

    /// <summary>
    /// Reads the template's brand file, when it names one, and merges it with the template's front matter: the look
    /// with the template's values over the brand's, where every value came from, and the override warnings.
    /// </summary>
    private static BrandedLook ApplyBrand(
        FrontMatter template,
        IReadOnlyList<TemplateLine> templateLines,
        string? templateName,
        IAssetProvider? assets)
    {
        var templateValues = LookEntries(template);
        CheckSideMargins(template.Page, template.Lines, templateName);
        if (template.Brand is not { } brandPath)
        {
            CheckMirroredMargins(template.Page, template.Lines, templateName);
            return new BrandedLook(
                template,
                null,
                templateValues.Select(entry => new LookValue(entry.Key, entry.Value, LookSource.Template, entry.Line)).ToArray(),
                []);
        }

        var brandLine = template.Lines.GetValueOrDefault("brand", 1);
        var brand = LoadBrand(brandPath, brandLine, templateLines, templateName, assets);
        var brandValues = LookEntries(brand);
        var brandByKey = brandValues.ToDictionary(entry => entry.Key, StringComparer.OrdinalIgnoreCase);

        var overrides = templateValues.Where(entry => brandByKey.ContainsKey(entry.Key)).ToArray();
        if (brand.Locked && overrides.Length != 0)
        {
            var first = overrides[0];
            throw CreateParseException(
                templateName,
                first.Line,
                $"{first.Key} can't be set here: the brand '{brandPath}' is locked and sets it (line " +
                $"{brandByKey[first.Key].Line.ToString(CultureInfo.InvariantCulture)} of the brand file). Remove it from the template.");
        }

        var warnings = overrides
            .GroupBy(entry => entry.Line)
            .Select(group => OverrideWarning(group.ToArray(), brandByKey, brandPath, templateLines))
            .ToArray();

        // Keys the template sets keep their line; the brand's own keys point at the template's brand line, so an error
        // in a brand value still has a line in the template (messages name the brand file and its line, see DocumentTemplate).
        var lines = new Dictionary<string, int>(template.Lines, StringComparer.OrdinalIgnoreCase);
        var brandKeyLines = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var (key, line) in brand.Lines)
        {
            if (lines.TryAdd(key, brandLine))
            {
                brandKeyLines[key] = line;
            }
        }

        var templateKeys = templateValues.Select(entry => entry.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var values = brandValues
            .Where(entry => !templateKeys.Contains(entry.Key))
            .Select(entry => new LookValue(entry.Key, entry.Value, LookSource.Brand, entry.Line))
            .Concat(templateValues.Select(entry => new LookValue(entry.Key, entry.Value, LookSource.Template, entry.Line)))
            .ToArray();

        var merged = template with
        {
            Page = MergePage(brand.Page, template.Page),
            Theme = MergeTheme(brand.Theme, template.Theme),
            Fonts = MergeFonts(brand.Fonts, template.Fonts),
            Culture = template.Culture ?? brand.Culture,
            Styles = MergeStyles(brand.Styles, template.Styles),
            Lines = lines,
        };

        CheckSideMargins(merged.Page, merged.Lines, templateName);
        CheckMirroredMargins(merged.Page, merged.Lines, templateName);
        return new BrandedLook(merged, new TemplateBrand(brandPath, brandLine, brand.Locked, brandKeyLines), values, warnings);
    }

    private static FrontMatter LoadBrand(
        string path,
        int brandLine,
        IReadOnlyList<TemplateLine> templateLines,
        string? templateName,
        IAssetProvider? assets)
    {
        string text;
        try
        {
            var bytes = new AssetLoader(assets ?? InMemoryAssetProvider.Empty).ReadAll(path, "brand");
            using var reader = new StreamReader(new MemoryStream(bytes), Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
            text = reader.ReadToEnd();
        }
        catch (Exception ex) when (ex is not (OperationCanceledException or OutOfMemoryException or DocumentTemplateException))
        {
            var reason = ex is FileNotFoundException ? ex.Message : $"brand '{path}' can't be read: {ex.Message}";
            throw CreateParseException(templateName, brandLine, reason);
        }

        var lines = text
            .Replace("\r\n", "\n", StringComparison.Ordinal)
            .Replace('\r', '\n')
            .Split('\n')
            .Select((line, index) => new TemplateLine(line, index + 1))
            .ToArray();

        // A YAML document may start with '---' and end with '---' or '...'.
        var start = lines.Length != 0 && lines[0].Text.TrimEnd() == "---" ? 1 : 0;
        var end = Array.FindIndex(lines, start, line => line.Text.TrimEnd() is "---" or "...");
        if (end < 0)
        {
            end = lines.Length;
        }

        FrontMatter brand;
        try
        {
            brand = ParseFrontMatterLines(lines, start, end, path, brandFile: true);
        }
        catch (DocumentTemplateException ex)
        {
            throw BrandFileException(ex, path, brandLine, templateLines, templateName);
        }

        // Font paths in a brand file are relative to the brand file's folder.
        var folder = FolderOf(path);
        return brand with
        {
            Fonts = brand.Fonts.Select(font => new DocumentFontFamilySpec
            {
                Name = font.Name,
                Regular = RelativeTo(folder, font.Regular),
                Bold = RelativeTo(folder, font.Bold),
                Italic = RelativeTo(folder, font.Italic),
                BoldItalic = RelativeTo(folder, font.BoldItalic),
            }).ToArray(),
        };
    }

    /// <summary>
    /// An error in the brand file, reported on the template's <c>brand:</c> line: the message names the brand file and
    /// its line, and the diagnostic's range is the <c>brand:</c> line (no fixes: they would edit the wrong file).
    /// </summary>
    private static DocumentTemplateException BrandFileException(
        DocumentTemplateException inner,
        string path,
        int brandLine,
        IReadOnlyList<TemplateLine> templateLines,
        string? templateName)
    {
        var prefix = $"Markdown template parsing failed at '{path}' line {inner.Line?.ToString(CultureInfo.InvariantCulture)}: ";
        var detail = inner.Message.StartsWith(prefix, StringComparison.Ordinal) ? inner.Message[prefix.Length..] : inner.Message;
        var message = $"in brand file '{path}' at line {inner.Line?.ToString(CultureInfo.InvariantCulture)}: {detail}";
        var exception = CreateParseException(templateName, brandLine, message);

        var text = brandLine <= templateLines.Count ? templateLines[brandLine - 1].Text : string.Empty;
        var first = text.Length - text.TrimStart().Length;
        var last = text.TrimEnd().Length;
        exception.Diagnostics =
        [
            new TemplateDiagnostic(TemplateDiagnosticSeverity.Error, TemplateDiagnostic.ErrorCode, brandLine, message)
            {
                Column = first + 1,
                EndColumn = Math.Max(last, first) + 1,
            },
        ];
        return exception;
    }

    // One warning per template line: the key as written there, the template's and the brand's values, and an unsafe fix
    // that removes the line (and the sections it leaves empty), so the brand's values apply.
    private static TemplateWarning OverrideWarning(
        IReadOnlyList<LookEntry> entries,
        IReadOnlyDictionary<string, LookEntry> brand,
        string brandPath,
        IReadOnlyList<TemplateLine> lines)
    {
        var line = entries[0].Line;
        var text = lines[line - 1].Text;
        var first = text.Length - text.TrimStart().Length;
        var last = text.TrimEnd().Length;
        var written = text[first..].Split(':')[0].Trim();

        var parts = entries.Select(entry =>
            $"{entry.Key} is {entry.Value} here and {brand[entry.Key].Value} in the brand (line " +
            $"{brand[entry.Key].Line.ToString(CultureInfo.InvariantCulture)})");
        var message = $"The template overrides its brand '{brandPath}': {string.Join("; ", parts)}. Remove '{written}' " +
            "to use the brand's look, or keep it if this template must differ.";

        var (removeFrom, removeTo) = RemovalLines(lines, line);
        var removal = new TextEdit(removeFrom, 1, removeTo + 1, 1, string.Empty);
        return new TemplateWarning(TemplateWarningCodes.BrandOverride, line, message)
        {
            Column = first + 1,
            EndLine = line,
            EndColumn = last + 1,
            Fixes = [new TemplateFix($"Remove '{written}' (use the brand's value)", [removal], safe: false)],
        };
    }

    // The front matter lines to remove with a key: its line, then each parent section left without other keys.
    private static (int From, int To) RemovalLines(IReadOnlyList<TemplateLine> lines, int line)
    {
        var from = line;
        var to = line;
        while (true)
        {
            var indent = IndentOf(lines[from - 1].Text);
            if (indent == 0)
            {
                return (from, to);
            }

            // The parent: the nearest line above with less indentation.
            var parent = from - 1;
            while (parent >= 1 && (IsBlankOrComment(lines[parent - 1].Text) || IndentOf(lines[parent - 1].Text) >= indent))
            {
                parent--;
            }

            if (parent < 1 || lines[parent - 1].Text == "---")
            {
                return (from, to);
            }

            var parentIndent = IndentOf(lines[parent - 1].Text);
            for (var child = parent + 1; child <= lines.Count && lines[child - 1].Text != "---"; child++)
            {
                var childText = lines[child - 1].Text;
                if (IsBlankOrComment(childText))
                {
                    continue;
                }

                if (IndentOf(childText) <= parentIndent)
                {
                    break;
                }

                if (child < from || child > to)
                {
                    return (from, to);
                }
            }

            from = parent;
        }
    }

    private static bool IsBlankOrComment(string text) => string.IsNullOrWhiteSpace(text) || text.TrimStart().StartsWith('#');

    private static int IndentOf(string text) => text.Length - text.TrimStart(' ').Length;

    /// <summary>The folder of an asset path (up to its last <c>/</c> or <c>\</c>), empty for a file name.</summary>
    private static string FolderOf(string path)
    {
        var separator = path.LastIndexOfAny(['/', '\\']);
        return separator < 0 ? string.Empty : path[..separator];
    }

    /// <summary>
    /// <paramref name="path"/> relative to <paramref name="folder"/>, joined with <c>/</c> and with <c>.</c> and
    /// <c>..</c> segments folded where they can be (leading <c>..</c> stay). Rooted paths and URIs are kept as they are.
    /// The result is still read through the asset provider, so it stays confined to the provider's root.
    /// </summary>
    internal static string? RelativeTo(string folder, string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || folder.Length == 0 ||
            path[0] is '/' or '\\' || path.Contains(':', StringComparison.Ordinal))
        {
            return path;
        }

        var segments = new List<string>();
        foreach (var segment in $"{folder}/{path}".Split(['/', '\\']))
        {
            if (segment is "" or ".")
            {
                continue;
            }

            if (segment == ".." && segments.Count != 0 && segments[^1] != "..")
            {
                segments.RemoveAt(segments.Count - 1);
                continue;
            }

            segments.Add(segment);
        }

        return string.Join('/', segments);
    }

    // With facing pages the margins at the sides are inner and outer: left and right would be wrong on every other page.
    private static void CheckSideMargins(DocumentPageSpec? page, IReadOnlyDictionary<string, int> lines, string? templateName)
    {
        if (page is { FacingPages: true, SidesKey: { } key })
        {
            throw CreateParseException(templateName, lines.GetValueOrDefault($"page.{key}", 1), KnownNames.SideMarginMessage(key));
        }
    }

    private static void CheckMirroredMargins(DocumentPageSpec? page, IReadOnlyDictionary<string, int> lines, string? templateName)
    {
        if (page is { FacingPages: not true, MirroredKey: { } key })
        {
            throw CreateParseException(
                templateName,
                lines.GetValueOrDefault($"page.{key}", 1),
                $"page.{key} is for facing pages: set page.facingPages: true, or write page.{(key == "marginInner" ? "marginLeft" : "marginRight")}.");
        }
    }

    private static DocumentPageSpec? MergePage(DocumentPageSpec? brand, DocumentPageSpec? template) =>
        brand is null ? template : template is null ? brand : new DocumentPageSpec
        {
            Size = template.Size ?? brand.Size,
            WidthCm = template.WidthCm ?? brand.WidthCm,
            HeightCm = template.HeightCm ?? brand.HeightCm,
            MarginTopCm = template.MarginTopCm ?? brand.MarginTopCm,
            MarginBottomCm = template.MarginBottomCm ?? brand.MarginBottomCm,
            MarginLeftCm = template.MarginLeftCm ?? brand.MarginLeftCm,
            MarginRightCm = template.MarginRightCm ?? brand.MarginRightCm,
            FacingPages = template.FacingPages ?? brand.FacingPages,
            Footnotes = template.Footnotes ?? brand.Footnotes,
            SidesKey = template.SidesKey ?? brand.SidesKey,
            MirroredKey = template.MirroredKey ?? brand.MirroredKey,
        };

    // Element by element, property by property: the template's over the brand's.
    private static Dictionary<string, DocumentStyleSpec> MergeStyles(
        IReadOnlyDictionary<string, DocumentStyleSpec> brand,
        IReadOnlyDictionary<string, DocumentStyleSpec> template)
    {
        var merged = new Dictionary<string, DocumentStyleSpec>(brand, StringComparer.OrdinalIgnoreCase);
        foreach (var (element, style) in template)
        {
            merged[element] = style.Over(merged.GetValueOrDefault(element));
        }

        return merged;
    }

    private static DocumentThemeSpec? MergeTheme(DocumentThemeSpec? brand, DocumentThemeSpec? template) =>
        brand is null ? template : template is null ? brand : new DocumentThemeSpec
        {
            FontName = template.FontName ?? brand.FontName,
            CodeFontName = template.CodeFontName ?? brand.CodeFontName,
            TextColor = template.TextColor ?? brand.TextColor,
            FontSize = template.FontSize ?? brand.FontSize,
            AccentColor = template.AccentColor ?? brand.AccentColor,
            HeaderText = template.HeaderText ?? brand.HeaderText,
            FooterText = template.FooterText ?? brand.FooterText,
            FirstPageHeaderText = template.FirstPageHeaderText ?? brand.FirstPageHeaderText,
            FirstPageFooterText = template.FirstPageFooterText ?? brand.FirstPageFooterText,
            PageNumberText = template.PageNumberText ?? brand.PageNumberText,
            LineHeight = template.LineHeight ?? brand.LineHeight,
            FallbackFonts = template.FallbackFonts ?? brand.FallbackFonts,
            Hyphenate = template.Hyphenate ?? brand.Hyphenate,
            EvenSpacing = template.EvenSpacing ?? brand.EvenSpacing,
            Ligatures = template.Ligatures ?? brand.Ligatures,
            KernStandardFonts = template.KernStandardFonts ?? brand.KernStandardFonts,
        };

    // The brand's families first, in its order, each style from the template when it sets one; then the template's own.
    private static DocumentFontFamilySpec[] MergeFonts(IReadOnlyList<DocumentFontFamilySpec> brand, IReadOnlyList<DocumentFontFamilySpec> template)
    {
        var merged = brand.Select(family =>
        {
            var own = template.FirstOrDefault(font => font.Name.Equals(family.Name, StringComparison.OrdinalIgnoreCase));
            return own is null ? family : new DocumentFontFamilySpec
            {
                Name = family.Name,
                Regular = own.Regular ?? family.Regular,
                Bold = own.Bold ?? family.Bold,
                Italic = own.Italic ?? family.Italic,
                BoldItalic = own.BoldItalic ?? family.BoldItalic,
            };
        });
        var rest = template.Where(font => !brand.Any(family => family.Name.Equals(font.Name, StringComparison.OrdinalIgnoreCase)));
        return [.. merged, .. rest];
    }

    /// <summary>
    /// The look values a front matter sets, one per property in a fixed order (<c>culture</c>, <c>page.*</c>,
    /// <c>theme.*</c>, <c>styles.*</c>, <c>fonts.*</c>), each with its line. <c>page.margins</c>
    /// sets the four margins.
    /// </summary>
    private static List<LookEntry> LookEntries(FrontMatter frontMatter)
    {
        var entries = new List<LookEntry>();
        var lines = frontMatter.Lines;
        void Add(string key, string? value, params string[] writtenAs)
        {
            if (value is null)
            {
                return;
            }

            // The last line that set it: a key written twice (or after margins) wins.
            var line = writtenAs.Prepend(key).Select(name => lines.GetValueOrDefault(name)).Max();
            entries.Add(new LookEntry(key, value, line));
        }

        static string? Flag(bool? value) => value is { } set ? (set ? "true" : "false") : null;

        Add("culture", frontMatter.Culture?.Name);
        var page = frontMatter.Page;
        Add("page.size", page?.Size);
        Add("page.width", Format(page?.WidthCm));
        Add("page.height", Format(page?.HeightCm));
        Add("page.marginTop", Format(page?.MarginTopCm), "page.margins");
        Add("page.marginBottom", Format(page?.MarginBottomCm), "page.margins");
        Add("page.marginLeft", Format(page?.MarginLeftCm), "page.margins", "page.marginInner");
        Add("page.marginRight", Format(page?.MarginRightCm), "page.margins", "page.marginOuter");
        Add("page.facingPages", page?.FacingPages is { } facing ? (facing ? "true" : "false") : null);
        Add("page.footnotes", page?.Footnotes is { } footnotes ? footnotes.ToString().ToLowerInvariant() : null);
        var theme = frontMatter.Theme;
        Add("theme.fontName", theme?.FontName);
        Add("theme.codeFontName", theme?.CodeFontName);
        Add("theme.fontSize", Format(theme?.FontSize));
        Add("theme.textColor", theme?.TextColor);
        Add("theme.accentColor", theme?.AccentColor);
        Add("theme.headerText", theme?.HeaderText);
        Add("theme.footerText", theme?.FooterText);
        Add("theme.firstPageHeaderText", theme?.FirstPageHeaderText);
        Add("theme.firstPageFooterText", theme?.FirstPageFooterText);
        Add("theme.pageNumberText", theme?.PageNumberText);
        Add("theme.lineHeight", Format(theme?.LineHeight));
        Add("theme.fallbackFonts", theme?.FallbackFonts is { } fallbacks ? "[" + string.Join(", ", fallbacks) + "]" : null);
        Add("theme.hyphenate", theme?.Hyphenate);
        Add("theme.evenSpacing", Flag(theme?.EvenSpacing));
        Add("theme.ligatures", Flag(theme?.Ligatures));
        Add("theme.kernStandardFonts", Flag(theme?.KernStandardFonts));
        foreach (var (element, _) in DocumentStyles.Elements)
        {
            foreach (var (property, value) in frontMatter.Styles.GetValueOrDefault(element)?.SetProperties() ?? [])
            {
                var text = value switch
                {
                    double number => Format(number),
                    bool flag => flag ? "true" : "false",
                    _ => value.ToString(),
                };
                Add($"styles.{element}.{property}", text, $"styles.{element}");
            }
        }

        foreach (var font in frontMatter.Fonts)
        {
            Add($"fonts.{font.Name}.regular", font.Regular);
            Add($"fonts.{font.Name}.bold", font.Bold);
            Add($"fonts.{font.Name}.italic", font.Italic);
            Add($"fonts.{font.Name}.boldItalic", font.BoldItalic);
        }

        return entries;
    }

    internal static string? Format(double? value) => value?.ToString(CultureInfo.InvariantCulture);

    private sealed record LookEntry(string Key, string Value, int Line);

    private sealed record BrandedLook(
        FrontMatter FrontMatter,
        TemplateBrand? Brand,
        IReadOnlyList<LookValue> Values,
        IReadOnlyList<TemplateWarning> Warnings);
}

/// <summary>
/// The brand file a template uses: its path as written, the template line of <c>brand:</c>, whether it is locked, and
/// the brand file's line of every key the brand supplies (not overridden by the template).
/// </summary>
internal sealed record TemplateBrand(string Path, int Line, bool Locked, IReadOnlyDictionary<string, int> KeyLines);

/// <summary>Where a look value comes from.</summary>
internal enum LookSource
{
    Default,
    Template,
    Brand,
}

/// <summary>
/// A look value in effect (<c>theme.fontSize</c>, <c>fonts.Lato.regular</c>, ...), as text, with its source and its line
/// there (the template's, or the brand file's; 0 for a default).
/// </summary>
internal sealed record LookValue(string Key, string Value, LookSource Source, int Line);
