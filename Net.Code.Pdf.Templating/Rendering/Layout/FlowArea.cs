namespace Net.Code.Pdf.Templating.Rendering.Layout;

/// <summary>
/// The place of a flow block across the page: the edge its content starts from and its width (points). Content is placed
/// by its distance from the start edge, which is the left one, or the right one for right-to-left content; only here
/// does that become a distance from the left of the page.
/// </summary>
/// <param name="Start">The start edge, from the left of the page.</param>
/// <param name="Width">The width, from the start edge to the end edge.</param>
/// <param name="RightToLeft">Whether the start edge is the right one.</param>
internal readonly record struct FlowArea(double Start, double Width, bool RightToLeft = false)
{
    /// <summary>The left edge, whichever side the content starts from.</summary>
    public double Left => RightToLeft ? Start - Width : Start;

    /// <summary>The left edge of something <paramref name="width"/> wide, <paramref name="offset"/> from the start edge.</summary>
    public double LeftOf(double offset, double width) => RightToLeft ? Start - offset - width : Start + offset;

    /// <summary>The left edge of something <paramref name="width"/> wide, aligned in the area: left means the start, right the end.</summary>
    public double Align(TextAlignment alignment, double width) => alignment switch
    {
        TextAlignment.Center => LeftOf((Width - width) / 2, width),
        TextAlignment.Right => LeftOf(Width - width, width),
        _ => LeftOf(0, width),
    };

    /// <summary>The area inside an indent at the start and one at the end.</summary>
    public FlowArea Indent(double start, double end) => this with { Start = RightToLeft ? Start - start : Start + start, Width = Width - (start + end) };

    /// <summary>The area inside a padding on both sides, at least a point wide.</summary>
    public FlowArea Inset(double padding) => Indent(padding, padding) with { Width = Math.Max(1, Width - (2 * padding)) };
}
