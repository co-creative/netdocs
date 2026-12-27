namespace Net.Code.Pdf.Templating.Rendering.Fonts;

/// <summary>
/// A font can't write a character of the text: it has no glyph for it, or the layout doesn't support its script
/// (<see cref="ComplexScripts"/>). Layout adds the line and the data path it measured.
/// </summary>
internal sealed class MissingGlyphException(string font, int codePoint) : InvalidOperationException
{
    public int CodePoint => codePoint;

    /// <summary>The template line of the block with the text, or null when it isn't known (a header or footer).</summary>
    public int? Line { get; set; }

    /// <summary>The data path of the value with the character, or null for fixed text.</summary>
    public string? DataPath { get; set; }

    public override string Message => ComplexScripts.NameOf(codePoint) is { } script
        ? $"{FontMetricsExtensions.DescribeCodePoint(codePoint)}{(DataPath is null ? string.Empty : $" in '{DataPath}'")} {ComplexScripts.Explain(script)}"
        :
        $"Font {font} has no glyph for {FontMetricsExtensions.DescribeCodePoint(codePoint)}" +
        (DataPath is null ? string.Empty : $" in '{DataPath}'") +
        "; declare a font that has it in the fonts section and use it for this text, or add it to theme.fallbackFonts.";
}
