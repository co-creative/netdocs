using System.Text.RegularExpressions;
using Net.Code.Pdf.Templating.Models;
using Net.Code.Pdf.Templating.Rendering.Fonts;
using Net.Code.Pdf.Templating.Rendering.Hyphenation;
using Net.Code.Pdf.Templating.Rendering.Layout;
using Net.Code.Pdf.Templating.Rendering.Reporting;

namespace Net.Code.Pdf.Templating.Validation;

internal static partial class DocumentTemplateSpecValidator
{
    private static readonly string[] TableBorders = ["grid", "rows", "none"];

    /// <summary>
    /// Template-level checks, which don't depend on a data record: theme, page, font declarations,
    /// <c>theme.fontName</c> and the <c>styles</c> section. Run once per template, when it is parsed.
    /// </summary>
    public static IReadOnlyList<string> ValidateTemplate(
        DocumentThemeSpec? theme,
        DocumentPageSpec? page,
        IReadOnlyList<DocumentFontFamilySpec> fonts,
        IReadOnlyDictionary<string, DocumentStyleSpec>? styles = null)
    {
        ArgumentNullException.ThrowIfNull(fonts);

        var errors = new List<string>();
        ValidateTheme(theme, errors);
        ValidateFonts(theme, fonts, styles, errors);
        ValidatePage(page, errors);
        ValidateStyles(styles, errors);
        return errors;
    }

    // The values of the styles section; their fonts are checked with the other fonts.
    private static void ValidateStyles(IReadOnlyDictionary<string, DocumentStyleSpec>? styles, ICollection<string> errors)
    {
        foreach (var (element, _) in DocumentStyles.Elements)
        {
            if (styles?.GetValueOrDefault(element) is not { } style)
            {
                continue;
            }

            ValidateStyle(style, $"styles.{element}", errors);
        }
    }

    // The values of a style, or of the text properties a :::paragraph sets itself.
    private static void ValidateStyle(DocumentStyleSpec style, string key, ICollection<string> errors)
    {
        if (style.FontSize is <= 0)
        {
            errors.Add($"{key}.fontSize must be greater than zero.");
        }

        foreach (var (value, property) in new[] { (style.Color, "color"), (style.Background, "background"), (style.BorderColor, "borderColor") })
        {
            if (value is not null && !HexColorPattern().IsMatch(value))
            {
                errors.Add($"{key}.{property} must be in #RRGGBB format.");
            }
        }

        ValidateAlignment(style.Alignment, $"{key}.alignment", errors);
        foreach (var (value, property) in new[] { (style.SpaceBeforeCm, "spaceBefore"), (style.SpaceAfterCm, "spaceAfter") })
        {
            if (value is < 0)
            {
                errors.Add($"{key}.{property} can't be negative.");
            }
        }
    }

    /// <summary>
    /// The checks of one block's attributes, which are written in the template and don't depend on a record:
    /// positioning, sizes, styling, alignment, heading level, spacing, table borders and column widths. Run once per
    /// template, on a block built from the template without data; <paramref name="label"/> starts every message.
    /// </summary>
    public static IReadOnlyList<string> ValidateBlockAttributes(DocumentBlockSpec block, string label)
    {
        ArgumentNullException.ThrowIfNull(block);

        var errors = new List<string>();
        ValidateBlockAttributes(block, label, errors);
        return errors;
    }

