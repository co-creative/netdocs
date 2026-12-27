using System.Globalization;
using System.Text;

namespace Net.Code.Pdf.Templating.Rendering.Fonts;

/// <summary>
/// The scripts the layout can't set: written from right to left, or with letters whose form or place depends on their
/// neighbours. Placed one by one from left to right they read wrong, so a character of one fails instead. Their currency
/// signs (฿, ৳, ៛) stand by themselves in text of any script, so those are fine.
/// </summary>
internal static class ComplexScripts
{
    private const int First = 0x0590;

    // Unicode blocks, in order; neighbouring blocks of scripts that are rarely named one by one share an entry.
    private static readonly (int Start, int End, string Name)[] Ranges =
    [
        (0x0590, 0x05FF, "Hebrew"),
        (0x0600, 0x06FF, "Arabic"),
        (0x0700, 0x074F, "Syriac"),
        (0x0750, 0x077F, "Arabic"),
        (0x0780, 0x07BF, "Thaana"),
        (0x07C0, 0x07FF, "N'Ko"),
        (0x0800, 0x083F, "Samaritan"),
        (0x0840, 0x085F, "Mandaic"),
        (0x0860, 0x086F, "Syriac"),
        (0x0870, 0x08FF, "Arabic"),
        (0x0900, 0x097F, "Devanagari"),
        (0x0980, 0x09FF, "Bengali"),
        (0x0A00, 0x0A7F, "Gurmukhi"),
        (0x0A80, 0x0AFF, "Gujarati"),
        (0x0B00, 0x0B7F, "Oriya"),
        (0x0B80, 0x0BFF, "Tamil"),
        (0x0C00, 0x0C7F, "Telugu"),
        (0x0C80, 0x0CFF, "Kannada"),
        (0x0D00, 0x0D7F, "Malayalam"),
        (0x0D80, 0x0DFF, "Sinhala"),
        (0x0E00, 0x0E7F, "Thai"),
        (0x0E80, 0x0EFF, "Lao"),
        (0x0F00, 0x0FFF, "Tibetan"),
        (0x1000, 0x109F, "Myanmar"),
        (0x1780, 0x17FF, "Khmer"),
        (0x1800, 0x18AF, "Mongolian"),
        (0x19E0, 0x19FF, "Khmer"),
        (0xA8E0, 0xA8FF, "Devanagari"),
        (0xA9E0, 0xA9FF, "Myanmar"),
        (0xAA60, 0xAA7F, "Myanmar"),
        (0xFB1D, 0xFB4F, "Hebrew"),
        (0xFB50, 0xFDFF, "Arabic"),
        (0xFE70, 0xFEFE, "Arabic"),
        (0x10800, 0x10FFF, "Right-to-left"),
        (0x1E800, 0x1EFFF, "Right-to-left"),
    ];

    /// <summary>The name of the character's script when the layout can't set it, else null.</summary>
    public static string? NameOf(int codePoint)
    {
        if (codePoint < First)
        {
            return null;
        }

        foreach (var (start, end, name) in Ranges)
        {
            if (codePoint <= end)
            {
                return codePoint >= start && !IsCurrencySign(codePoint) ? name : null;
            }
        }

        return null;
    }

    private static bool IsCurrencySign(int codePoint) =>
        Rune.GetUnicodeCategory(new Rune(codePoint)) == UnicodeCategory.CurrencySymbol;

    /// <summary>Why a character of <paramref name="script"/> fails, to follow the character in a message.</summary>
    public static string Explain(string script) =>
        $"is {script} text, which isn't supported: it runs from right to left or its letters take their form or place " +
        "from their neighbours, and the layout does neither.";
}
