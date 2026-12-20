namespace Net.Code.Pdf.Templating.Models;

internal sealed class DocumentThemeSpec
{
    public string? FontName { get; init; }

    /// <summary>The font family of code spans and code blocks; <see langword="null"/> means Courier.</summary>
    public string? CodeFontName { get; init; }

    /// <summary>The font family of headings; without it, <see cref="FontName"/>.</summary>
    public string? HeadingFontName { get; init; }

    /// <summary>The colour of body text (<c>#RRGGBB</c>); black without it.</summary>
    public string? TextColor { get; init; }

    /// <summary>The colour of headings (<c>#RRGGBB</c>); without it, <see cref="TextColor"/>.</summary>
    public string? HeadingColor { get; init; }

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
}
