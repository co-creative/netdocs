namespace Net.Code.Pdf.Templating.Rendering.Fonts;

/// <summary>
/// One glyph of a shaped text (<see cref="IFontMetrics.Shape"/>), with the characters it stands for:
/// <paramref name="Length"/> UTF-16 units from <paramref name="Start"/>. Advances are in em.
/// </summary>
/// <param name="Id">The glyph's id in an embedded font; 0 for the PDF standard fonts, which are written by character.</param>
/// <param name="Start">The offset in the text of the first character it stands for.</param>
/// <param name="Length">The number of UTF-16 units it stands for.</param>
/// <param name="Advance">Its own width.</param>
/// <param name="Kerning">The change of the space after it, before the next glyph (negative: closer); 0 for the last.</param>
internal readonly record struct ShapedGlyph(ushort Id, int Start, int Length, double Advance, double Kerning);
