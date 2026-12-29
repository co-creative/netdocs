using System.Buffers;
using Net.Code.Pdf.Templating.IO;

namespace Net.Code.Pdf.Templating.Rendering.Pdf;

/// <summary>
/// Builds a page content stream (ISO 32000-1, 8 and 9). Coordinates are PDF user space (origin bottom-left, y up);
/// colours are 0–255 components written as fractions. Resources (fonts, images) are referred to by their resource
/// name, e.g. <c>F1</c> or <c>Im1</c>; the caller adds them to the page's resource dictionary. Each operator ends
/// with a newline, so the stream is easy to read in tests.
/// </summary>
internal sealed class PdfContentBuilder(ReusedBuffer buffer)
{
    private readonly ReusedBuffer _buffer = buffer;
    private int _stateDepth;
    private bool _inText;
    private int _markedDepth;

    /// <summary>A stream in a buffer of its own.</summary>
    public PdfContentBuilder()
        : this(new ReusedBuffer())
    {
    }

    public ReadOnlySpan<byte> WrittenSpan => _buffer.WrittenSpan;

    public byte[] ToArray() => Written().ToArray();

    /// <summary>The finished stream, without a copy: valid until <see cref="Reset"/>.</summary>
    public ReadOnlyMemory<byte> Written()
    {
        if (_stateDepth != 0 || _inText || _markedDepth != 0)
        {
            throw new InvalidOperationException("The content stream has an unbalanced q/Q, BT/ET or BDC/EMC.");
        }

        return _buffer.WrittenMemory;
    }

    /// <summary>Starts an empty stream in the same buffer, so the pages of a document share one.</summary>
    public void Reset()
    {
        _buffer.Reset();
        _stateDepth = 0;
        _inText = false;
        _markedDepth = 0;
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

    /// <summary>Sets the text rendering mode (<c>Tr</c>): 0 fill, 1 stroke, 2 fill and stroke, 3 invisible.</summary>
    public PdfContentBuilder SetTextRenderingMode(int mode) => Numbers(mode).Operator("Tr");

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
        PdfSyntax.WriteHexString(_buffer, Bytes(glyphIds));
        Space();
        return Operator("Tj");
    }

    /// <summary>
    /// Shows glyphs as <see cref="ShowGlyphs(ReadOnlySpan{ushort})"/>, each followed by its adjustment in thousandths of
    /// the font size (negative: the next glyph comes closer); <c>TJ</c> when there is one, else <c>Tj</c>.
    /// </summary>
    public PdfContentBuilder ShowGlyphs(ReadOnlySpan<ushort> glyphIds, ReadOnlySpan<double> adjustments)
    {
        if (!adjustments.ContainsAnyExcept(0d))
        {
            return ShowGlyphs(glyphIds);
        }

        return ShowAdjusted(Bytes(glyphIds), 2, adjustments);
    }

    /// <summary>
    /// Shows codes as <see cref="ShowText(ReadOnlySpan{byte})"/>, each followed by its adjustment, as
    /// <see cref="ShowGlyphs(ReadOnlySpan{ushort}, ReadOnlySpan{double})"/>.
    /// </summary>
    public PdfContentBuilder ShowText(ReadOnlySpan<byte> codes, ReadOnlySpan<double> adjustments) =>
        adjustments.ContainsAnyExcept(0d) ? ShowAdjusted(codes, 1, adjustments) : ShowText(codes);

    // One-byte codes as literal strings, two-byte glyph ids as hex strings.
    private PdfContentBuilder ShowAdjusted(ReadOnlySpan<byte> bytes, int size, ReadOnlySpan<double> adjustments)
    {
        _buffer.Write("["u8);
        var start = 0;
        var count = bytes.Length / size;
        for (var i = 0; i < count; i++)
        {
            if (i < count - 1 && adjustments[i] == 0)
            {
                continue;
            }

            var part = bytes[(start * size)..((i + 1) * size)];
            if (size == 1)
            {
                PdfSyntax.WriteLiteralString(_buffer, part);
            }
            else
            {
                PdfSyntax.WriteHexString(_buffer, part);
            }

            start = i + 1;
            if (i < count - 1)
            {
                // TJ subtracts its numbers.
                Numbers(-adjustments[i]);
            }
        }

        _buffer.Write("] "u8);
        return Operator("TJ");
    }

    private static byte[] Bytes(ReadOnlySpan<ushort> glyphIds)
    {
        var bytes = new byte[glyphIds.Length * 2];
        for (var i = 0; i < glyphIds.Length; i++)
        {
            bytes[2 * i] = (byte)(glyphIds[i] >> 8);
            bytes[(2 * i) + 1] = (byte)glyphIds[i];
        }

        return bytes;
    }

