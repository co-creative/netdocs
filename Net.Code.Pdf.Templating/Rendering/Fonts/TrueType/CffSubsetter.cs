using System.Buffers.Binary;

namespace Net.Code.Pdf.Templating.Rendering.Fonts.TrueType;

/// <summary>
/// Subsets the <c>CFF </c> table of an OpenType font (Adobe Technical Notes 5176 and 5177), keeping glyph ids: the
/// outline of a glyph that isn't used becomes a lone <c>endchar</c> and a subroutine the used outlines don't call a lone
/// <c>return</c>. The subroutines in use are found by following the outlines. Where that isn't certain (a computed
/// subroutine number, the deprecated accented form of <c>endchar</c>, damaged data) there is no subset and the caller
/// embeds the font whole. The output depends only on the font and the set of glyphs.
/// </summary>
internal static class CffSubsetter
{
    private const int OpCharset = 15;
    private const int OpEncoding = 16;
    private const int OpCharStrings = 17;
    private const int OpPrivate = 18;
    private const int OpSubrs = 19;
    private const int OpUniqueId = 13;
    private const int OpXuid = 1214;
    private const int OpCharstringType = 1206;
    private const int OpRos = 1230;

    // The largest predefined charset number; larger values are offsets.
    private const int LastPredefinedCharset = 2;

    private static readonly byte[] EndChar = [14];
    private static readonly byte[] Return = [11];

    /// <summary>Whether the table's Top DICT has <c>ROS</c>: a CID-keyed font.</summary>
    public static bool IsCidKeyed(FontData cff) => TopDict(cff, out _).Any(entry => entry.Operator == OpRos);

    /// <summary>
    /// An OpenType font with the outlines of glyph 0 and <paramref name="glyphIds"/>, and the tables a PDF needs; null
    /// when the font has to be embedded whole.
    /// </summary>
    public static byte[]? Subset(TrueTypeFile font, IEnumerable<ushort> glyphIds)
    {
        ArgumentNullException.ThrowIfNull(font);
        var kept = new SortedSet<ushort>(glyphIds) { 0 };
        if (Tables(font, kept) is not { } tables)
        {
            return null;
        }

        return TrueTypeSubsetter.Finish(tables, TrueTypeFile.CffVersion);
    }

    /// <summary>The tables of the subset, without a checksum in <c>head</c>; null when the font can't be subset.</summary>
    public static SortedDictionary<string, byte[]>? Tables(TrueTypeFile font, SortedSet<ushort> kept)
    {
        if (!font.TryGetTable("CFF ", out var table) || SubsetTable(table.Span, font.NumGlyphs, kept) is not { } cff)
        {
            return null;
        }

        var tables = new SortedDictionary<string, byte[]>(StringComparer.Ordinal)
        {
            ["CFF "] = cff,
            ["hmtx"] = TrueTypeSubsetter.HorizontalMetrics(font, kept),
        };
        foreach (var tag in (string[])["head", "hhea", "maxp"])
        {
            font.TryGetTable(tag, out var original);
            tables[tag] = original.ToArray();
        }

        return tables;
    }

    /// <summary>The <c>CFF </c> table with only the outlines of <paramref name="kept"/>; null when it can't be subset.</summary>
    internal static byte[]? SubsetTable(ReadOnlySpan<byte> table, int glyphCount, SortedSet<ushort> kept)
    {
        try
        {
            return WriteSubset(new FontData(table, "CFF "), glyphCount, kept);
        }
        catch (InvalidDataException)
        {
            return null;
        }
    }