    /// <summary>
    /// Record-dependent checks of a bound document: its blocks' content (text, image path, table rows) and the text
    /// the standard fonts must be able to show. The theme, page, fonts and block attributes were checked once by
    /// <see cref="ValidateTemplate"/> and <see cref="ValidateBlockAttributes(DocumentBlockSpec, string)"/>.
    /// </summary>
    public static IReadOnlyList<string> ValidateRecord(DocumentTemplateSpec spec)
    {
        ArgumentNullException.ThrowIfNull(spec);

        var errors = new List<string>();
        errors.AddRange(HyphenationLanguages.Validate(spec.Theme?.Hyphenate, spec.Styles, spec.Culture));
        for (var index = 0; index < spec.Blocks.Count; index++)
        {
            if (spec.Blocks[index].Look?.Hyphenate is { } hyphenate &&
                HyphenationLanguages.Validate($"blocks[{index}].hyphenate", hyphenate, spec.Theme?.Hyphenate, spec.Culture) is { } error)
            {
                errors.Add(error);
            }
        }

        ValidateBlocks(spec.Blocks, errors);
        ValidateStandardFontText(spec, errors);
        return errors;
    }

    /// <summary>The font checks of <see cref="ValidateTemplate"/> alone: declarations and <c>theme.fontName</c>.</summary>
    public static IReadOnlyList<string> ValidateFonts(
        DocumentThemeSpec? theme,
        IReadOnlyList<DocumentFontFamilySpec> fonts,
        IReadOnlyDictionary<string, DocumentStyleSpec>? styles = null)
    {
        ArgumentNullException.ThrowIfNull(fonts);

        var errors = new List<string>();
        ValidateFonts(theme, fonts, styles, errors);
        return errors;
    }

    private static void ValidateFonts(
        DocumentThemeSpec? theme,
        IReadOnlyList<DocumentFontFamilySpec> fonts,
        IReadOnlyDictionary<string, DocumentStyleSpec>? styles,
        ICollection<string> errors)
    {
        foreach (var font in fonts)
        {
            var label = $"fonts.{font.Name}";
            if (string.IsNullOrWhiteSpace(font.Regular))
            {
                errors.Add($"{label}.regular is required.");
            }

            ValidateFontFile(font.Regular, $"{label}.regular", errors);
            ValidateFontFile(font.Bold, $"{label}.bold", errors);
            ValidateFontFile(font.Italic, $"{label}.italic", errors);
            ValidateFontFile(font.BoldItalic, $"{label}.boldItalic", errors);
        }

        if (!FontRegistry.TryResolve(theme?.FontName, fonts, out _))
        {
            errors.Add(FontRegistry.UnknownFontMessage(theme?.FontName ?? string.Empty));
        }

        if (!FontRegistry.TryResolveCode(theme?.CodeFontName, fonts, out _))
        {
            errors.Add(FontRegistry.UnknownFontMessage(theme?.CodeFontName ?? string.Empty, "theme.codeFontName"));
        }

        foreach (var (element, _) in DocumentStyles.Elements)
        {
            if (styles?.GetValueOrDefault(element)?.FontName is { } name && !FontRegistry.TryResolve(name, fonts, out _))
            {
                errors.Add(FontRegistry.UnknownFontMessage(name, $"styles.{element}.fontName"));
            }
        }

        // A fallback is embedded: a declared family, never a standard font.
        for (var i = 0; i < (theme?.FallbackFonts?.Count ?? 0); i++)
        {
            var name = theme!.FallbackFonts![i];
            if (!FontRegistry.TryResolve(name, fonts, out var fallback) || fallback.IsStandard)
            {
                errors.Add($"theme.fallbackFonts[{i}] '{name}' is not a font family declared in the fonts section; a fallback font is embedded, so it can't be a standard font.");
            }
        }
    }

