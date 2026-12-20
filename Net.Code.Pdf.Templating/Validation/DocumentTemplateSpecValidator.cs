using System.Text.RegularExpressions;
using Net.Code.Pdf.Templating.Models;
using Net.Code.Pdf.Templating.Rendering.Fonts;

namespace Net.Code.Pdf.Templating.Validation;

internal static partial class DocumentTemplateSpecValidator
{
    private static readonly string[] TableBorders = ["grid", "rows", "none"];

    /// <summary>
    /// Template-level checks, which don't depend on a data record: theme, page, font declarations,
    /// <c>theme.fontName</c> and <c>defaults.paragraph.alignment</c>. Run once per template, when it is parsed.
    /// </summary>
    public static IReadOnlyList<string> ValidateTemplate(
        DocumentThemeSpec? theme,
        DocumentPageSpec? page,
        IReadOnlyList<DocumentFontFamilySpec> fonts,
        string? defaultParagraphAlignment = null,
        string? defaultHeadingAlignment = null)
    {
        ArgumentNullException.ThrowIfNull(fonts);

        var errors = new List<string>();
        ValidateTheme(theme, errors);
        ValidateFonts(theme, fonts, errors);
        ValidatePage(page, errors);
        ValidateAlignment(defaultParagraphAlignment, "defaults.paragraph.alignment", errors);
        ValidateAlignment(defaultHeadingAlignment, "defaults.heading.alignment", errors);
        return errors;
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
        ValidateBlocks(spec.Blocks, errors);
        ValidateStandardFontText(spec, errors);
        return errors;
    }

    /// <summary>The font checks of <see cref="ValidateTemplate"/> alone: declarations and <c>theme.fontName</c>.</summary>
    public static IReadOnlyList<string> ValidateFonts(DocumentThemeSpec? theme, IReadOnlyList<DocumentFontFamilySpec> fonts)
    {
        ArgumentNullException.ThrowIfNull(fonts);

        var errors = new List<string>();
        ValidateFonts(theme, fonts, errors);
        return errors;
    }

    private static void ValidateFonts(
        DocumentThemeSpec? theme,
        IReadOnlyList<DocumentFontFamilySpec> fonts,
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

        if (!string.IsNullOrWhiteSpace(theme?.HeadingFontName) && !FontRegistry.TryResolve(theme.HeadingFontName, fonts, out _))
        {
            errors.Add(FontRegistry.UnknownFontMessage(theme.HeadingFontName, "theme.headingFontName"));
        }
    }