    private static byte[]? WriteSubset(FontData cff, int glyphCount, SortedSet<ushort> kept)
    {
        var top = TopDict(cff, out var afterTop);
        var charStringsAt = Operands(top, OpCharStrings) is [var at] ? at : 0;
        if (charStringsAt <= 0 || Operands(top, OpPrivate) is not [var privateSize, var privateAt] ||
            top.Any(entry => entry.Operator == OpRos) || Operands(top, OpCharstringType) is { } type && type is not [2])
        {
            return null;
        }

        var strings = ReadIndex(cff, afterTop);
        var globalSubrs = ReadIndex(cff, strings.End);
        var charStrings = ReadIndex(cff, charStringsAt);
        if (charStrings.Count != glyphCount)
        {
            return null;
        }

        var privateDict = ReadDict(cff.Sub(privateAt, privateSize, "CFF "));
        var localSubrs = Operands(privateDict, OpSubrs) is [var subrsAt] ? ReadIndex(cff, (long)privateAt + subrsAt) : default;

        var tracer = new Tracer(cff, globalSubrs, localSubrs);
        foreach (var glyph in kept)
        {
            if (!tracer.Follow(charStrings.Item(glyph)))
            {
                return null;
            }
        }

        var charset = Operands(top, OpCharset) is [var charsetAt] && charsetAt > LastPredefinedCharset
            ? cff.Slice(charsetAt, CharsetLength(cff, charsetAt, glyphCount))
            : default;

        // The parts in the order they are written. The offsets in the DICTs have a fixed length, so the Top DICT can be
        // measured before they are known.
        var newTop = TopDictIndex(top, 0, 0, 0, 0);
        var start = cff.Slice(0, afterTop - DictIndexLength(cff));
        var stringIndex = cff.Slice(afterTop, strings.End - afterTop);
        var newGlobalSubrs = WriteIndex(cff, globalSubrs, tracer.UsedGlobal.Contains, Return);
        var newCharStrings = WriteIndex(cff, charStrings, glyph => kept.Contains((ushort)glyph), EndChar);
        var newPrivate = PrivateDict(privateDict);
        var newLocalSubrs = localSubrs.Count == 0 ? [] : WriteIndex(cff, localSubrs, tracer.UsedLocal.Contains, Return);

        var newCharsetAt = start.Length + newTop.Length + stringIndex.Length + newGlobalSubrs.Length;
        var newCharStringsAt = newCharsetAt + charset.Length;
        var newPrivateAt = newCharStringsAt + newCharStrings.Length;
        newTop = TopDictIndex(top, newCharsetAt, newCharStringsAt, newPrivate.Length, newPrivateAt);
        return [.. start, .. newTop, .. stringIndex, .. newGlobalSubrs, .. charset, .. newCharStrings, .. newPrivate, .. newLocalSubrs];
    }

    // --- INDEX ---------------------------------------------------------------------------------------------------

    /// <summary>An INDEX: the ranges of its items in the table, and the position after it.</summary>
    private readonly record struct Index(int[]? Offsets, long End)
    {
        public int Count => Offsets is null ? 0 : Offsets.Length - 1;

        public (int Start, int Length) Item(int index) => (Offsets![index], Offsets[index + 1] - Offsets[index]);
    }

    private static Index ReadIndex(FontData cff, long position)
    {
        int count = cff.UInt16(position);
        if (count == 0)
        {
            return new Index(null, position + 2);
        }

        int size = cff.Byte(position + 2);
        if (size is < 1 or > 4)
        {
            throw new InvalidDataException("The 'CFF ' table has an INDEX with a wrong offset size.");
        }

        var dataStart = position + 3 + ((count + 1L) * size) - 1;
        var offsets = new int[count + 1];
        for (var index = 0; index <= count; index++)
        {
            long value = 0;
            foreach (var b in cff.Slice(position + 3 + ((long)index * size), size))
            {
                value = (value << 8) | b;
            }

            var offset = dataStart + value;
            if (value < 1 || offset > cff.Length || (index > 0 && offset < offsets[index - 1]))
            {
                throw new InvalidDataException("The 'CFF ' table has an INDEX with an offset outside the table.");
            }

            offsets[index] = (int)offset;
        }

        return new Index(offsets, offsets[count]);
    }

    // The items that are used as they are, the others replaced by the stub.
    private static byte[] WriteIndex(FontData cff, Index index, Func<int, bool> used, byte[] stub)
    {
        var items = new List<byte[]>(index.Count);
        for (var item = 0; item < index.Count; item++)
        {
            var (start, length) = index.Item(item);
            items.Add(used(item) ? cff.Slice(start, length).ToArray() : stub);
        }

        return WriteIndex(items);
    }

    private static byte[] WriteIndex(List<byte[]> items)
    {
        if (items.Count == 0)
        {
            return [0, 0];
        }

        var dataLength = items.Sum(item => item.Length);
        var size = (dataLength + 1) switch { <= 0xFF => 1, <= 0xFFFF => 2, <= 0xFFFFFF => 3, _ => 4 };
        var header = 3 + ((items.Count + 1) * size);
        var result = new byte[header + dataLength];
        BinaryPrimitives.WriteUInt16BigEndian(result, (ushort)items.Count);
        result[2] = (byte)size;
        var offset = 1;
        for (var index = 0; index <= items.Count; index++)
        {
            for (var b = 0; b < size; b++)
            {
                result[3 + (index * size) + b] = (byte)(offset >> (8 * (size - 1 - b)));
            }

            if (index < items.Count)
            {
                items[index].CopyTo(result, header + offset - 1);
                offset += items[index].Length;
            }
        }

        return result;
    }

