namespace Net.Code.Pdf.Templating.Models;

internal sealed class DocumentThemeSpec
{
    public string? FontName { get; init; }

    public double? FontSize { get; init; }

    public string? AccentColor { get; init; }

    public string? HeaderText { get; init; }

    public string? FooterText { get; init; }

    /// <summary>
    /// The page number line in the footer, with <c>{page}</c> and <c>{pages}</c> tokens; <see langword="null"/>
    /// means <c>"{page} / {pages}"</c> and an empty text leaves the page number out.
    /// </summary>
    public string? PageNumberText { get; init; }
}
