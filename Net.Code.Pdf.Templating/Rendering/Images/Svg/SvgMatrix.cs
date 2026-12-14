namespace Net.Code.Pdf.Templating.Rendering.Images.Svg;

/// <summary>
/// An affine transform <c>[a b c d e f]</c> as SVG and PDF write it: x' = a·x + c·y + e, y' = b·x + d·y + f.
/// </summary>
internal readonly record struct SvgMatrix(double A, double B, double C, double D, double E, double F)
{
    public static SvgMatrix Identity { get; } = new(1, 0, 0, 1, 0, 0);

    public static SvgMatrix Translate(double x, double y) => new(1, 0, 0, 1, x, y);

    public static SvgMatrix Scale(double x, double y) => new(x, 0, 0, y, 0, 0);

    public static SvgMatrix Rotate(double degrees)
    {
        var radians = degrees * Math.PI / 180;
        var (sin, cos) = Math.SinCos(radians);
        return new(cos, sin, -sin, cos, 0, 0);
    }

    public static SvgMatrix SkewX(double degrees) => new(1, 0, Math.Tan(degrees * Math.PI / 180), 1, 0, 0);

    public static SvgMatrix SkewY(double degrees) => new(1, Math.Tan(degrees * Math.PI / 180), 0, 1, 0, 0);

    /// <summary>This transform applied first, then <paramref name="outer"/>: the matrix of <c>outer · this</c>.</summary>
    public SvgMatrix Then(SvgMatrix outer) => new(
        (A * outer.A) + (B * outer.C),
        (A * outer.B) + (B * outer.D),
        (C * outer.A) + (D * outer.C),
        (C * outer.B) + (D * outer.D),
        (E * outer.A) + (F * outer.C) + outer.E,
        (E * outer.B) + (F * outer.D) + outer.F);

    public (double X, double Y) Apply(double x, double y) => ((A * x) + (C * y) + E, (B * x) + (D * y) + F);

    public double Determinant => (A * D) - (B * C);

    /// <summary>Whether every entry is finite and at most 1e12: beyond that a drawing is out of any page's range.</summary>
    public bool IsFinite => Bounded(A) && Bounded(B) && Bounded(C) && Bounded(D) && Bounded(E) && Bounded(F);

    /// <summary>
    /// Whether the matrix flattens a drawing to a line or a point once written as PDF numbers (5 decimals): SVG doesn't
    /// draw an element under such a transform, and a singular <c>cm</c> would be an error in the PDF.
    /// </summary>
    public bool IsSingular
    {
        get
        {
            static double Written(double value) => Math.Round(value, 5, MidpointRounding.AwayFromZero);
            return (Written(A) * Written(D)) - (Written(B) * Written(C)) == 0;
        }
    }

    private static bool Bounded(double value) => double.IsFinite(value) && Math.Abs(value) <= 1e12;
}

/// <summary>Parses SVG transform lists: <c>matrix</c>, <c>translate</c>, <c>scale</c>, <c>rotate</c>, <c>skewX</c>, <c>skewY</c>.</summary>
internal static class SvgTransforms
{
    public static SvgMatrix Parse(string text, int line)
    {
        // Each transform in the list applies to the result of the ones after it: matrix = first · second · ...
        var result = SvgMatrix.Identity;
        var rest = text.AsSpan().Trim();
        while (!rest.IsEmpty)
        {
            var open = rest.IndexOf('(');
            var close = rest.IndexOf(')');
            if (open <= 0 || close < open)
            {
                throw new SvgException($"transform=\"{text}\" is not a valid transform list", line);
            }

            var name = rest[..open].Trim().ToString();
            var values = SvgNumbers.List(rest[(open + 1)..close].ToString(), "transform", line);
            var matrix = (name, values.Length) switch
            {
                ("matrix", 6) => new SvgMatrix(values[0], values[1], values[2], values[3], values[4], values[5]),
                ("translate", 1) => SvgMatrix.Translate(values[0], 0),
                ("translate", 2) => SvgMatrix.Translate(values[0], values[1]),
                ("scale", 1) => SvgMatrix.Scale(values[0], values[0]),
                ("scale", 2) => SvgMatrix.Scale(values[0], values[1]),
                ("rotate", 1) => SvgMatrix.Rotate(values[0]),
                ("rotate", 3) => SvgMatrix.Translate(-values[1], -values[2]).Then(SvgMatrix.Rotate(values[0])).Then(SvgMatrix.Translate(values[1], values[2])),
                ("skewX", 1) => SvgMatrix.SkewX(values[0]),
                ("skewY", 1) => SvgMatrix.SkewY(values[0]),
                _ => throw new SvgException($"transform=\"{text}\": '{name}' with {values.Length} values is not a valid transform", line),
            };

            result = matrix.Then(result);
            rest = rest[(close + 1)..].TrimStart().TrimStart(',').TrimStart();
        }

        return result.IsFinite ? result : throw new SvgException($"transform=\"{text}\" is out of range", line);
    }
}
