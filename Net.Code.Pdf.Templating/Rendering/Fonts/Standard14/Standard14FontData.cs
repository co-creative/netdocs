namespace Net.Code.Pdf.Templating.Rendering.Fonts.Standard14;

/// <summary>How a standard font's one-byte codes map to glyphs.</summary>
internal enum Standard14Encoding
{
    /// <summary>WinAnsiEncoding (the Latin fonts), see <see cref="WinAnsiEncoding"/>.</summary>
    WinAnsi,

    /// <summary>The font's own encoding (Symbol and ZapfDingbats).</summary>
    BuiltIn
}

/// <summary>
/// Metrics of one of the 14 standard fonts, from Adobe's Core14 AFM data, in units of 1/1000 em. <see cref="Widths"/>
/// holds the advance width per one-byte code in <see cref="Encoding"/>, -1 where the code shows no glyph.
/// </summary>
internal sealed record Standard14FontData(
    string PostScriptName,
    Standard14Encoding Encoding,
    int[] FontBBox,
    int Ascender,
    int Descender,
    int CapHeight,
    double ItalicAngle,
    bool IsFixedPitch,
    int StemV,
    int[] Widths)
{
    /// <summary>The advance width of a code, or false when the code shows no glyph.</summary>
    public bool TryGetWidth(byte code, out int width)
    {
        width = Widths[code];
        return width >= 0;
    }
}
