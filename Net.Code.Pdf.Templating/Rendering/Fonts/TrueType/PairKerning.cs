using System.Collections.Concurrent;
using System.Numerics;
using System.Text;

namespace Net.Code.Pdf.Templating.Rendering.Fonts.TrueType;

/// <summary>
/// The pair kerning of a font: the <c>kern</c> feature of its <c>GPOS</c> table (pair adjustments, formats 1 and 2, also
/// through extension lookups) for the script of the pair, else its <c>kern</c> table (format 0). Only the first glyph's
/// advance is read, which is all that kerning of horizontal text uses. A damaged table gives no kerning instead of an
/// error: the text is still right without it. Safe to share between threads.
/// </summary>
internal sealed class PairKerning
{
    private const int PairAdjustment = 2;
    private const int Extension = 9;
    private const int XAdvance = 0x0004;

    // A font lives as long as its template, so the pairs it remembers are limited: text of a few languages has some hundreds,
    // and this many take less than 1 MB. Other pairs are read again.
    private const int MaximumRememberedPairs = 8_000;

    private readonly ReadOnlyMemory<byte> _gpos;
    private readonly ReadOnlyMemory<byte> _kern;

    // The offsets in GPOS of the pair adjustment subtables, by lookup, for each script.
    private readonly long[][] _latin;
    private readonly long[][] _greek;
    private readonly long[][] _cyrillic;
    private readonly ConcurrentDictionary<(ushort Left, ushort Right, long[][] Lookups), short> _pairs = new();
    private int _remembered;

    public PairKerning(ReadOnlyMemory<byte> gpos, ReadOnlyMemory<byte> kern)
    {
        _gpos = gpos;
        _kern = kern;
        _latin = OpenTypeLayout.Lookups(_gpos, "GPOS", "latn", "kern", PairAdjustment, Extension);
        _greek = OpenTypeLayout.Lookups(_gpos, "GPOS", "grek", "kern", PairAdjustment, Extension);
        _cyrillic = OpenTypeLayout.Lookups(_gpos, "GPOS", "cyrl", "kern", PairAdjustment, Extension);
    }

    /// <summary>The change of the space between two glyphs, in font units (negative: closer).</summary>
    public short Get(ushort left, ushort right, int leftCodePoint, int rightCodePoint)
    {
        var lookups = LookupsFor(leftCodePoint) ?? LookupsFor(rightCodePoint) ?? _latin;
        if (lookups.Length == 0 && _kern.IsEmpty)
        {
            return 0;
        }

        var key = (left, right, lookups);
        if (_pairs.TryGetValue(key, out var kerning))
        {
            return kerning;
        }

        kerning = Read(left, right, lookups);
        if (Volatile.Read(ref _remembered) < MaximumRememberedPairs && _pairs.TryAdd(key, kerning))
        {
            Interlocked.Increment(ref _remembered);
        }

        return kerning;
    }

    // The lookups of a letter's script; null for characters every script uses (digits, punctuation).
    private long[][]? LookupsFor(int codePoint)
    {
        if (codePoint is (>= 0x0370 and <= 0x03FF) or (>= 0x1F00 and <= 0x1FFF))
        {
            return _greek;
        }

        if (codePoint is (>= 0x0400 and <= 0x052F) or (>= 0x1C80 and <= 0x1C8F) or (>= 0x2DE0 and <= 0x2DFF) or (>= 0xA640 and <= 0xA69F))
        {
            return _cyrillic;
        }

        return Rune.IsValid(codePoint) && Rune.IsLetter(new Rune(codePoint)) ? _latin : null;
    }

    private short Read(ushort left, ushort right, long[][] lookups)
    {
        try
        {
            if (lookups.Length == 0)
            {
                return FromKernTable(left, right);
            }

            var total = 0;
            var gpos = new FontData(_gpos.Span, "GPOS");
            foreach (var subtables in lookups)
            {
                foreach (var subtable in subtables)
                {
                    if (FromSubtable(gpos, subtable, left, right) is { } value)
                    {
                        // The first subtable that has the pair ends the lookup.
                        total += value;
                        break;
                    }
                }
            }

            return (short)Math.Clamp(total, short.MinValue, short.MaxValue);
        }
        catch (InvalidDataException)
        {
            return 0;
        }
    }

    // ---- GPOS ----

