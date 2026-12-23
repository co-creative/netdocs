using System.Globalization;

namespace Net.Code.Pdf.Templating.Rendering.Images.Svg;

/// <summary>
/// The limits that keep a hostile SVG from exhausting a server: file size, nesting, and the elements and path
/// commands drawn, counted after <c>use</c> references are expanded.
/// </summary>
internal sealed class SvgBudget
{
    public const int MaxBytes = 5_000_000;
    public const int MaxElements = 20_000;
    public const int MaxPathCommands = 1_000_000;
    public const int MaxDepth = 64;
    public const int MaxUseDepth = 32;

    private int _elements;
    private int _pathCommands;

    public void AddElement(int line)
    {
        if (++_elements > MaxElements)
        {
            throw new SvgException($"the drawing has more than {MaxElements} elements (counting what <use> repeats)", line);
        }
    }

    public void AddPathCommand(int line)
    {
        if (++_pathCommands > MaxPathCommands)
        {
            throw new SvgException($"the drawing has more than {MaxPathCommands} path commands (counting what <use> repeats)", line);
        }
    }
}

/// <summary>Numbers and lengths in SVG attributes, in user units (CSS pixels, 96 per inch).</summary>
internal static class SvgNumbers
{
    // Beyond this, coordinates are nonsense and their products could overflow.
    private const double MaxMagnitude = 1e9;

    public static double Finite(double value, int line)
    {
        return double.IsFinite(value) && Math.Abs(value) <= MaxMagnitude
            ? value
            : throw new SvgException($"the number {value.ToString(CultureInfo.InvariantCulture)} is out of range", line);
    }

    public static double Number(string text, string name, int line)
    {
        if (!double.TryParse(text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var value))
        {
            throw new SvgException($"{name}=\"{text}\" is not a number", line);
        }

        return double.IsFinite(value) && Math.Abs(value) <= MaxMagnitude
            ? value
            : throw new SvgException($"{name}=\"{text}\" is out of range", line);
    }

    /// <summary>A number, or a percentage of 1 (<c>50%</c> is 0.5): offsets and opacities.</summary>
    public static double Fraction(string text, string name, int line)
    {
        var trimmed = text.Trim();
        return trimmed.EndsWith('%')
            ? Number(trimmed[..^1], name, line) / 100
            : Number(trimmed, name, line);
    }

    /// <summary>
    /// A length with an optional unit (<c>px</c>, <c>pt</c>, <c>pc</c>, <c>mm</c>, <c>cm</c>, <c>in</c>) in user
    /// units; a percentage is of <paramref name="percentBase"/>. <c>em</c> and <c>ex</c> need fonts, so they fail.
    /// </summary>
    public static double Length(string text, string name, int line, double percentBase)
    {
        var trimmed = text.Trim();
        if (trimmed.EndsWith('%'))
        {
            return Number(trimmed[..^1], name, line) * percentBase / 100;
        }

        var unitStart = trimmed.Length;
        while (unitStart > 0 && char.IsAsciiLetter(trimmed[unitStart - 1]))
        {
            unitStart--;
        }

        var unit = trimmed[unitStart..].ToLowerInvariant();
        var factor = unit switch
        {
            "" or "px" => 1,
            "pt" => 96.0 / 72,
            "pc" => 16,
            "mm" => 96 / 25.4,
            "cm" => 96 / 2.54,
            "in" => 96,
            _ => throw new SvgException($"{name}=\"{text}\": the unit '{unit}' isn't supported (use px, pt, pc, mm, cm, in or %)", line),
        };

        return Finite(Number(trimmed[..unitStart], name, line) * factor, line);
    }

    /// <summary>
    /// A length that may be relative to a font: <c>em</c> (times <paramref name="fontSize"/>), <c>ex</c> (half of
    /// that), else as <see cref="Length"/> with percentages of <paramref name="percentBase"/>.
    /// </summary>
    public static double FontLength(string text, string name, int line, double fontSize, double percentBase)
    {
        var trimmed = text.Trim();
        if (trimmed.EndsWith("em", StringComparison.OrdinalIgnoreCase))
        {
            return Finite(Number(trimmed[..^2], name, line) * fontSize, line);
        }

        if (trimmed.EndsWith("ex", StringComparison.OrdinalIgnoreCase))
        {
            return Finite(Number(trimmed[..^2], name, line) * fontSize / 2, line);
        }

        return Length(trimmed, name, line, percentBase);
    }

    /// <summary>A list of numbers separated by spaces or commas (<c>viewBox</c>, <c>stroke-dasharray</c>).</summary>
    public static double[] List(string text, string name, int line)
    {
        return [.. text.Split([' ', ',', '\t', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries).Select(part => Length(part, name, line, 0))];
    }
}
