namespace Net.Code.Pdf.Templating.Models;

public sealed class DocumentThemeSpec
{
    public string? FontName { get; init; }

    public double? FontSize { get; init; }

    public string? AccentColor { get; init; }

    public string? HeaderText { get; init; }

    public string? FooterText { get; init; }
}
