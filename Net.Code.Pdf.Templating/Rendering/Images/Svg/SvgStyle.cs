namespace Net.Code.Pdf.Templating.Rendering.Images.Svg;

internal enum SvgPaintKind
{
    None,
    Color,
    CurrentColor,
    Gradient,
}

/// <summary>A <c>fill</c> or <c>stroke</c> value: none, a colour, <c>currentColor</c> or a gradient reference with a fallback.</summary>
internal sealed record SvgPaint(SvgPaintKind Kind, SvgColor Color = default, string? GradientId = null, SvgPaint? Fallback = null)
{
    public static SvgPaint None { get; } = new(SvgPaintKind.None);

    public static SvgPaint Parse(string text, string name, int line)
    {
        var value = text.Trim();
        if (value.Equals("none", StringComparison.OrdinalIgnoreCase))
        {
            return None;
        }

        if (value.Equals("currentColor", StringComparison.OrdinalIgnoreCase))
        {
            return new(SvgPaintKind.CurrentColor);
        }

        if (value.StartsWith("url(", StringComparison.OrdinalIgnoreCase))
        {
            var close = value.IndexOf(')', StringComparison.Ordinal);
            if (close < 0)
            {
                throw new SvgException($"{name}=\"{text}\" is not a valid paint", line);
            }

            var reference = value[4..close].Trim().Trim('\'', '"');
            if (!reference.StartsWith('#'))
            {
                throw new SvgException($"{name}=\"{text}\" refers outside this file; only references to elements in the same SVG (#id) are supported", line);
            }

            var rest = value[(close + 1)..].Trim();
            SvgPaint? fallback = rest.Length == 0 ? null : Parse(rest, name, line);
            return new(SvgPaintKind.Gradient, GradientId: reference[1..], Fallback: fallback);
        }

        return new(SvgPaintKind.Color, SvgColor.Parse(value, name, line));
    }
}

/// <summary>The inherited painting properties at an element, as SVG cascades them from its ancestors.</summary>
internal sealed record SvgStyle
{
    public SvgPaint Fill { get; init; } = new(SvgPaintKind.Color, SvgColor.Black);

    public SvgPaint Stroke { get; init; } = SvgPaint.None;

    public SvgColor Color { get; init; } = SvgColor.Black;

    public double FillOpacity { get; init; } = 1;

    public double StrokeOpacity { get; init; } = 1;

    public double StrokeWidth { get; init; } = 1;

    public int LineCap { get; init; }

    public int LineJoin { get; init; }

    public double MiterLimit { get; init; } = 4;

    public IReadOnlyList<double> DashArray { get; init; } = [];

    public double DashOffset { get; init; }

    public bool EvenOdd { get; init; }

    public bool Visible { get; init; } = true;

    // Painting properties this library doesn't implement: anything but their initial value fails.
    private static readonly (string Name, string Initial, string Hint)[] Unsupported =
    [
        ("clip-path", "none", "clipping isn't supported yet"),
        ("mask", "none", "masks aren't supported yet"),
        ("filter", "none", "filters (blur, shadows) aren't supported"),
        ("marker", "none", "markers aren't supported"),
        ("marker-start", "none", "markers aren't supported"),
        ("marker-mid", "none", "markers aren't supported"),
        ("marker-end", "none", "markers aren't supported"),
        ("mix-blend-mode", "normal", "blend modes aren't supported"),
        ("paint-order", "normal", "only the normal paint order (fill, then stroke) is supported"),
        ("vector-effect", "none", "vector effects aren't supported"),
        ("transform-origin", "0 0", "only the default transform origin (0 0) is supported; move it into the transform"),
        ("transform-box", "view-box", "only the default transform box is supported"),
    ];

