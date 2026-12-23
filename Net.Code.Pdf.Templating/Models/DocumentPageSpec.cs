namespace Net.Code.Pdf.Templating.Models;

internal sealed class DocumentPageSpec
{
    public string? Size { get; init; }

    /// <summary>A page width in cm; with <see cref="HeightCm"/> it wins over <see cref="Size"/>.</summary>
    public double? WidthCm { get; init; }

    /// <summary>A page height in cm; with <see cref="WidthCm"/> it wins over <see cref="Size"/>.</summary>
    public double? HeightCm { get; init; }

    public double? MarginTopCm { get; init; }

    public double? MarginBottomCm { get; init; }

    public double? MarginLeftCm { get; init; }

    public double? MarginRightCm { get; init; }
}
