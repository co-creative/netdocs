using System.Buffers;

namespace Net.Code.Pdf.Templating.Rendering.Pdf;

/// <summary>
/// Builds a page content stream (ISO 32000-1, 8 and 9). Coordinates are PDF user space (origin bottom-left, y up);
/// colours are 0–255 components written as fractions. Resources (fonts, images) are referred to by their resource
/// name, e.g. <c>F1</c> or <c>Im1</c>; the caller adds them to the page's resource dictionary. Each operator ends
/// with a newline, so the stream is easy to read in tests.
/// </summary>
internal sealed class PdfContentBuilder
{
    private readonly ArrayBufferWriter<byte> _buffer = new();
    private int _stateDepth;
    private bool _inText;

    public ReadOnlySpan<byte> WrittenSpan => _buffer.WrittenSpan;

    public byte[] ToArray()
    {
        if (_stateDepth != 0 || _inText)
        {
            throw new InvalidOperationException("The content stream has an unbalanced q/Q or BT/ET.");
        }

        return _buffer.WrittenSpan.ToArray();
    }

    public PdfContentBuilder SaveState()
    {
        _stateDepth++;
        return Operator("q");
    }

    public PdfContentBuilder RestoreState()
    {
        if (_stateDepth == 0)
        {
            throw new InvalidOperationException("Q without a matching q.");
        }

        _stateDepth--;
        return Operator("Q");
    }

    /// <summary>Concatenates <c>[a b c d e f]</c> to the current transformation matrix (<c>cm</c>).</summary>
    public PdfContentBuilder Transform(double a, double b, double c, double d, double e, double f)
    {
        return Numbers(a, b, c, d, e, f).Operator("cm");
    }

    public PdfContentBuilder SetFillColor(byte r, byte g, byte b) => Color(r, g, b).Operator("rg");

    public PdfContentBuilder SetStrokeColor(byte r, byte g, byte b) => Color(r, g, b).Operator("RG");

    public PdfContentBuilder SetLineWidth(double width) => Numbers(width).Operator("w");

    public PdfContentBuilder MoveTo(double x, double y) => Numbers(x, y).Operator("m");

    public PdfContentBuilder LineTo(double x, double y) => Numbers(x, y).Operator("l");

    public PdfContentBuilder Rectangle(double x, double y, double width, double height)
    {
        return Numbers(x, y, width, height).Operator("re");
    }

    public PdfContentBuilder Stroke() => Operator("S");

    /// <summary>Fills the current path with the non-zero winding rule (<c>f</c>).</summary>
    public PdfContentBuilder Fill() => Operator("f");

    /// <summary>A straight line from (x1, y1) to (x2, y2), stroked.</summary>
    public PdfContentBuilder Line(double x1, double y1, double x2, double y2) => MoveTo(x1, y1).LineTo(x2, y2).Stroke();

    public PdfContentBuilder BeginText()
    {
        if (_inText)
        {
            throw new InvalidOperationException("BT inside a text object.");
        }

        _inText = true;
        return Operator("BT");
    }

    public PdfContentBuilder EndText()
    {
        if (!_inText)
        {
            throw new InvalidOperationException("ET without a matching BT.");
        }

        _inText = false;
        return Operator("ET");
    }

    /// <summary>Selects a font resource and size (<c>Tf</c>).</summary>
    public PdfContentBuilder SetFont(string resourceName, double size)
    {
        PdfName.Of(resourceName).WriteTo(_buffer);
        Space();
        return Numbers(size).Operator("Tf");
    }

    /// <summary>Moves to the start of the next line, offset from the start of the current one (<c>Td</c>).</summary>
    public PdfContentBuilder MoveText(double x, double y) => Numbers(x, y).Operator("Td");

    /// <summary>Sets the text matrix and the text line matrix (<c>Tm</c>).</summary>
    public PdfContentBuilder SetTextMatrix(double a, double b, double c, double d, double e, double f)
    {
        return Numbers(a, b, c, d, e, f).Operator("Tm");
    }

    /// <summary>Shows glyphs of a Type 0 font with Identity-H: two bytes per glyph id, as a hex string.</summary>
    public PdfContentBuilder ShowGlyphs(ReadOnlySpan<ushort> glyphIds)
    {
        var bytes = new byte[glyphIds.Length * 2];
        for (var i = 0; i < glyphIds.Length; i++)
        {
            bytes[2 * i] = (byte)(glyphIds[i] >> 8);
            bytes[(2 * i) + 1] = (byte)glyphIds[i];
        }

        PdfSyntax.WriteHexString(_buffer, bytes);
        Space();
        return Operator("Tj");
    }

    /// <summary>Shows text of a simple font as one-byte codes (e.g. WinAnsi), as a literal string.</summary>
    public PdfContentBuilder ShowText(ReadOnlySpan<byte> codes)
    {
        PdfSyntax.WriteLiteralString(_buffer, codes);
        Space();
        return Operator("Tj");
    }

    /// <summary>Paints an image XObject into the rectangle with lower-left corner (x, y).</summary>
    public PdfContentBuilder DrawImage(string resourceName, double x, double y, double width, double height)
    {
        SaveState();
        Transform(width, 0, 0, height, x, y);
        PdfName.Of(resourceName).WriteTo(_buffer);
        Space();
        Operator("Do");
        return RestoreState();
    }

    private PdfContentBuilder Color(byte r, byte g, byte b) => Numbers(r / 255d, g / 255d, b / 255d);

    private PdfContentBuilder Numbers(params ReadOnlySpan<double> values)
    {
        foreach (var value in values)
        {
            Ascii(PdfNumber.Format(value));
            Space();
        }

        return this;
    }

    private PdfContentBuilder Operator(string name)
    {
        Ascii(name);
        _buffer.GetSpan(1)[0] = (byte)'\n';
        _buffer.Advance(1);
        return this;
    }

    private void Space()
    {
        _buffer.GetSpan(1)[0] = (byte)' ';
        _buffer.Advance(1);
    }

    private void Ascii(string text)
    {
        var span = _buffer.GetSpan(text.Length);
        for (var i = 0; i < text.Length; i++)
        {
            span[i] = (byte)text[i];
        }

        _buffer.Advance(text.Length);
    }
}