    /// <summary>Shows text of a simple font as one-byte codes (e.g. WinAnsi), as a literal string.</summary>
    public PdfContentBuilder ShowText(ReadOnlySpan<byte> codes)
    {
        PdfSyntax.WriteLiteralString(_buffer, codes);
        Space();
        return Operator("Tj");
    }

    /// <summary>
    /// Paints an XObject scaled by (<paramref name="scaleX"/>, <paramref name="scaleY"/>) with its origin at (x, y). An
    /// image XObject is a unit square, so for an image the scale is the size it is drawn at.
    /// </summary>
    public PdfContentBuilder DrawImage(string resourceName, double x, double y, double scaleX, double scaleY)
    {
        SaveState();
        Transform(scaleX, 0, 0, scaleY, x, y);
        PdfName.Of(resourceName).WriteTo(_buffer);
        Space();
        Operator("Do");
        return RestoreState();
    }

    /// <summary>Paints a form XObject in the current coordinate system (<c>Do</c>).</summary>
    public PdfContentBuilder PaintXObject(string resourceName) => Name(resourceName).Operator("Do");

    public PdfContentBuilder CurveTo(double x1, double y1, double x2, double y2, double x, double y) =>
        Numbers(x1, y1, x2, y2, x, y).Operator("c");

    public PdfContentBuilder ClosePath() => Operator("h");

    /// <summary>Fills (nonzero or even-odd), strokes, or both, then ends the path.</summary>
    public PdfContentBuilder Paint(bool fill, bool stroke, bool evenOdd)
    {
        return (fill, stroke) switch
        {
            (true, true) => Operator(evenOdd ? "B*" : "B"),
            (true, false) => Operator(evenOdd ? "f*" : "f"),
            (false, true) => Operator("S"),
            _ => Operator("n"),
        };
    }

    /// <summary>Line cap (0 butt, 1 round, 2 square), join (0 miter, 1 round, 2 bevel) and miter limit.</summary>
    public PdfContentBuilder SetLineStyle(int cap, int join, double miterLimit) =>
        Numbers(cap).Operator("J").Numbers(join).Operator("j").Numbers(miterLimit).Operator("M");

    /// <summary>A dash pattern (<c>d</c>): an empty array is a solid line.</summary>
    public PdfContentBuilder SetDash(IReadOnlyList<double> dashes, double phase)
    {
        Ascii("[");
        foreach (var dash in dashes)
        {
            Numbers(dash);
        }

        Ascii("] ");
        return Numbers(phase).Operator("d");
    }

    /// <summary>Applies an <c>/ExtGState</c> resource (<c>gs</c>).</summary>
    public PdfContentBuilder SetGraphicsState(string resourceName) => Name(resourceName).Operator("gs");

    public PdfContentBuilder SetFillColor(double r, double g, double b) => Numbers(r, g, b).Operator("rg");

    public PdfContentBuilder SetStrokeColor(double r, double g, double b) => Numbers(r, g, b).Operator("RG");

    /// <summary>Fills with a pattern resource: <c>/Pattern cs /name scn</c>.</summary>
    public PdfContentBuilder SetFillPattern(string resourceName) =>
        Name("Pattern").Operator("cs").Name(resourceName).Operator("scn");

    /// <summary>Strokes with a pattern resource: <c>/Pattern CS /name SCN</c>.</summary>
    /// <summary>Starts content of a structure element: <c>/Tag &lt;&lt;/MCID n&gt;&gt; BDC</c>.</summary>
    public PdfContentBuilder BeginMarkedContent(string tag, int markedContentId)
    {
        _markedDepth++;
        Name(tag);
        Ascii("<</MCID ");
        Ascii(PdfNumber.Format(markedContentId));
        Ascii(">> ");
        return Operator("BDC");
    }

    /// <summary>Starts page furniture, which isn't part of the structure: <c>/Artifact BMC</c>.</summary>
    public PdfContentBuilder BeginArtifact()
    {
        _markedDepth++;
        return Name("Artifact").Operator("BMC");
    }

    /// <summary>Ends the innermost marked content (<c>EMC</c>).</summary>
    public PdfContentBuilder EndMarkedContent()
    {
        if (_markedDepth == 0)
        {
            throw new InvalidOperationException("EMC without a matching BDC or BMC.");
        }

        _markedDepth--;
        return Operator("EMC");
    }

    public PdfContentBuilder SetStrokePattern(string resourceName) =>
        Name("Pattern").Operator("CS").Name(resourceName).Operator("SCN");

    private PdfContentBuilder Name(string name)
    {
        PdfName.Of(name).WriteTo(_buffer);
        Space();
        return this;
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
