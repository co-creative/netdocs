using System.Globalization;
using Net.Code.Pdf.Templating.Rendering.Fonts;

namespace Net.Code.Pdf.Templating.Rendering.Layout;

/// <summary>
/// The result of layout: pages of placed items, ready to paint. Coordinates are in points, measured from the
/// top-left corner of the page (y grows downwards); the painter converts them to PDF user space.
/// </summary>
internal sealed record LaidOutDocument(double PageWidth, double PageHeight, IReadOnlyList<LaidOutPage> Pages);

internal sealed record LaidOutPage(int Number, IReadOnlyList<LaidOutItem> Items);

/// <summary>An item placed on a page.</summary>
internal abstract record LaidOutItem;

/// <summary>
/// Text written on one baseline, spaces included. <see cref="X"/> is the start of the first glyph and
/// <see cref="Baseline"/> the baseline's distance from the top of the page.
/// </summary>
internal sealed record TextRun(
    string Text,
    FontStyle Style,
    double FontSize,
    double X,
    double Baseline,
    double Width,
    RgbColor Color) : LaidOutItem;

/// <summary>
/// A clickable area over the part of a link on one line (top-left corner, width and height in points), linking to
/// <see cref="Uri"/>. It draws nothing: the link's text is a <see cref="TextRun"/> of its own.
/// </summary>
internal sealed record LinkItem(string Uri, double X, double Top, double Width, double Height) : LaidOutItem;

/// <summary>An image scaled into the box with top-left corner (<see cref="X"/>, <see cref="Top"/>).</summary>
internal sealed record ImageItem(string ImagePath, double X, double Top, double Width, double Height) : LaidOutItem;

/// <summary>A straight line.</summary>
internal sealed record LineItem(double X1, double Y1, double X2, double Y2, double Thickness, RgbColor Color) : LaidOutItem;

/// <summary>A rectangle, filled and/or stroked.</summary>
internal sealed record RectangleItem(
    double X,
    double Top,
    double Width,
    double Height,
    RgbColor? Fill,
    RgbColor? Stroke,
    double StrokeWidth) : LaidOutItem;

internal readonly record struct RgbColor(byte R, byte G, byte B)
{
    public static RgbColor Black { get; } = new(0, 0, 0);

    public static RgbColor White { get; } = new(255, 255, 255);

    public static RgbColor Gray { get; } = new(128, 128, 128);

    /// <summary>The theme accent colour used when <c>theme.accentColor</c> is not set.</summary>
    public static RgbColor DefaultAccent { get; } = new(17, 85, 143);

    /// <summary>Parses <c>#RRGGBB</c>; returns <paramref name="fallback"/> for anything else.</summary>
    public static RgbColor ParseOrDefault(string? raw, RgbColor fallback)
    {
        if (raw is { Length: 7 } &&
            raw[0] == '#' &&
            byte.TryParse(raw.AsSpan(1, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var r) &&
            byte.TryParse(raw.AsSpan(3, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var g) &&
            byte.TryParse(raw.AsSpan(5, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var b))
        {
            return new RgbColor(r, g, b);
        }

        return fallback;
    }
}