    private static void ValidateFontFile(string? path, string label, ICollection<string> errors)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return;
        }

        if (!Path.GetExtension(path).Equals(".ttf", StringComparison.OrdinalIgnoreCase))
        {
            errors.Add($"{label} must be a TrueType font file (.ttf): '{path}'.");
        }
    }

    // Standard fonts are not embedded and are written with WinAnsiEncoding: only its characters can be shown. Code
    // spans are checked against the code family, everything else against the body family.
    private static void ValidateStandardFontText(DocumentTemplateSpec spec, ICollection<string> errors)
    {
        var body = FontRegistry.TryResolve(spec.Theme?.FontName, spec.Fonts, out var bodyFamily) && bodyFamily.IsStandard
            ? bodyFamily
            : null;
        var code = FontRegistry.TryResolveCode(spec.Theme?.CodeFontName, spec.Fonts, out var codeFamily) && codeFamily.IsStandard
            ? codeFamily
            : null;

        if (code is not null)
        {
            for (var index = 0; index < spec.Blocks.Count; index++)
            {
                foreach (var span in spec.Blocks[index].Spans?.Where(span => span.Code) ?? [])
                {
                    CheckStandardFontText(span.Text, $"blocks[{index}].text", code, errors, "theme.codeFontName");
                }

                foreach (var (text, label) in TableTexts(spec.Blocks[index], $"blocks[{index}]", code: true))
                {
                    CheckStandardFontText(text, label, code, errors, "theme.codeFontName");
                }

                if (Is(spec.Blocks[index], DocumentBlockTypes.Code))
                {
                    CheckStandardFontText(spec.Blocks[index].Text, $"blocks[{index}].text", code, errors, "theme.codeFontName");
                }
            }
        }

        // Headings take theme.headingFontName when it is set, the body family otherwise.
        var heading = string.IsNullOrWhiteSpace(spec.Theme?.HeadingFontName)
            ? body
            : FontRegistry.TryResolve(spec.Theme.HeadingFontName, spec.Fonts, out var headingFamily) && headingFamily.IsStandard
                ? headingFamily
                : null;
        var headingKey = string.IsNullOrWhiteSpace(spec.Theme?.HeadingFontName) ? "theme.fontName" : "theme.headingFontName";

        if (body is { } bands)
        {
            CheckStandardFontText(spec.Theme?.HeaderText, "theme.headerText", bands, errors);
            CheckStandardFontText(spec.Theme?.FooterText, "theme.footerText", bands, errors);
            CheckStandardFontText(spec.Theme?.FirstPageHeaderText, "theme.firstPageHeaderText", bands, errors);
            CheckStandardFontText(spec.Theme?.FirstPageFooterText, "theme.firstPageFooterText", bands, errors);
            CheckStandardFontText(spec.Theme?.PageNumberText, "theme.pageNumberText", bands, errors);
        }

        for (var index = 0; index < spec.Blocks.Count; index++)
        {
            var block = spec.Blocks[index];
            var isHeading = Is(block, DocumentBlockTypes.Heading);
            if (Is(block, DocumentBlockTypes.Code) || (isHeading ? heading : body) is not { } family)
            {
                continue;
            }

            var key = isHeading ? headingKey : "theme.fontName";
            var label = $"blocks[{index}]";
            var text = block.Spans is { } spans
                ? string.Concat(spans.Where(span => !span.Code).Select(span => span.Text))
                : block.Text;
            CheckStandardFontText(text, $"{label}.text", family, errors, key);

            foreach (var (cellText, cellLabel) in TableTexts(block, label, code: false))
            {
                CheckStandardFontText(cellText, cellLabel, family, errors);
            }
        }
    }

    // A table's header and cell texts with their labels: the code spans (code) or everything else (not code). Plain
    // text cells are never code.
    private static IEnumerable<(string? Text, string Label)> TableTexts(DocumentBlockSpec block, string label, bool code)
    {
        for (var column = 0; column < (block.Columns?.Count ?? 0); column++)
        {
            var header = block.Columns![column];
            yield return (Select(header.HeaderSpans, header.Header, code), $"{label}.columns[{column}].header");
        }

        for (var row = 0; row < (block.Rows?.Count ?? 0); row++)
        {
            for (var cell = 0; cell < block.Rows![row].Count; cell++)
            {
                var spans = block.CellSpans is { } rows && row < rows.Count && cell < rows[row].Count ? rows[row][cell] : null;
                yield return (Select(spans, block.Rows[row][cell], code), $"{label}.rows[{row}][{cell}]");
            }
        }

        static string? Select(List<DocumentSpanSpec>? spans, string? plain, bool code) => spans is null
            ? code ? null : plain
            : string.Concat(spans.Where(span => span.Code == code).Select(span => span.Text));
    }

    private static void CheckStandardFontText(
        string? text,
        string label,
        ResolvedFontFamily family,
        ICollection<string> errors,
        string key = "theme.fontName")
    {
        if (string.IsNullOrEmpty(text))
        {
            return;
        }

        foreach (var rune in text.EnumerateRunes())
        {
            if (rune.Value is '\r' or '\n' or '\t' || FontRegistry.IsStandardFontCharacter(rune.Value))
            {
                continue;
            }

            errors.Add(
                $"{label} contains {FontMetricsExtensions.DescribeCodePoint(rune.Value)}, which the standard font " +
                $"{family.Name} cannot write (standard fonts support the WinAnsi characters only); declare a TrueType " +
                $"font in the fonts section and use it as {key}.");
            return;
        }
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

        foreach (var (color, key) in new[] { (theme.AccentColor, "accentColor"), (theme.TextColor, "textColor"), (theme.HeadingColor, "headingColor") })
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

        if (!string.IsNullOrWhiteSpace(page.Size) &&
            !page.Size.Equals("A4", StringComparison.OrdinalIgnoreCase) &&
            !page.Size.Equals("Letter", StringComparison.OrdinalIgnoreCase))
        {
            errors.Add("page.size must be either 'A4' or 'Letter' when specified.");
        }

        ValidateMargin(page.MarginTopCm, "page.marginTopCm", errors);
        ValidateMargin(page.MarginBottomCm, "page.marginBottomCm", errors);
        ValidateMargin(page.MarginLeftCm, "page.marginLeftCm", errors);
        ValidateMargin(page.MarginRightCm, "page.marginRightCm", errors);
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
                    errors.Add($"{label}.imagePath is required for image blocks.");
                }
            }
            else if (!Is(block, DocumentBlockTypes.Spacer) &&
                !Is(block, DocumentBlockTypes.Divider) &&
                !Is(block, DocumentBlockTypes.EmptyItem) &&
                !Is(block, DocumentBlockTypes.Code) &&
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
        ValidateTextStyling(block, label, errors);

        if (Is(block, DocumentBlockTypes.Heading) || Is(block, DocumentBlockTypes.Paragraph))
        {
            var kind = Is(block, DocumentBlockTypes.Heading) ? "heading" : "paragraph";
            if (kind == "heading" && block.Level is < 1 or > 3)
            {
                errors.Add($"{label}.level must be between 1 and 3 when specified.");
            }

            if (IsPositioned(block) && block.WidthCm is not > 0)
            {
                errors.Add($"{label}.widthCm must be greater than zero for positioned {kind} blocks.");
            }

            ValidateAlignment(block.Alignment, $"{label}.alignment", errors);
        }
        else if (Is(block, DocumentBlockTypes.Table))
        {
            ValidateTableAttributes(block, label, errors);
        }
        else if (Is(block, DocumentBlockTypes.Image))
        {
            if (block.WidthCm is <= 0)
            {
                errors.Add($"{label}.widthCm must be greater than zero when specified.");
            }
        }
        else if (Is(block, DocumentBlockTypes.Spacer) && block.SpacingCm is <= 0)
        {
            errors.Add($"{label}.spacingCm must be greater than zero when specified.");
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
                errors.Add($"{columnLabel}.widthCm must be greater than zero when specified.");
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
            errors.Add($"{label}.leftCm must be zero or greater when specified.");
        }

        if (block.TopCm is < 0)
        {
            errors.Add($"{label}.topCm must be zero or greater when specified.");
        }

        if (block.PaddingCm is < 0)
        {
            errors.Add($"{label}.paddingCm must be zero or greater when specified.");
        }

        if (block.HeightCm is <= 0)
        {
            errors.Add($"{label}.heightCm must be greater than zero when specified.");
        }

        if (hasLeft != hasTop)
        {
            errors.Add($"{label}.leftCm and {label}.topCm must be specified together.");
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

        errors.Add($"{label}.leftCm/topCm positioning is only supported for heading, paragraph, and image blocks.");
    }

    private static bool IsPositioned(DocumentBlockSpec block)
    {
        return block.LeftCm.HasValue && block.TopCm.HasValue;
    }

    private static void ValidateTextStyling(DocumentBlockSpec block, string label, ICollection<string> errors)
    {
        if (block.FontSize is <= 0)
        {
            errors.Add($"{label}.fontSize must be greater than zero when specified.");
        }

        if (block.FontSize.HasValue &&
            !block.Type.Equals(DocumentBlockTypes.Heading, StringComparison.OrdinalIgnoreCase) &&
            !block.Type.Equals(DocumentBlockTypes.Paragraph, StringComparison.OrdinalIgnoreCase))
        {
            errors.Add($"{label}.fontSize is only supported for heading and paragraph blocks.");
        }

        if (block.Bold.HasValue &&
            !block.Type.Equals(DocumentBlockTypes.Heading, StringComparison.OrdinalIgnoreCase) &&
            !block.Type.Equals(DocumentBlockTypes.Paragraph, StringComparison.OrdinalIgnoreCase))
        {
            errors.Add($"{label}.bold is only supported for heading and paragraph blocks.");
        }

        if (block.Italic.HasValue &&
            !block.Type.Equals(DocumentBlockTypes.Heading, StringComparison.OrdinalIgnoreCase) &&
            !block.Type.Equals(DocumentBlockTypes.Paragraph, StringComparison.OrdinalIgnoreCase))
        {
            errors.Add($"{label}.italic is only supported for heading and paragraph blocks.");
        }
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
