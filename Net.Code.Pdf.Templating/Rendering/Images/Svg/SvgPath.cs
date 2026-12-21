using System.Globalization;

namespace Net.Code.Pdf.Templating.Rendering.Images.Svg;

internal enum SvgSegmentKind
{
    MoveTo,
    LineTo,
    CubicTo,
    Close,
}

/// <summary>One path segment: the end point, and for a cubic Bézier its two control points.</summary>
internal readonly record struct SvgSegment(SvgSegmentKind Kind, double X, double Y, double X1 = 0, double Y1 = 0, double X2 = 0, double Y2 = 0);

/// <summary>An SVG error, with the line of the SVG file it was found on (0 when unknown).</summary>
internal sealed class SvgException(string message, int line = 0) : Exception(message)
{
    public int Line { get; } = line;
}

/// <summary>
/// A path in user units, reduced to move, line, cubic and close segments: quadratic curves become cubics and
/// elliptical arcs become cubic Béziers (SVG 1.1 implementation notes F.6). Basic shapes are built as paths.
/// </summary>
internal sealed class SvgPath
{
    // The control-point distance of a quarter circle approximated by one cubic Bézier.
    private const double Kappa = 0.5522847498307936;

    private readonly List<SvgSegment> _segments = [];

    public IReadOnlyList<SvgSegment> Segments => _segments;

    public bool IsEmpty => _segments.Count == 0;

    public void MoveTo(double x, double y) => _segments.Add(new(SvgSegmentKind.MoveTo, x, y));

    public void LineTo(double x, double y) => _segments.Add(new(SvgSegmentKind.LineTo, x, y));

    public void CubicTo(double x1, double y1, double x2, double y2, double x, double y) =>
        _segments.Add(new(SvgSegmentKind.CubicTo, x, y, x1, y1, x2, y2));

    public void Close() => _segments.Add(new(SvgSegmentKind.Close, 0, 0));

    /// <summary>The geometry's bounding box (control points excluded: curve extrema are solved), or null when empty.</summary>
    public (double X, double Y, double Width, double Height)? Bounds()
    {
        double minX = double.PositiveInfinity, minY = double.PositiveInfinity;
        double maxX = double.NegativeInfinity, maxY = double.NegativeInfinity;
        double cx = 0, cy = 0;

        void Include(double x, double y)
        {
            minX = Math.Min(minX, x);
            minY = Math.Min(minY, y);
            maxX = Math.Max(maxX, x);
            maxY = Math.Max(maxY, y);
        }

        foreach (var segment in _segments)
        {
            switch (segment.Kind)
            {
                case SvgSegmentKind.MoveTo:
                case SvgSegmentKind.LineTo:
                    Include(segment.X, segment.Y);
                    break;
                case SvgSegmentKind.CubicTo:
                    Include(segment.X, segment.Y);
                    foreach (var t in CubicExtrema(cx, segment.X1, segment.X2, segment.X).Concat(CubicExtrema(cy, segment.Y1, segment.Y2, segment.Y)))
                    {
                        Include(Cubic(cx, segment.X1, segment.X2, segment.X, t), Cubic(cy, segment.Y1, segment.Y2, segment.Y, t));
                    }

                    break;
                default:
                    continue;
            }

            (cx, cy) = (segment.X, segment.Y);
        }

        return double.IsFinite(minX) ? (minX, minY, maxX - minX, maxY - minY) : null;
    }

    public static SvgPath Rectangle(double x, double y, double width, double height, double rx, double ry)
    {
        var path = new SvgPath();
        if (rx <= 0 || ry <= 0)
        {
            path.MoveTo(x, y);
            path.LineTo(x + width, y);
            path.LineTo(x + width, y + height);
            path.LineTo(x, y + height);
            path.Close();
            return path;
        }

        rx = Math.Min(rx, width / 2);
        ry = Math.Min(ry, height / 2);
        var kx = rx * Kappa;
        var ky = ry * Kappa;
        path.MoveTo(x + rx, y);
        path.LineTo(x + width - rx, y);
        path.CubicTo(x + width - rx + kx, y, x + width, y + ry - ky, x + width, y + ry);
        path.LineTo(x + width, y + height - ry);
        path.CubicTo(x + width, y + height - ry + ky, x + width - rx + kx, y + height, x + width - rx, y + height);
        path.LineTo(x + rx, y + height);
        path.CubicTo(x + rx - kx, y + height, x, y + height - ry + ky, x, y + height - ry);
        path.LineTo(x, y + ry);
        path.CubicTo(x, y + ry - ky, x + rx - kx, y, x + rx, y);
        path.Close();
        return path;
    }

