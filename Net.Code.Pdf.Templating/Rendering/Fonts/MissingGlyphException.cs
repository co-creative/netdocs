namespace Net.Code.Pdf.Templating.Rendering.Fonts;

/// <summary>A declared font has no glyph for a character of the text; layout adds the line of the block it measured.</summary>
internal sealed class MissingGlyphException(string font, int codePoint) : InvalidOperationException(
    $"Font {font} has no glyph for {FontMetricsExtensions.DescribeCodePoint(codePoint)}; declare a TrueType font that " +
    "has it in the fonts section and use it for this text.")
{
    /// <summary>The template line of the block with the text, or null when it isn't known (a header or footer).</summary>
    public int? Line { get; set; }
}
