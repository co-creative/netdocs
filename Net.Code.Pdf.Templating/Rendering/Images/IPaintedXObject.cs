using Net.Code.Pdf.Templating.Rendering.Pdf;

namespace Net.Code.Pdf.Templating.Rendering.Images;

/// <summary>
/// An image the painter places with <c>cm … Do</c>: a raster image XObject (a unit square) or an SVG form XObject
/// (a box of its natural size in points). The painter scales the box to the laid-out size and embeds each
/// <see cref="ContentHash"/> once.
/// </summary>
internal interface IPaintedXObject
{
    /// <summary>The SHA-256 of the source file, in hex.</summary>
    string ContentHash { get; }

    /// <summary>The width of the XObject's own box: 1 for an image XObject.</summary>
    double BoxWidth { get; }

    /// <summary>The height of the XObject's own box: 1 for an image XObject.</summary>
    double BoxHeight { get; }

    /// <summary>Writes the XObject and what it needs; returns the XObject's reference.</summary>
    PdfReference Write(PdfWriter writer);
}