    public static SvgPath Ellipse(double cx, double cy, double rx, double ry)
    {
        var path = new SvgPath();
        var kx = rx * Kappa;
        var ky = ry * Kappa;
        path.MoveTo(cx + rx, cy);
        path.CubicTo(cx + rx, cy + ky, cx + kx, cy + ry, cx, cy + ry);
        path.CubicTo(cx - kx, cy + ry, cx - rx, cy + ky, cx - rx, cy);
        path.CubicTo(cx - rx, cy - ky, cx - kx, cy - ry, cx, cy - ry);
        path.CubicTo(cx + kx, cy - ry, cx + rx, cy - ky, cx + rx, cy);
        path.Close();
        return path;
    }

    /// <summary>A <c>polyline</c> or <c>polygon</c> from its <c>points</c> attribute.</summary>
    public static SvgPath Polyline(string points, bool close, int line, SvgBudget budget)
    {
        var numbers = new SvgPathTokenizer(points, line);
        var path = new SvgPath();
        var first = true;
        while (numbers.HasMore)
        {
            var x = numbers.Number();
            if (!numbers.HasMore)
            {
                // An odd number of coordinates: the last one is ignored, as SVG specifies.
                break;
            }

            var y = numbers.Number();
            budget.AddPathCommand(line);
            if (first)
            {
                path.MoveTo(x, y);
                first = false;
            }
            else
            {
                path.LineTo(x, y);
            }
        }

        if (close && !path.IsEmpty)
        {
            path.Close();
        }

        return path;
    }

    /// <summary>Parses <c>d</c> path data. Unlike a browser, which draws up to a bad command, an error fails.</summary>
    public static SvgPath Parse(string data, int line, SvgBudget budget)
    {
        var path = new SvgPath();
        var tokens = new SvgPathTokenizer(data, line);
        double x = 0, y = 0, startX = 0, startY = 0;
        double lastControlX = 0, lastControlY = 0;
        var previous = ' ';
        var command = ' ';

        while (tokens.HasMore)
        {
            if (tokens.TryCommand(out var next))
            {
                command = next;
            }
            else if (command is ' ' or 'Z' or 'z')
            {
                throw new SvgException($"path data must start with a command, at '{tokens.Rest}'", line);
            }
            else if (command is 'M')
            {
                command = 'L';
            }
            else if (command is 'm')
            {
                command = 'l';
            }

            budget.AddPathCommand(line);
            var relative = char.IsLower(command);
            var ox = relative ? x : 0;
            var oy = relative ? y : 0;

            switch (char.ToUpperInvariant(command))
            {
                case 'M':
                    x = ox + tokens.Number();
                    y = oy + tokens.Number();
                    path.MoveTo(x, y);
                    (startX, startY) = (x, y);
                    break;
                case 'L':
                    x = ox + tokens.Number();
                    y = oy + tokens.Number();
                    path.LineTo(x, y);
                    break;
                case 'H':
                    x = ox + tokens.Number();
                    path.LineTo(x, y);
                    break;
                case 'V':
                    y = oy + tokens.Number();
                    path.LineTo(x, y);
                    break;
                case 'C':
                    {
                        var x1 = ox + tokens.Number();
                        var y1 = oy + tokens.Number();
                        var x2 = ox + tokens.Number();
                        var y2 = oy + tokens.Number();
                        x = ox + tokens.Number();
                        y = oy + tokens.Number();
                        path.CubicTo(x1, y1, x2, y2, x, y);
                        (lastControlX, lastControlY) = (x2, y2);
                        break;
                    }

                case 'S':
                    {
                        var (x1, y1) = "CcSs".Contains(previous, StringComparison.Ordinal) ? ((2 * x) - lastControlX, (2 * y) - lastControlY) : (x, y);
                        var x2 = ox + tokens.Number();
                        var y2 = oy + tokens.Number();
                        var ex = ox + tokens.Number();
                        var ey = oy + tokens.Number();
                        path.CubicTo(x1, y1, x2, y2, ex, ey);
                        (lastControlX, lastControlY, x, y) = (x2, y2, ex, ey);
                        break;
                    }

                case 'Q':
                    {
                        var qx = ox + tokens.Number();
                        var qy = oy + tokens.Number();
                        var ex = ox + tokens.Number();
                        var ey = oy + tokens.Number();
                        Quadratic(path, x, y, qx, qy, ex, ey);
                        (lastControlX, lastControlY, x, y) = (qx, qy, ex, ey);
                        break;
                    }

                case 'T':
                    {
                        var (qx, qy) = "QqTt".Contains(previous, StringComparison.Ordinal) ? ((2 * x) - lastControlX, (2 * y) - lastControlY) : (x, y);
                        var ex = ox + tokens.Number();
                        var ey = oy + tokens.Number();
                        Quadratic(path, x, y, qx, qy, ex, ey);
                        (lastControlX, lastControlY, x, y) = (qx, qy, ex, ey);
                        break;
                    }

                case 'A':
                    {
                        var rx = tokens.Number();
                        var ry = tokens.Number();
                        var rotation = tokens.Number();
                        var largeArc = tokens.Flag();
                        var sweep = tokens.Flag();
                        var ex = ox + tokens.Number();
                        var ey = oy + tokens.Number();
                        Arc(path, x, y, rx, ry, rotation, largeArc, sweep, ex, ey);
                        (x, y) = (ex, ey);
                        break;
                    }

                case 'Z':
                    path.Close();
                    (x, y) = (startX, startY);
                    break;
                default:
                    throw new SvgException($"unknown path command '{command}'", line);
            }

            previous = command;
        }

        return path;
    }