    // The pair's value, or null when the subtable doesn't have the pair.
    private static short? FromSubtable(FontData gpos, long subtable, ushort left, ushort right)
    {
        var coverage = OpenTypeLayout.CoverageIndex(gpos, subtable + gpos.UInt16(subtable + 2), left);
        if (coverage < 0)
        {
            return null;
        }

        int format = gpos.UInt16(subtable);
        int firstFormat = gpos.UInt16(subtable + 4);
        var firstSize = ValueSize(firstFormat);
        var valuesSize = firstSize + ValueSize(gpos.UInt16(subtable + 6));
        if (format == 1)
        {
            if (coverage >= gpos.UInt16(subtable + 8))
            {
                return null;
            }

            var pairs = subtable + gpos.UInt16(subtable + 10 + (coverage * 2L));
            long recordSize = 2 + valuesSize;
            int low = 0, high = gpos.UInt16(pairs) - 1;
            while (low <= high)
            {
                var middle = (low + high) / 2;
                var record = pairs + 2 + (middle * recordSize);
                int glyph = gpos.UInt16(record);
                if (glyph == right)
                {
                    return Advance(gpos, record + 2, firstFormat);
                }

                if (glyph < right)
                {
                    low = middle + 1;
                }
                else
                {
                    high = middle - 1;
                }
            }

            return null;
        }

        if (format != 2)
        {
            return null;
        }

        int leftClass = ClassOf(gpos, subtable + gpos.UInt16(subtable + 8), left);
        int rightClass = ClassOf(gpos, subtable + gpos.UInt16(subtable + 10), right);
        int leftCount = gpos.UInt16(subtable + 12);
        int rightCount = gpos.UInt16(subtable + 14);
        return leftClass < leftCount && rightClass < rightCount
            ? Advance(gpos, subtable + 16 + (((leftClass * (long)rightCount) + rightClass) * valuesSize), firstFormat)
            : null;
    }

    private static int ValueSize(int format) => 2 * BitOperations.PopCount((uint)format & 0xFF);

    private static short Advance(FontData gpos, long value, int format) =>
        (format & XAdvance) == 0 ? (short)0 : gpos.Int16(value + ValueSize(format & (XAdvance - 1)));

    // The class of a glyph; 0 for one the table doesn't name.
    private static int ClassOf(FontData gpos, long classes, ushort glyph)
    {
        if (gpos.UInt16(classes) == 1)
        {
            var index = glyph - gpos.UInt16(classes + 2);
            return index >= 0 && index < gpos.UInt16(classes + 4) ? gpos.UInt16(classes + 6 + (index * 2L)) : 0;
        }

        int low = 0, high = gpos.UInt16(classes + 2) - 1;
        while (low <= high)
        {
            var middle = (low + high) / 2;
            var record = classes + 4 + (middle * 6L);
            if (glyph < gpos.UInt16(record))
            {
                high = middle - 1;
            }
            else if (glyph > gpos.UInt16(record + 2))
            {
                low = middle + 1;
            }
            else
            {
                return gpos.UInt16(record + 4);
            }
        }

        return 0;
    }

    // ---- kern ----

    private short FromKernTable(ushort left, ushort right)
    {
        var kern = new FontData(_kern.Span, "kern");

        // Version 0 (OpenType); Apple's version 1.0 has other subtable headers.
        if (kern.UInt16(0) != 0)
        {
            return 0;
        }

        const int horizontal = 0x0001, minimumOrCrossStream = 0x0006, replaces = 0x0008;
        var total = 0;
        long subtable = 4;
        int count = kern.UInt16(2);
        for (var i = 0; i < count; i++)
        {
            int coverage = kern.UInt16(subtable + 4);
            if (coverage >> 8 == 0 && (coverage & horizontal) != 0 && (coverage & minimumOrCrossStream) == 0 &&
                FromPairs(kern, subtable, left, right) is { } value)
            {
                total = (coverage & replaces) != 0 ? value : total + value;
            }

            subtable += kern.UInt16(subtable + 2);
        }

        return (short)Math.Clamp(total, short.MinValue, short.MaxValue);
    }

    private static short? FromPairs(FontData kern, long subtable, ushort left, ushort right)
    {
        var key = ((uint)left << 16) | right;
        int low = 0, high = kern.UInt16(subtable + 6) - 1;
        while (low <= high)
        {
            var middle = (low + high) / 2;
            var record = subtable + 14 + (middle * 6L);
            var pair = kern.UInt32(record);
            if (pair == key)
            {
                return kern.Int16(record + 4);
            }

            if (pair < key)
            {
                low = middle + 1;
            }
            else
            {
                high = middle - 1;
            }
        }

        return null;
    }
}
