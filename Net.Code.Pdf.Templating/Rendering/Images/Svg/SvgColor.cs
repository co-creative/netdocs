using System.Collections.Frozen;
using System.Globalization;

namespace Net.Code.Pdf.Templating.Rendering.Images.Svg;

/// <summary>An sRGB colour with an alpha (from <c>rgba()</c>, <c>hsla()</c> or <c>#rrggbbaa</c>; otherwise 1).</summary>
internal readonly record struct SvgColor(byte R, byte G, byte B, double Alpha = 1)
{
    public static SvgColor Black { get; } = new(0, 0, 0);

    // The SVG 1.1 colour keywords (= CSS3), as name:rrggbb.
    private static readonly FrozenDictionary<string, SvgColor> Keywords = (
        "aliceblue:f0f8ff antiquewhite:faebd7 aqua:00ffff aquamarine:7fffd4 azure:f0ffff beige:f5f5dc bisque:ffe4c4 " +
        "black:000000 blanchedalmond:ffebcd blue:0000ff blueviolet:8a2be2 brown:a52a2a burlywood:deb887 " +
        "cadetblue:5f9ea0 chartreuse:7fff00 chocolate:d2691e coral:ff7f50 cornflowerblue:6495ed cornsilk:fff8dc " +
        "crimson:dc143c cyan:00ffff darkblue:00008b darkcyan:008b8b darkgoldenrod:b8860b darkgray:a9a9a9 " +
        "darkgreen:006400 darkgrey:a9a9a9 darkkhaki:bdb76b darkmagenta:8b008b darkolivegreen:556b2f " +
        "darkorange:ff8c00 darkorchid:9932cc darkred:8b0000 darksalmon:e9967a darkseagreen:8fbc8f " +
        "darkslateblue:483d8b darkslategray:2f4f4f darkslategrey:2f4f4f darkturquoise:00ced1 darkviolet:9400d3 " +
        "deeppink:ff1493 deepskyblue:00bfff dimgray:696969 dimgrey:696969 dodgerblue:1e90ff firebrick:b22222 " +
        "floralwhite:fffaf0 forestgreen:228b22 fuchsia:ff00ff gainsboro:dcdcdc ghostwhite:f8f8ff gold:ffd700 " +
        "goldenrod:daa520 gray:808080 grey:808080 green:008000 greenyellow:adff2f honeydew:f0fff0 hotpink:ff69b4 " +
        "indianred:cd5c5c indigo:4b0082 ivory:fffff0 khaki:f0e68c lavender:e6e6fa lavenderblush:fff0f5 " +
        "lawngreen:7cfc00 lemonchiffon:fffacd lightblue:add8e6 lightcoral:f08080 lightcyan:e0ffff " +
        "lightgoldenrodyellow:fafad2 lightgray:d3d3d3 lightgreen:90ee90 lightgrey:d3d3d3 lightpink:ffb6c1 " +
        "lightsalmon:ffa07a lightseagreen:20b2aa lightskyblue:87cefa lightslategray:778899 lightslategrey:778899 " +
        "lightsteelblue:b0c4de lightyellow:ffffe0 lime:00ff00 limegreen:32cd32 linen:faf0e6 magenta:ff00ff " +
        "maroon:800000 mediumaquamarine:66cdaa mediumblue:0000cd mediumorchid:ba55d3 mediumpurple:9370db " +
        "mediumseagreen:3cb371 mediumslateblue:7b68ee mediumspringgreen:00fa9a mediumturquoise:48d1cc " +
        "mediumvioletred:c71585 midnightblue:191970 mintcream:f5fffa mistyrose:ffe4e1 moccasin:ffe4b5 " +
        "navajowhite:ffdead navy:000080 oldlace:fdf5e6 olive:808000 olivedrab:6b8e23 orange:ffa500 " +
        "orangered:ff4500 orchid:da70d6 palegoldenrod:eee8aa palegreen:98fb98 paleturquoise:afeeee " +
        "palevioletred:db7093 papayawhip:ffefd5 peachpuff:ffdab9 peru:cd853f pink:ffc0cb plum:dda0dd " +
        "powderblue:b0e0e6 purple:800080 rebeccapurple:663399 red:ff0000 rosybrown:bc8f8f royalblue:4169e1 " +
        "saddlebrown:8b4513 salmon:fa8072 sandybrown:f4a460 seagreen:2e8b57 seashell:fff5ee sienna:a0522d " +
        "silver:c0c0c0 skyblue:87ceeb slateblue:6a5acd slategray:708090 slategrey:708090 snow:fffafa " +
        "springgreen:00ff7f steelblue:4682b4 tan:d2b48c teal:008080 thistle:d8bfd8 tomato:ff6347 " +
        "turquoise:40e0d0 violet:ee82ee wheat:f5deb3 white:ffffff whitesmoke:f5f5f5 yellow:ffff00 " +
        "yellowgreen:9acd32")
        .Split(' ')
        .Select(entry => entry.Split(':'))
        .ToFrozenDictionary(
            entry => entry[0],
            entry => Hex(entry[1]),
            StringComparer.OrdinalIgnoreCase);

    /// <summary>Parses a colour; <c>transparent</c> gives alpha 0. <c>none</c> and <c>currentColor</c> are the caller's.</summary>
    public static SvgColor Parse(string text, string name, int line)
    {
        var value = text.Trim();
        if (Keywords.TryGetValue(value, out var keyword))
        {
            return keyword;
        }

        if (value.Equals("transparent", StringComparison.OrdinalIgnoreCase))
        {
            return new SvgColor(0, 0, 0, 0);
        }

        if (value.StartsWith('#') && value.Length is 4 or 5 or 7 or 9 && value[1..].All(char.IsAsciiHexDigit))
        {
            var digits = value.Length <= 5 ? string.Concat(value[1..].Select(c => $"{c}{c}")) : value[1..];
            var color = Hex(digits[..6]);
            return digits.Length == 8 ? color with { Alpha = Convert.ToByte(digits[6..], 16) / 255d } : color;
        }

        var open = value.IndexOf('(', StringComparison.Ordinal);
        if (open > 0 && value.EndsWith(')'))
        {
            var function = value[..open].Trim().ToLowerInvariant();
            var arguments = value[(open + 1)..^1].Split([',', ' ', '/'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (function is "rgb" or "rgba" && arguments.Length is 3 or 4)
            {
                byte Channel(string argument) => (byte)Math.Round(Math.Clamp(
                    argument.EndsWith('%') ? SvgNumbers.Number(argument[..^1], name, line) * 2.55 : SvgNumbers.Number(argument, name, line), 0, 255));
                return new SvgColor(Channel(arguments[0]), Channel(arguments[1]), Channel(arguments[2]), AlphaOf(arguments, name, line));
            }

            if (function is "hsl" or "hsla" && arguments.Length is 3 or 4)
            {
                var hue = SvgNumbers.Number(arguments[0].Replace("deg", string.Empty, StringComparison.OrdinalIgnoreCase), name, line);
                var saturation = Math.Clamp(SvgNumbers.Fraction(arguments[1], name, line), 0, 1);
                var lightness = Math.Clamp(SvgNumbers.Fraction(arguments[2], name, line), 0, 1);
                var (r, g, b) = FromHsl(hue, saturation, lightness);
                return new SvgColor(r, g, b, AlphaOf(arguments, name, line));
            }
        }

        throw new SvgException($"{name}=\"{text}\" is not a colour this library understands (use #rrggbb, rgb(), hsl() or a colour name)", line);
    }

    private static double AlphaOf(string[] arguments, string name, int line) =>
        arguments.Length == 4 ? Math.Clamp(SvgNumbers.Fraction(arguments[3], name, line), 0, 1) : 1;

    private static SvgColor Hex(string rrggbb) => new(
        byte.Parse(rrggbb.AsSpan(0, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture),
        byte.Parse(rrggbb.AsSpan(2, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture),
        byte.Parse(rrggbb.AsSpan(4, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture));

    private static (byte R, byte G, byte B) FromHsl(double hue, double saturation, double lightness)
    {
        hue = ((hue % 360) + 360) % 360 / 360;
        var q = lightness < 0.5 ? lightness * (1 + saturation) : lightness + saturation - (lightness * saturation);
        var p = (2 * lightness) - q;

        byte Channel(double t)
        {
            t = (t + 1) % 1;
            var value = t < 1.0 / 6 ? p + ((q - p) * 6 * t)
                : t < 0.5 ? q
                : t < 2.0 / 3 ? p + ((q - p) * ((2.0 / 3) - t) * 6)
                : p;
            return (byte)Math.Round(value * 255);
        }

        return (Channel(hue + (1.0 / 3)), Channel(hue), Channel(hue - (1.0 / 3)));
    }
}