    private static void Quadratic(SvgPath path, double x0, double y0, double qx, double qy, double x, double y)
    {
        path.CubicTo(x0 + (2.0 / 3 * (qx - x0)), y0 + (2.0 / 3 * (qy - y0)), x + (2.0 / 3 * (qx - x)), y + (2.0 / 3 * (qy - y)), x, y);
    }

    // Endpoint to centre parameterisation (F.6.5), radii scaled up when too small (F.6.6), then one cubic per arc
    // piece of at most 90 degrees.
    private static void Arc(SvgPath path, double x1, double y1, double rx, double ry, double rotation, bool largeArc, bool sweep, double x2, double y2)
    {
        if (x1 == x2 && y1 == y2)
        {
            return;
        }

        rx = Math.Abs(rx);
        ry = Math.Abs(ry);
        if (rx == 0 || ry == 0)
        {
            path.LineTo(x2, y2);
            return;
        }

        var (sinPhi, cosPhi) = Math.SinCos(rotation * Math.PI / 180);
        var dx = (x1 - x2) / 2;
        var dy = (y1 - y2) / 2;
        var x1p = (cosPhi * dx) + (sinPhi * dy);
        var y1p = (-sinPhi * dx) + (cosPhi * dy);

        var lambda = (x1p * x1p / (rx * rx)) + (y1p * y1p / (ry * ry));
        if (lambda > 1)
        {
            var scale = Math.Sqrt(lambda);
            rx *= scale;
            ry *= scale;
        }

        var numerator = (rx * rx * ry * ry) - (rx * rx * y1p * y1p) - (ry * ry * x1p * x1p);
        var denominator = (rx * rx * y1p * y1p) + (ry * ry * x1p * x1p);
        var coefficient = Math.Sqrt(Math.Max(0, numerator / denominator)) * (largeArc == sweep ? -1 : 1);
        var cxp = coefficient * rx * y1p / ry;
        var cyp = -coefficient * ry * x1p / rx;
        var cx = (cosPhi * cxp) - (sinPhi * cyp) + ((x1 + x2) / 2);
        var cy = (sinPhi * cxp) + (cosPhi * cyp) + ((y1 + y2) / 2);

        var theta1 = Angle(1, 0, (x1p - cxp) / rx, (y1p - cyp) / ry);
        var delta = Angle((x1p - cxp) / rx, (y1p - cyp) / ry, (-x1p - cxp) / rx, (-y1p - cyp) / ry);
        if (!sweep && delta > 0)
        {
            delta -= 2 * Math.PI;
        }
        else if (sweep && delta < 0)
        {
            delta += 2 * Math.PI;
        }

        var pieces = Math.Max(1, (int)Math.Ceiling(Math.Abs(delta) / (Math.PI / 2) - 1e-9));
        var step = delta / pieces;
        var alpha = 4.0 / 3 * Math.Tan(step / 4);
        for (var i = 0; i < pieces; i++)
        {
            var a1 = theta1 + (i * step);
            var a2 = a1 + step;
            var (sin1, cos1) = Math.SinCos(a1);
            var (sin2, cos2) = Math.SinCos(a2);

            (double X, double Y) Point(double ux, double uy) =>
                ((cosPhi * rx * ux) - (sinPhi * ry * uy) + cx, (sinPhi * rx * ux) + (cosPhi * ry * uy) + cy);

            var c1 = Point(cos1 - (alpha * sin1), sin1 + (alpha * cos1));
            var c2 = Point(cos2 + (alpha * sin2), sin2 - (alpha * cos2));
            var end = i == pieces - 1 ? (x2, y2) : Point(cos2, sin2);
            path.CubicTo(c1.X, c1.Y, c2.X, c2.Y, end.Item1, end.Item2);
        }
    }

