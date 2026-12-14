namespace Net.Code.Pdf.Templating.Models;

internal sealed class DocumentPageSpec
{
    public string? Size { get; init; }

    public double? MarginTopCm { get; init; }

    public double? MarginBottomCm { get; init; }

    public double? MarginLeftCm { get; init; }

    public double? MarginRightCm { get; init; }
}