    // --- DICT ----------------------------------------------------------------------------------------------------

    /// <summary>An operator (two-byte operators as 1200 + the second byte), its operands (a real as 0) and its bytes.</summary>
    private readonly record struct DictEntry(int Operator, int[] Operands, byte[] Bytes);

    // The Top DICT of the font: the first item of the INDEX after the names. An OpenType font has one.
    private static List<DictEntry> TopDict(FontData cff, out long after)
    {
        var index = ReadIndex(cff, ReadIndex(cff, cff.Byte(2)).End);
        if (index.Count != 1)
        {
            throw new InvalidDataException("The 'CFF ' table doesn't have one Top DICT.");
        }

        after = index.End;
        var (start, length) = index.Item(0);
        return ReadDict(cff.Sub(start, length, "CFF "));
    }

    private static int DictIndexLength(FontData cff)
    {
        var names = ReadIndex(cff, cff.Byte(2)).End;
        return (int)(ReadIndex(cff, names).End - names);
    }

    private static List<DictEntry> ReadDict(FontData dict)
    {
        var entries = new List<DictEntry>();
        var operands = new List<int>();
        var start = 0;
        for (var at = 0; at < dict.Length;)
        {
            int b = dict.Byte(at++);
            switch (b)
            {
                case <= 21:
                    var op = b == 12 ? 1200 + dict.Byte(at++) : b;
                    entries.Add(new DictEntry(op, [.. operands], dict.Slice(start, at - start).ToArray()));
                    operands.Clear();
                    start = at;
                    break;
                case 28:
                    operands.Add(dict.Int16(at));
                    at += 2;
                    break;
                case 29:
                    operands.Add(dict.Int32(at));
                    at += 4;
                    break;
                case 30:
                    // A real number: nibbles up to 0xF.
                    while (dict.Byte(at++) is var pair && (pair & 0x0F) != 0x0F && (pair & 0xF0) != 0xF0)
                    {
                    }

                    operands.Add(0);
                    break;
                case >= 32 and <= 246:
                    operands.Add(b - 139);
                    break;
                case >= 247 and <= 250:
                    operands.Add(((b - 247) * 256) + dict.Byte(at++) + 108);
                    break;
                case >= 251 and <= 254:
                    operands.Add((-(b - 251) * 256) - dict.Byte(at++) - 108);
                    break;
                default:
                    throw new InvalidDataException($"The 'CFF ' table has an unknown byte {b} in a DICT.");
            }
        }

        return entries;
    }

    private static int[]? Operands(List<DictEntry> dict, int op) =>
        dict.Where(entry => entry.Operator == op).Select(entry => entry.Operands).LastOrDefault();

    private static byte[] TopDictIndex(List<DictEntry> top, int charsetAt, int charStringsAt, int privateSize, int privateAt)
    {
        var dict = new List<byte>();
        foreach (var entry in top)
        {
            switch (entry.Operator)
            {
                case OpUniqueId or OpXuid or OpEncoding:
                    break;
                case OpCharset when entry.Operands is [> LastPredefinedCharset]:
                    dict.AddRange([.. Number(charsetAt), OpCharset]);
                    break;
                case OpCharStrings:
                    dict.AddRange([.. Number(charStringsAt), OpCharStrings]);
                    break;
                case OpPrivate:
                    dict.AddRange([.. Number(privateSize), .. Number(privateAt), OpPrivate]);
                    break;
                default:
                    dict.AddRange(entry.Bytes);
                    break;
            }
        }

        return WriteIndex([[.. dict]]);
    }

    // The Private DICT, its local subroutines right after it.
    private static byte[] PrivateDict(List<DictEntry> dict)
    {
        var others = dict.Where(entry => entry.Operator is not (OpSubrs or OpUniqueId)).SelectMany(entry => entry.Bytes).ToArray();
        return dict.Any(entry => entry.Operator == OpSubrs) ? [.. others, .. Number(others.Length + 6), OpSubrs] : others;
    }

