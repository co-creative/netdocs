namespace Net.Code.Pdf.Templating.Models;

internal sealed class DocumentThemeSpec
{
    public string? FontName { get; init; }

    /// <summary>The font family of code spans and code blocks; <see langword="null"/> means Courier.</summary>
    public string? CodeFontName { get; init; }

    /// <summary>The colour of body text (<c>#RRGGBB</c>); black without it.</summary>
    public string? TextColor { get; init; }



    public double? FontSize { get; init; }

    public string? AccentColor { get; init; }

    public string? HeaderText { get; init; }

    public string? FooterText { get; init; }

    /// <summary>The header text of page 1 instead of <see cref="HeaderText"/>; <c>""</c> leaves page 1 without one.</summary>
    public string? FirstPageHeaderText { get; init; }

    /// <summary>The footer text of page 1 instead of <see cref="FooterText"/>; <c>""</c> leaves page 1 without one.</summary>
    public string? FirstPageFooterText { get; init; }

    /// <summary>
    /// The page number line in the footer, with <c>{page}</c> and <c>{pages}</c> tokens; <see langword="null"/>
    /// means <c>"{page} / {pages}"</c> and an empty text leaves the page number out.
    /// </summary>
    public string? PageNumberText { get; init; }

    /// <summary>The line height of text as a multiple of the font size; null for the font's own line spacing.</summary>
    public double? LineHeight { get; init; }

    /// <summary>Automatic hyphenation of body text: <c>true</c> (the culture's language), <c>false</c> or a language; null for none.</summary>
    public string? Hyphenate { get; init; }

    /// <summary>Whether the lines of justified text are broken for even spaces, not filled one by one; null for no.</summary>
    public bool? EvenSpacing { get; init; }

    /// <summary>Whether text in declared fonts uses their Latin ligatures (fi, fl); null for no.</summary>
    public bool? Ligatures { get; init; }

    /// <summary>Whether Helvetica and Times are kerned; null for no.</summary>
    public bool? KernStandardFonts { get; init; }

    /// <summary>
    /// Declared font families searched, in order, for a character the face of its text has no glyph for
    /// (<c>theme.fallbackFonts</c>); <see langword="null"/> when not set.
    /// </summary>
    public IReadOnlyList<string>? FallbackFonts { get; init; }
}