    private static void ValidateFontFile(string? path, string label, ICollection<string> errors)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return;
        }

        if (!FontRegistry.IsFontFileName(path))
        {
            errors.Add($"{label} must be a font file ({FontRegistry.SupportedFontFiles}): '{path}'.");
        }
    }

    // Standard fonts are not embedded and are written with WinAnsiEncoding: only its characters can be shown. Code
    // spans are checked against the code family; everything else against the font of its element's style, else the
    // body family.
    // With fallback fonts a character outside WinAnsi is set in a fallback font; layout fails on one that none has.
    private static void ValidateStandardFontText(DocumentTemplateSpec spec, ICollection<string> errors)
    {
        if (spec.Theme?.FallbackFonts is { Count: > 0 })
        {
            return;
        }

        // The family of the first element (by precedence) whose style names a font, else of the theme's key; null
        // when it is embedded (any character can be shown).
        (ResolvedFontFamily? Family, string Key) FontOf(IEnumerable<string> elements, bool code = false)
        {
            foreach (var element in elements)
            {
                if (spec.Styles.TryGetValue(element, out var style) && style.FontName is { } name)
                {
                    return (FontRegistry.TryResolve(name, spec.Fonts, out var styled) && styled.IsStandard ? styled : null, $"styles.{element}.fontName");
                }
            }

            return code
                ? (FontRegistry.TryResolveCode(spec.Theme?.CodeFontName, spec.Fonts, out var codeFamily) && codeFamily.IsStandard ? codeFamily : null, "theme.codeFontName")
                : (FontRegistry.TryResolve(spec.Theme?.FontName, spec.Fonts, out var body) && body.IsStandard ? body : null, "theme.fontName");
        }

        void Check(string? text, string label, (ResolvedFontFamily? Family, string Key) font, IEnumerable<DocumentSpanSpec>? spans = null)
        {
            if (font.Family is { } family)
            {
                CheckStandardFontText(text, label, family, errors, font.Key, spans);
            }
        }

        var codeSpans = FontOf([], code: true);
        var bands = FontOf([]);
        Check(spec.Theme?.HeaderText, "theme.headerText", bands);
        Check(spec.Theme?.FooterText, "theme.footerText", bands);
        Check(spec.Theme?.FirstPageHeaderText, "theme.firstPageHeaderText", bands);
        Check(spec.Theme?.FirstPageFooterText, "theme.firstPageFooterText", bands);
        Check(spec.Theme?.PageNumberText, "theme.pageNumberText", bands);

        Check(spec.Styles.GetValueOrDefault("divider")?.Text, "styles.divider.text", FontOf(["divider"]));

        // {h1} and {h2} print the chapter and section titles in the band font as well.
        string?[] bandTexts = [spec.Theme?.HeaderText, spec.Theme?.FooterText, spec.Theme?.FirstPageHeaderText, spec.Theme?.FirstPageFooterText];
        for (var level = 1; level <= 2; level++)
        {
            var token = $"{{h{level}}}";
            if (!bandTexts.Any(text => text?.Contains(token, StringComparison.Ordinal) == true))
            {
                continue;
            }

            for (var index = 0; index < spec.Blocks.Count; index++)
            {
                var block = spec.Blocks[index];
                if (Is(block, DocumentBlockTypes.Heading) && block.Level == level && block.LeftCm is null)
                {
                    Check(block.Text, $"blocks[{index}].text (in the header or footer through {token})", bands);
                }
            }
        }

        for (var index = 0; index < spec.Blocks.Count; index++)
        {
            var block = spec.Blocks[index];
            var label = $"blocks[{index}]";
            foreach (var span in block.Spans?.Where(span => span.Code) ?? [])
            {
                Check(span.Text, $"{label}.text", codeSpans, [span]);
            }

            foreach (var (text, cellLabel, spans) in TableTexts(block, label, code: true))
            {
                Check(text, cellLabel, codeSpans, spans);
            }

            if (Is(block, DocumentBlockTypes.Divider))
            {
                var family = block.Look?.FontName is { } ownFont
                    ? (FontRegistry.TryResolve(ownFont, spec.Fonts, out var look) && look.IsStandard ? look : null, "its fontName")
                    : FontOf(["divider"]);
                Check(block.Look?.Text, $"{label}.text", family);
                continue;
            }

            if (Is(block, DocumentBlockTypes.Code))
            {
                Check(block.Text, $"{label}.text", FontOf(["code"], code: true));
                continue;
            }

            if (Is(block, DocumentBlockTypes.Table))
            {
                var header = FontOf(["table.header"]);
                var body = FontOf(["table.body"]);
                foreach (var (text, cellLabel, spans) in TableTexts(block, label, code: false))
                {
                    Check(text, cellLabel, cellLabel.Contains(".columns[", StringComparison.Ordinal) ? header : body, spans);
                }

                continue;
            }

            // A heading: its level, then heading. A paragraph: its innermost container's style first, then paragraph.
            string[] elements = Is(block, DocumentBlockTypes.Heading)
                ? [$"h{block.Level ?? 1}", "heading"]
                : [.. (block.Containers ?? []).Where(container => container.Kind != DocumentContainerKind.Column).Reverse().Select(container => container.Kind == DocumentContainerKind.Quote ? "quote" : "list").Prepend(block.Footnote ? "footnote" : block.Caption ? "caption" : null).OfType<string>(), "paragraph"];
            var plainSpans = block.Spans?.Where(span => !span.Code).ToList();
            var plain = plainSpans is null ? block.Text : string.Concat(plainSpans.Select(span => span.Text));
            var font = block.Look?.FontName is { } own
                ? (FontRegistry.TryResolve(own, spec.Fonts, out var named) && named.IsStandard ? named : null, "its fontName")
                : FontOf(elements);
            Check(plain, $"{label}.text", font, plainSpans);
        }
    }

    // A table's header and cell texts with their labels: the code spans (code) or everything else (not code). Plain
    // text cells are never code. The spans are those the text is made of.
    private static IEnumerable<(string? Text, string Label, IEnumerable<DocumentSpanSpec>? Spans)> TableTexts(DocumentBlockSpec block, string label, bool code)
    {
        for (var column = 0; column < (block.Columns?.Count ?? 0); column++)
        {
            var header = block.Columns![column];
            var spans = header.HeaderSpans?.Where(span => span.Code == code).ToList();
            yield return (Select(spans, header.Header, code), $"{label}.columns[{column}].header", spans);
        }

        for (var row = 0; row < (block.Rows?.Count ?? 0); row++)
        {
            for (var cell = 0; cell < block.Rows![row].Count; cell++)
            {
                // Nearly every cell of a long table: nothing in it can be wrong, so it needs no label and no list.
                if (IsStandardFontText(block.Rows[row][cell]))
                {
                    continue;
                }

                var spans = block.CellSpans is { } rows && row < rows.Count && cell < rows[row].Count
                    ? rows[row][cell]?.Where(span => span.Code == code).ToList()
                    : null;
                yield return (Select(spans, block.Rows[row][cell], code), $"{label}.rows[{row}][{cell}]", spans);
            }
        }

        static string? Select(List<DocumentSpanSpec>? spans, string? plain, bool code) => spans is null
            ? code ? null : plain
            : string.Concat(spans.Select(span => span.Text));
    }

    private static bool IsStandardFontText(string? text)
    {
        foreach (var rune in text.AsSpan().EnumerateRunes())
        {
            if (!(rune.Value is '\r' or '\n' or '\t' || FontRegistry.IsStandardFontCharacter(rune.Value)))
            {
                return false;
            }
        }

        return true;
    }

    private static void CheckStandardFontText(
        string? text,
        string label,
        ResolvedFontFamily family,
        ICollection<string> errors,
        string key = "theme.fontName",
        IEnumerable<DocumentSpanSpec>? spans = null)
    {
        if (string.IsNullOrEmpty(text))
        {
            return;
        }

        // A letter with its accent apart is written as one character.
        var hasParts = Accents.TryFind(text, 0, out var parts);
        var next = 0;
        foreach (var rune in text.EnumerateRunes())
        {
            var offset = next;
            next += rune.Utf16SequenceLength;
            if (hasParts && offset >= parts.End)
            {
                hasParts = Accents.TryFind(text, offset, out parts);
            }

            if ((hasParts && offset >= parts.Start && IsStandardFontText(parts.Composed)) || rune.Value is '\r' or '\n' or '\t' || FontRegistry.IsStandardFontCharacter(rune.Value))
            {
                continue;
            }

            if (ComplexScripts.NameOf(rune.Value) is { } script)
            {
                errors.Add($"{label}{DataPathAt(spans, offset)} contains {FontMetricsExtensions.DescribeCodePoint(rune.Value)}, which {ComplexScripts.Explain(script)}");
                return;
            }

            errors.Add(
                $"{label}{DataPathAt(spans, offset)} contains {FontMetricsExtensions.DescribeCodePoint(rune.Value)}, which the standard font " +
                $"{family.Name} cannot write (standard fonts support the WinAnsi characters only); declare a " +
                $"font in the fonts section and use it as {key}.");
            return;
        }
    }

    // " ('customer.name')" when the character at the offset of the spans' text comes from the data.
    private static string DataPathAt(IEnumerable<DocumentSpanSpec>? spans, int offset)
    {
        foreach (var span in spans ?? [])
        {
            if (offset < span.Text.Length)
            {
                return SourceSegments.PathAt(span.Segments, offset) is { } path ? $" ('{path}')" : string.Empty;
            }

            offset -= span.Text.Length;
        }

        return string.Empty;
    }

    private static void ValidateTheme(DocumentThemeSpec? theme, ICollection<string> errors)
    {
        if (theme is null)
        {
            return;
        }

        if (theme.FontSize is <= 0)
        {
            errors.Add("theme.fontSize must be greater than zero when specified.");
        }

        foreach (var (color, key) in new[] { (theme.AccentColor, "accentColor"), (theme.TextColor, "textColor") })
        {
            if (!string.IsNullOrWhiteSpace(color) && !HexColorPattern().IsMatch(color))
            {
                errors.Add($"theme.{key} must be in #RRGGBB format.");
            }
        }
    }

    private static void ValidatePage(DocumentPageSpec? page, ICollection<string> errors)
    {
        if (page is null)
        {
            return;
        }

        if (!string.IsNullOrWhiteSpace(page.Size) && LayoutEngine.NamedPageSize(page.Size) is null)
        {
            errors.Add($"page.size must be one of {string.Join(", ", LayoutEngine.PageSizeNames.Select(name => $"'{name}'"))}, " +
                "or set page.width and page.height.");
        }

        if (page.WidthCm is null != page.HeightCm is null)
        {
            errors.Add("page.width and page.height must be set together.");
        }

        ValidatePageDimension(page.WidthCm, "page.width", errors);
        ValidatePageDimension(page.HeightCm, "page.height", errors);

        ValidateMargin(page.MarginTopCm, "page.marginTop", errors);
        ValidateMargin(page.MarginBottomCm, "page.marginBottom", errors);
        ValidateMargin(page.MarginLeftCm, "page.marginLeft", errors);
        ValidateMargin(page.MarginRightCm, "page.marginRight", errors);
    }

    private static void ValidatePageDimension(double? value, string label, ICollection<string> errors)
    {
        if (value is < LayoutEngine.MinimumPageCm or > LayoutEngine.MaximumPageCm)
        {
            errors.Add($"{label} must be between {LayoutEngine.MinimumPageCm} and {LayoutEngine.MaximumPageCm} cm.");
        }
    }

    private static void ValidateMargin(double? value, string label, ICollection<string> errors)
    {
        if (value is <= 0)
        {
            errors.Add($"{label} must be greater than zero when specified.");
        }
    }

    private static void ValidateBlocks(IReadOnlyList<DocumentBlockSpec> blocks, ICollection<string> errors)
    {
        if (blocks.Count == 0)
        {
            errors.Add("blocks must contain at least one block.");
            return;
        }

        for (var index = 0; index < blocks.Count; index++)
        {
            var block = blocks[index];
            var label = $"blocks[{index}]";

            if (string.IsNullOrWhiteSpace(block.Type))
            {
                errors.Add($"{label}.type is required.");
                continue;
            }

            if (Is(block, DocumentBlockTypes.Heading))
            {
                RequireText(block, label, "heading", errors);
            }
            else if (Is(block, DocumentBlockTypes.Paragraph))
            {
                RequireText(block, label, "paragraph", errors);
            }
            else if (Is(block, DocumentBlockTypes.Table))
            {
                ValidateTableContent(block, label, errors);
            }
            else if (Is(block, DocumentBlockTypes.Image))
            {
                if (string.IsNullOrWhiteSpace(block.ImagePath))
                {
                    errors.Add($"{label}.path is required for image blocks.");
                }
            }
            else if (!Is(block, DocumentBlockTypes.Spacer) &&
                !Is(block, DocumentBlockTypes.Divider) &&
                !Is(block, DocumentBlockTypes.EmptyItem) &&
                !Is(block, DocumentBlockTypes.Code) &&
                !Is(block, DocumentBlockTypes.Toc) &&
                !Is(block, DocumentBlockTypes.Footnotes) &&
                !Is(block, DocumentBlockTypes.Page) &&
                !Is(block, DocumentBlockTypes.PageBreak))
            {
                errors.Add($"{label}.type '{block.Type}' is unsupported.");
            }
        }
    }

    private static bool Is(DocumentBlockSpec block, string type)
    {
        return block.Type.Equals(type, StringComparison.OrdinalIgnoreCase);
    }

    private static void RequireText(DocumentBlockSpec block, string label, string kind, ICollection<string> errors)
    {
        if (string.IsNullOrWhiteSpace(block.Text))
        {
            errors.Add($"{label}.text is required for {kind} blocks.");
        }
    }

    private static void ValidateBlockAttributes(DocumentBlockSpec block, string label, ICollection<string> errors)
    {
        if (string.IsNullOrWhiteSpace(block.Type))
        {
            return;
        }

        ValidatePositioning(block, label, errors);
        if (block.Look is { } look)
        {
            ValidateStyle(look, label, errors);
        }

        if (Is(block, DocumentBlockTypes.Heading) || Is(block, DocumentBlockTypes.Paragraph))
        {
            var kind = Is(block, DocumentBlockTypes.Heading) ? "heading" : "paragraph";
            if (kind == "heading" && block.Level is < 1 or > ElementStyles.MaxHeadingLevel)
            {
                errors.Add($"{label}.level must be between 1 and {ElementStyles.MaxHeadingLevel} when specified.");
            }

            if (IsPositioned(block) && block.WidthCm is not > 0)
            {
                errors.Add($"{label}.width must be greater than zero for positioned {kind} blocks.");
            }
        }
        else if (Is(block, DocumentBlockTypes.Table))
        {
            ValidateTableAttributes(block, label, errors);
        }
        else if (Is(block, DocumentBlockTypes.Image))
        {
            if (block.WidthCm is <= 0)
            {
                errors.Add($"{label}.width must be greater than zero when specified.");
            }
        }
        else if (Is(block, DocumentBlockTypes.Spacer) && block.SpacingCm is <= 0)
        {
            errors.Add($"{label}.height must be greater than zero when specified.");
        }
    }

    private static void ValidateTableAttributes(DocumentBlockSpec block, string label, ICollection<string> errors)
    {
        if (block.Borders is not null && !TableBorders.Contains(block.Borders, StringComparer.OrdinalIgnoreCase))
        {
            errors.Add($"{label}.borders must be one of {string.Join(", ", TableBorders)}.");
        }

        for (var columnIndex = 0; columnIndex < (block.Columns?.Count ?? 0); columnIndex++)
        {
            var column = block.Columns![columnIndex];
            var columnLabel = $"{label}.columns[{columnIndex}]";

            if (column.WidthCm is <= 0)
            {
                errors.Add($"{columnLabel}.width must be greater than zero when specified.");
            }

            ValidateAlignment(column.Align, $"{columnLabel}.align", errors);
        }
    }

    private static void ValidateTableContent(DocumentBlockSpec block, string label, ICollection<string> errors)
    {
        if (block.Columns is null || block.Columns.Count == 0)
        {
            errors.Add($"{label}.columns must contain at least one column.");
            return;
        }

        // No rows is allowed: a data-driven table over an empty array shows its header only. A pipe table in the
        // template always has a row (checked when parsing).
        if (block.Rows is null)
        {
            errors.Add($"{label}.rows is required.");
            return;
        }

        for (var columnIndex = 0; columnIndex < block.Columns.Count; columnIndex++)
        {
            var column = block.Columns[columnIndex];
            var columnLabel = $"{label}.columns[{columnIndex}]";

            if (block.HeaderRow != false && string.IsNullOrWhiteSpace(column.Header))
            {
                // A pipe table's header cells have spans; this one bound to nothing.
                errors.Add(column.HeaderSpans is null
                    ? $"{columnLabel}.header is required (or hide the header row with header=false)."
                    : $"{columnLabel}.header: the pipe table's header cell is empty for this record " +
                      "(or hide the header row with ':::table header=false').");
            }
        }

        for (var rowIndex = 0; rowIndex < block.Rows.Count; rowIndex++)
        {
            var row = block.Rows[rowIndex];
            if (row.Count != block.Columns.Count)
            {
                errors.Add(
                    $"{label}.rows[{rowIndex}] has {row.Count} values but expected {block.Columns.Count}.");
            }
        }
    }

    private static void ValidatePositioning(DocumentBlockSpec block, string label, ICollection<string> errors)
    {
        var hasLeft = block.LeftCm.HasValue;
        var hasTop = block.TopCm.HasValue;
        var isPositioned = hasLeft || hasTop;

        if (block.LeftCm is < 0)
        {
            errors.Add($"{label}.left must be zero or greater when specified.");
        }

        if (block.TopCm is < 0)
        {
            errors.Add($"{label}.top must be zero or greater when specified.");
        }

        if (block.PaddingCm is < 0)
        {
            errors.Add($"{label}.padding must be zero or greater when specified.");
        }

        if (block.HeightCm is <= 0)
        {
            errors.Add($"{label}.height must be greater than zero when specified.");
        }

        if (hasLeft != hasTop)
        {
            errors.Add($"{label}.left and {label}.top must be specified together.");
        }

        if (!isPositioned)
        {
            return;
        }

        if (block.Type.Equals(DocumentBlockTypes.Heading, StringComparison.OrdinalIgnoreCase) ||
            block.Type.Equals(DocumentBlockTypes.Paragraph, StringComparison.OrdinalIgnoreCase) ||
            block.Type.Equals(DocumentBlockTypes.Image, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        errors.Add($"{label}.left and .top is only supported for paragraph and image blocks.");
    }

    private static bool IsPositioned(DocumentBlockSpec block)
    {
        return block.LeftCm.HasValue && block.TopCm.HasValue;
    }

    private static void ValidateAlignment(string? raw, string label, ICollection<string> errors)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return;
        }

        if (raw.Equals("Left", StringComparison.OrdinalIgnoreCase) ||
            raw.Equals("Center", StringComparison.OrdinalIgnoreCase) ||
            raw.Equals("Right", StringComparison.OrdinalIgnoreCase) ||
            raw.Equals("Justify", StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        errors.Add($"{label} must be one of: Left, Center, Right, Justify.");
    }

    [GeneratedRegex("^#[0-9A-Fa-f]{6}$", RegexOptions.CultureInvariant)]
    private static partial Regex HexColorPattern();
}
