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

    /// <summary>
    /// Facing pages: <see cref="MarginLeftCm"/> is the inner and <see cref="MarginRightCm"/> the outer margin, mirrored on
    /// the even (left-hand) pages.
    /// </summary>
    public bool? FacingPages { get; init; }

    /// <summary>Whether notes print at the bottom of the page that refers to them, instead of as endnotes.</summary>
    public bool? Footnotes { get; init; }

    /// <summary>The last key that set a left or right margin by its side (<c>marginLeft</c>, or <c>margins</c> as a list).</summary>
    public string? SidesKey { get; init; }

    /// <summary>The last key that set an inner or outer margin (<c>marginInner</c>, <c>marginOuter</c>), for facing pages.</summary>
    public string? MirroredKey { get; init; }
}