    private static double Angle(double ux, double uy, double vx, double vy)
    {
        var angle = Math.Atan2((ux * vy) - (uy * vx), (ux * vx) + (uy * vy));
        return angle;
    }

    private static double Cubic(double p0, double p1, double p2, double p3, double t)
    {
        var u = 1 - t;
        return (u * u * u * p0) + (3 * u * u * t * p1) + (3 * u * t * t * p2) + (t * t * t * p3);
    }

    // Parameters in (0, 1) where the derivative of one coordinate of a cubic Bézier is zero.
    private static IEnumerable<double> CubicExtrema(double p0, double p1, double p2, double p3)
    {
        var a = -p0 + (3 * p1) - (3 * p2) + p3;
        var b = 2 * (p0 - (2 * p1) + p2);
        var c = p1 - p0;
        if (Math.Abs(a) < 1e-12)
        {
            if (Math.Abs(b) > 1e-12 && -c / b is > 0 and < 1 and var t)
            {
                yield return t;
            }

            yield break;
        }

        var discriminant = (b * b) - (4 * a * c);
        if (discriminant < 0)
        {
            yield break;
        }

        var root = Math.Sqrt(discriminant);
        foreach (var t in new[] { (-b + root) / (2 * a), (-b - root) / (2 * a) })
        {
            if (t is > 0 and < 1)
            {
                yield return t;
            }
        }
    }
}

/// <summary>Reads numbers, arc flags and commands from SVG path data or a <c>points</c> list.</summary>
internal ref struct SvgPathTokenizer(string text, int line)
{
    private readonly string _text = text;
    private int _position;

    public bool HasMore
    {
        get
        {
            SkipSeparators();
            return _position < _text.Length;
        }
    }

    public readonly string Rest => _text[_position..Math.Min(_text.Length, _position + 20)];

    public bool TryCommand(out char command)
    {
        SkipSeparators();
        command = _position < _text.Length ? _text[_position] : ' ';
        if ("MmLlHhVvCcSsQqTtAaZz".Contains(command, StringComparison.Ordinal))
        {
            _position++;
            return true;
        }

        return false;
    }

    public bool Flag()
    {
        SkipSeparators();
        if (_position < _text.Length && _text[_position] is '0' or '1')
        {
            return _text[_position++] == '1';
        }

        throw new SvgException($"an arc flag (0 or 1) is expected at '{Rest}'", line);
    }

    public double Number()
    {
        SkipSeparators();
        var start = _position;
        if (_position < _text.Length && _text[_position] is '+' or '-')
        {
            _position++;
        }

        var digits = false;
        while (_position < _text.Length && char.IsAsciiDigit(_text[_position]))
        {
            _position++;
            digits = true;
        }

        if (_position < _text.Length && _text[_position] == '.')
        {
            _position++;
            while (_position < _text.Length && char.IsAsciiDigit(_text[_position]))
            {
                _position++;
                digits = true;
            }
        }

        if (digits && _position < _text.Length && _text[_position] is 'e' or 'E')
        {
            var exponent = _position + 1;
            if (exponent < _text.Length && _text[exponent] is '+' or '-')
            {
                exponent++;
            }

            if (exponent < _text.Length && char.IsAsciiDigit(_text[exponent]))
            {
                _position = exponent;
                while (_position < _text.Length && char.IsAsciiDigit(_text[_position]))
                {
                    _position++;
                }
            }
        }

        if (!digits)
        {
            _position = start;
            throw new SvgException(Rest.Length == 0 ? "a number is expected at the end" : $"a number is expected at '{Rest}'", line);
        }

        var value = double.Parse(_text.AsSpan(start, _position - start), NumberStyles.Float, CultureInfo.InvariantCulture);
        return SvgNumbers.Finite(value, line);
    }

    private void SkipSeparators()
    {
        while (_position < _text.Length && (char.IsWhiteSpace(_text[_position]) || _text[_position] == ','))
        {
            _position++;
        }
    }
}