    /// <summary>The style for <paramref name="element"/>: this style with the element's own properties applied.</summary>
    public SvgStyle Apply(SvgElement element, double diagonal)
    {
        foreach (var (name, initial, hint) in Unsupported)
        {
            if (element[name] is { } value && !value.Trim().Equals(initial, StringComparison.OrdinalIgnoreCase)
                && !value.Trim().Equals("inherit", StringComparison.OrdinalIgnoreCase))
            {
                throw new SvgException($"{name}=\"{value}\" on <{element.Name}>: {hint}", element.Line);
            }
        }

        var line = element.Line;
        var style = this;
        if (Own(element, "color") is { } color)
        {
            style = style with { Color = SvgColor.Parse(color, "color", line) };
        }

        if (Own(element, "fill") is { } fill)
        {
            style = style with { Fill = SvgPaint.Parse(fill, "fill", line) };
        }

        if (Own(element, "stroke") is { } stroke)
        {
            style = style with { Stroke = SvgPaint.Parse(stroke, "stroke", line) };
        }

        if (Own(element, "fill-opacity") is { } fillOpacity)
        {
            style = style with { FillOpacity = Math.Clamp(SvgNumbers.Fraction(fillOpacity, "fill-opacity", line), 0, 1) };
        }

        if (Own(element, "stroke-opacity") is { } strokeOpacity)
        {
            style = style with { StrokeOpacity = Math.Clamp(SvgNumbers.Fraction(strokeOpacity, "stroke-opacity", line), 0, 1) };
        }

        if (Own(element, "stroke-width") is { } strokeWidth)
        {
            var width = SvgNumbers.Length(strokeWidth, "stroke-width", line, diagonal);
            style = style with { StrokeWidth = width >= 0 ? width : throw new SvgException($"stroke-width=\"{strokeWidth}\" is negative", line) };
        }

        if (Own(element, "stroke-linecap") is { } cap)
        {
            style = style with
            {
                LineCap = cap.Trim() switch
                {
                    "butt" => 0,
                    "round" => 1,
                    "square" => 2,
                    _ => throw new SvgException($"stroke-linecap=\"{cap}\" must be butt, round or square", line),
                },
            };
        }

        if (Own(element, "stroke-linejoin") is { } join)
        {
            style = style with
            {
                LineJoin = join.Trim() switch
                {
                    "miter" or "miter-clip" => 0,
                    "round" => 1,
                    "bevel" => 2,
                    _ => throw new SvgException($"stroke-linejoin=\"{join}\" must be miter, round or bevel", line),
                },
            };
        }

        if (Own(element, "stroke-miterlimit") is { } miterLimit)
        {
            style = style with { MiterLimit = Math.Max(1, SvgNumbers.Number(miterLimit, "stroke-miterlimit", line)) };
        }

        if (Own(element, "stroke-dasharray") is { } dashArray)
        {
            style = style with { DashArray = Dashes(dashArray, line, diagonal) };
        }

        if (Own(element, "stroke-dashoffset") is { } dashOffset)
        {
            style = style with { DashOffset = SvgNumbers.Length(dashOffset, "stroke-dashoffset", line, diagonal) };
        }

        if (Own(element, "fill-rule") is { } fillRule)
        {
            style = style with
            {
                EvenOdd = fillRule.Trim() switch
                {
                    "evenodd" => true,
                    "nonzero" => false,
                    _ => throw new SvgException($"fill-rule=\"{fillRule}\" must be nonzero or evenodd", line),
                },
            };
        }

        if (Own(element, "visibility") is { } visibility)
        {
            style = style with { Visible = visibility.Trim() == "visible" };
        }

        return style;
    }

    // An inheritable property set on the element itself; "inherit" keeps the parent's value.
    private static string? Own(SvgElement element, string name)
    {
        var value = element[name];
        return value is null || value.Trim().Equals("inherit", StringComparison.OrdinalIgnoreCase) ? null : value;
    }

    private static double[] Dashes(string text, int line, double diagonal)
    {
        if (text.Trim().Equals("none", StringComparison.OrdinalIgnoreCase))
        {
            return [];
        }

        var dashes = text.Split([' ', ',', '\t', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries)
            .Select(part => SvgNumbers.Length(part, "stroke-dasharray", line, diagonal))
            .ToArray();
        if (dashes.Any(dash => dash < 0))
        {
            throw new SvgException($"stroke-dasharray=\"{text}\" has a negative length", line);
        }

        // All zero is a solid line; an odd count repeats, as SVG specifies.
        return dashes.Sum() == 0 ? [] : dashes.Length % 2 == 1 ? [.. dashes, .. dashes] : dashes;
    }
}