    // An integer operand of five bytes, whatever its value.
    private static byte[] Number(int value)
    {
        var bytes = new byte[5];
        bytes[0] = 29;
        BinaryPrimitives.WriteInt32BigEndian(bytes.AsSpan(1), value);
        return bytes;
    }

    private static long CharsetLength(FontData cff, long start, int glyphCount)
    {
        int format = cff.Byte(start);
        if (format == 0)
        {
            return 1 + (2L * (glyphCount - 1));
        }

        if (format > 2)
        {
            throw new InvalidDataException($"The 'CFF ' table has an unknown charset format {format}.");
        }

        var at = start + 1;
        for (var glyph = 1; glyph < glyphCount;)
        {
            glyph += 1 + (format == 1 ? cff.Byte(at + 2) : cff.UInt16(at + 2));
            at += format == 1 ? 3 : 4;
        }

        return at - start;
    }

    // --- Type 2 charstrings ----------------------------------------------------------------------------------------

    /// <summary>Follows outlines to find the subroutines they call.</summary>
    private readonly ref struct Tracer(FontData cff, Index global, Index local)
    {
        private const int MaxDepth = 10;

        // Far more than any glyph needs; stops a font made to call its subroutines endlessly.
        private const int MaxOperators = 1_000_000;

        private readonly FontData _cff = cff;

        public HashSet<int> UsedGlobal { get; } = [];

        public HashSet<int> UsedLocal { get; } = [];

        /// <summary>False when the outline has something the subsetter doesn't follow.</summary>
        public bool Follow((int Start, int Length) outline)
        {
            var state = new State();
            return Run(outline, state, 0) && state.Ended;
        }

        private bool Run((int Start, int Length) code, State state, int depth)
        {
            var data = _cff.Sub(code.Start, code.Length, "CFF ");
            var stack = state.Stack;
            for (var at = 0; at < data.Length;)
            {
                int b = data.Byte(at++);
                if (b is 28 or >= 32)
                {
                    // A 16.16 number (255) is never a subroutine number.
                    stack.Add(b switch
                    {
                        28 => data.Int16(at),
                        <= 246 => b - 139,
                        <= 250 => ((b - 247) * 256) + data.Byte(at) + 108,
                        <= 254 => (-(b - 251) * 256) - data.Byte(at) - 108,
                        _ => null,
                    });
                    at += b switch { 28 => 2, <= 246 => 0, <= 254 => 1, _ => 4 };
                    continue;
                }

                if (++state.Operators > MaxOperators)
                {
                    return false;
                }

                switch (b)
                {
                    case 1 or 3 or 18 or 23: // hstem, vstem, hstemhm, vstemhm
                        state.Hints += stack.Count / 2;
                        stack.Clear();
                        break;
                    case 19 or 20: // hintmask, cntrmask: numbers before it are vertical stems
                        state.Hints += stack.Count / 2;
                        stack.Clear();
                        at += (state.Hints + 7) / 8;
                        break;
                    case 4 or 5 or 6 or 7 or 8 or 21 or 22 or 24 or 25 or 26 or 27 or 30 or 31: // moves, lines, curves
                        stack.Clear();
                        break;
                    case 12 when data.Byte(at++) is 0 or (>= 34 and <= 37): // dotsection, flex
                        stack.Clear();
                        break;
                    case 10 or 29: // callsubr, callgsubr
                        var (subrs, used) = b == 10 ? (local, UsedLocal) : (global, UsedGlobal);
                        if (stack.Count == 0 || stack[^1] is not { } number || depth == MaxDepth)
                        {
                            return false;
                        }

                        stack.RemoveAt(stack.Count - 1);
                        number += subrs.Count < 1240 ? 107 : subrs.Count < 33900 ? 1131 : 32768;
                        if (number < 0 || number >= subrs.Count)
                        {
                            return false;
                        }

                        used.Add(number);
                        if (!Run(subrs.Item(number), state, depth + 1))
                        {
                            return false;
                        }

                        if (state.Ended)
                        {
                            return true;
                        }

                        break;
                    case 11: // return
                        return true;
                    case 14: // endchar; with four numbers (and a width) it builds an accented letter from two others
                        state.Ended = true;
                        return stack.Count < 4;
                    default:
                        return false;
                }
            }

            return true;
        }

        private sealed class State
        {
            public List<int?> Stack { get; } = [];

            public int Hints { get; set; }

            public int Operators { get; set; }

            public bool Ended { get; set; }
        }
    }
}
