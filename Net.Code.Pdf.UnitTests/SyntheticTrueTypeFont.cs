using System.Buffers.Binary;
using System.Text;

namespace Net.Code.Pdf.UnitTests;

/// <summary>
/// Builds small TrueType fonts for tests: glyph 0 (.notdef) and one square glyph per mapped code point (BMP and
/// beyond), optionally a composite glyph, with a format 4 (3,1) and a format 12 (3,10) cmap. Tests that need a
/// damaged font patch the returned bytes at <see cref="TableOffset"/>.
/// </summary>
internal sealed class SyntheticTrueTypeFont
{
    public const int UnitsPerEm = 1000;

    private readonly List<(int CodePoint, ushort Glyph)> _mappings = [];
    private readonly List<(byte[] Outline, ushort Advance)> _glyphs = [];

    public SyntheticTrueTypeFont()
    {
        _glyphs.Add((Square(0), 500));
    }

    public bool LongLoca { get; init; }

    /// <summary>Writes only the (3,1) format 4 subtable, as the last bytes of the cmap table.</summary>
    public bool Format4Only { get; init; }

    /// <summary>Writes only a (3,0) symbol format 4 subtable, as symbol fonts do (code points U+F020-U+F0FF).</summary>
    public bool SymbolOnly { get; init; }

    public string PostScriptName { get; init; } = "Synthetic-Regular";

    public int GlyphCount => _glyphs.Count;

    /// <summary>Adds a square glyph for <paramref name="codePoint"/>; its advance is 400 + glyph id.</summary>
    public ushort Map(int codePoint)
    {
        var glyph = (ushort)_glyphs.Count;
        _glyphs.Add((Square(glyph), (ushort)(400 + glyph)));
        _mappings.Add((codePoint, glyph));
        return glyph;
    }

    /// <summary>Adds a composite glyph built from <paramref name="components"/>, mapped to <paramref name="codePoint"/>.</summary>
    public ushort MapComposite(int codePoint, params ushort[] components)
    {
        var glyph = (ushort)_glyphs.Count;
        _glyphs.Add((Composite(components), 900));
        _mappings.Add((codePoint, glyph));
        return glyph;
    }

    /// <summary>Adds a glyph that no code point maps to (e.g. a composite component).</summary>
    public ushort AddUnmapped()
    {
        var glyph = (ushort)_glyphs.Count;
        _glyphs.Add((Square(glyph), 300));
        return glyph;
    }

    public byte[] Build()
    {
        var glyf = new List<byte>();
        var offsets = new List<int>();
        foreach (var (outline, _) in _glyphs)
        {
            offsets.Add(glyf.Count);
            glyf.AddRange(outline);
            while (glyf.Count % 4 != 0)
            {
                glyf.Add(0);
            }
        }

        offsets.Add(glyf.Count);

        var tables = new SortedDictionary<string, byte[]>(StringComparer.Ordinal)
        {
            ["OS/2"] = Os2(),
            ["cmap"] = Cmap(),
            ["glyf"] = [.. glyf],
            ["head"] = Head(),
            ["hhea"] = Hhea(),
            ["hmtx"] = Hmtx(),
            ["loca"] = Loca(offsets),
            ["maxp"] = Maxp(),
            ["name"] = Name(),
            ["post"] = Post(),
        };

        var header = 12 + (16 * tables.Count);
        var output = new byte[header + tables.Values.Sum(table => (table.Length + 3) & ~3)];
        BinaryPrimitives.WriteUInt32BigEndian(output, 0x00010000);
        BinaryPrimitives.WriteUInt16BigEndian(output.AsSpan(4), (ushort)tables.Count);
        var position = header;
        var index = 0;
        foreach (var (tag, data) in tables)
        {
            var record = output.AsSpan(12 + (16 * index++));
            Encoding.ASCII.GetBytes(tag, record);
            BinaryPrimitives.WriteUInt32BigEndian(record[8..], (uint)position);
            BinaryPrimitives.WriteUInt32BigEndian(record[12..], (uint)data.Length);
            data.CopyTo(output, position);
            position += (data.Length + 3) & ~3;
        }

        return output;
    }

    /// <summary>The offset of a table in a font file, from its table directory.</summary>
    public static int TableOffset(byte[] font, string tag)
    {
        int count = BinaryPrimitives.ReadUInt16BigEndian(font.AsSpan(4));
        for (var i = 0; i < count; i++)
        {
            var record = 12 + (16 * i);
            if (Encoding.ASCII.GetString(font, record, 4) == tag)
            {
                return (int)BinaryPrimitives.ReadUInt32BigEndian(font.AsSpan(record + 8));
            }
        }

        throw new ArgumentException($"No table {tag}.", nameof(tag));
    }

    /// <summary>The offset of a table's directory record.</summary>
    public static int TableRecord(byte[] font, string tag)
    {
        int count = BinaryPrimitives.ReadUInt16BigEndian(font.AsSpan(4));
        for (var i = 0; i < count; i++)
        {
            var record = 12 + (16 * i);
            if (Encoding.ASCII.GetString(font, record, 4) == tag)
            {
                return record;
            }
        }

        throw new ArgumentException($"No table {tag}.", nameof(tag));
    }

    private static byte[] Square(int seed)
    {
        // One contour of four on-curve points; coordinates are deltas (int16).
        var size = (short)(100 + (seed % 400));
        var writer = new BigEndianWriter();
        writer.Int16(1).Int16(0).Int16(0).Int16(size).Int16(size);
        writer.UInt16(3).UInt16(0);
        writer.Byte(0x01).Byte(0x01).Byte(0x01).Byte(0x01);
        writer.Int16(0).Int16(size).Int16(0).Int16((short)-size);
        writer.Int16(0).Int16(0).Int16(size).Int16(0);
        return writer.ToArray();
    }

    private static byte[] Composite(ushort[] components)
    {
        const ushort argsAreWords = 0x0001, argsAreXyValues = 0x0002, moreComponents = 0x0020, weHaveAScale = 0x0008;
        var writer = new BigEndianWriter();
        writer.Int16(-1).Int16(0).Int16(0).Int16(900).Int16(900);
        for (var i = 0; i < components.Length; i++)
        {
            var more = i < components.Length - 1 ? moreComponents : (ushort)0;
            var scale = i == 1 ? weHaveAScale : (ushort)0;
            writer.UInt16((ushort)(argsAreWords | argsAreXyValues | more | scale)).UInt16(components[i]);
            writer.Int16((short)(i * 300)).Int16(0);
            if (scale != 0)
            {
                writer.UInt16(0x4000);
            }
        }

        return writer.ToArray();
    }

    private byte[] Head()
    {
        var writer = new BigEndianWriter();
        writer.UInt32(0x00010000).UInt32(0x00010000).UInt32(0).UInt32(0x5F0F3CF5);
        writer.UInt16(0x000B).UInt16(UnitsPerEm);
        writer.UInt32(0).UInt32(0).UInt32(0).UInt32(0);
        writer.Int16(0).Int16(-200).Int16(1000).Int16(800);
        writer.UInt16(0).UInt16(8).Int16(2).Int16((short)(LongLoca ? 1 : 0)).Int16(0);
        return writer.ToArray();
    }

    private byte[] Hhea()
    {
        var writer = new BigEndianWriter();
        writer.UInt32(0x00010000).Int16(800).Int16(-200).Int16(90).UInt16(1000);
        writer.Int16(0).Int16(0).Int16(1000).Int16(1).Int16(0).Int16(0);
        writer.Int16(0).Int16(0).Int16(0).Int16(0).Int16(0).UInt16((ushort)_glyphs.Count);
        return writer.ToArray();
    }

    private byte[] Hmtx()
    {
        var writer = new BigEndianWriter();
        foreach (var (_, advance) in _glyphs)
        {
            writer.UInt16(advance).Int16(0);
        }

        return writer.ToArray();
    }

    private byte[] Maxp()
    {
        var writer = new BigEndianWriter();
        writer.UInt32(0x00010000).UInt16((ushort)_glyphs.Count);
        for (var i = 0; i < 13; i++)
        {
            writer.UInt16(i == 6 ? (ushort)2 : (ushort)0);
        }

        return writer.ToArray();
    }

    private byte[] Loca(List<int> offsets)
    {
        var writer = new BigEndianWriter();
        foreach (var offset in offsets)
        {
            if (LongLoca)
            {
                writer.UInt32((uint)offset);
            }
            else
            {
                writer.UInt16((ushort)(offset / 2));
            }
        }

        return writer.ToArray();
    }

    private byte[] Cmap()
    {
        var bmp = _mappings.Where(mapping => mapping.CodePoint <= 0xFFFF).OrderBy(mapping => mapping.CodePoint).ToList();
        var all = _mappings.OrderBy(mapping => mapping.CodePoint).ToList();

        // Format 4: one segment per code point plus the final 0xFFFF segment.
        var segments = bmp.Count + 1;
        var format4 = new BigEndianWriter();
        var searchRange = 2 * (1 << (int)Math.Floor(Math.Log2(segments)));
        format4.UInt16(4).UInt16((ushort)(16 + (8 * segments))).UInt16(0).UInt16((ushort)(segments * 2));
        format4.UInt16((ushort)searchRange).UInt16((ushort)Math.Log2(searchRange / 2)).UInt16((ushort)((segments * 2) - searchRange));
        foreach (var (code, _) in bmp)
        {
            format4.UInt16((ushort)code);
        }

        format4.UInt16(0xFFFF).UInt16(0);
        foreach (var (code, _) in bmp)
        {
            format4.UInt16((ushort)code);
        }

        format4.UInt16(0xFFFF);
        foreach (var (code, glyph) in bmp)
        {
            format4.UInt16((ushort)((glyph - code) & 0xFFFF));
        }

        format4.UInt16(1);
        for (var i = 0; i < segments; i++)
        {
            format4.UInt16(0);
        }

        var format12 = new BigEndianWriter();
        format12.UInt16(12).UInt16(0).UInt32((uint)(16 + (12 * all.Count))).UInt32(0).UInt32((uint)all.Count);
        foreach (var (code, glyph) in all)
        {
            format12.UInt32((uint)code).UInt32((uint)code).UInt32(glyph);
        }

        var format4Bytes = format4.ToArray();
        var writer = new BigEndianWriter();
        if (Format4Only || SymbolOnly)
        {
            return writer.UInt16(0).UInt16(1).UInt16(3).UInt16((ushort)(SymbolOnly ? 0 : 1)).UInt32(12).Bytes(format4Bytes).ToArray();
        }

        writer.UInt16(0).UInt16(2);
        writer.UInt16(3).UInt16(1).UInt32(20);
        writer.UInt16(3).UInt16(10).UInt32((uint)(20 + format4Bytes.Length));
        writer.Bytes(format4Bytes).Bytes(format12.ToArray());
        return writer.ToArray();
    }

    private byte[] Name()
    {
        var name = Encoding.BigEndianUnicode.GetBytes(PostScriptName);
        var writer = new BigEndianWriter();
        writer.UInt16(0).UInt16(1).UInt16(18);
        writer.UInt16(3).UInt16(1).UInt16(0x409).UInt16(6).UInt16((ushort)name.Length).UInt16(0);
        writer.Bytes(name);
        return writer.ToArray();
    }

    private static byte[] Os2()
    {
        var writer = new BigEndianWriter();
        writer.UInt16(4).Int16(500).UInt16(400).UInt16(5).UInt16(0);
        while (writer.Length < 68)
        {
            writer.UInt16(0);
        }

        writer.Int16(800).Int16(-200).Int16(90).UInt16(800).UInt16(200);
        while (writer.Length < 88)
        {
            writer.UInt16(0);
        }

        writer.Int16(700);
        while (writer.Length < 96)
        {
            writer.UInt16(0);
        }

        return writer.ToArray();
    }

    private static byte[] Post()
    {
        var writer = new BigEndianWriter();
        writer.UInt32(0x00030000).Int32(-12 * 65536).Int16(-100).Int16(50).UInt32(0);
        writer.UInt32(0).UInt32(0).UInt32(0).UInt32(0);
        return writer.ToArray();
    }

    private sealed class BigEndianWriter
    {
        private readonly List<byte> _bytes = [];

        public int Length => _bytes.Count;

        public BigEndianWriter Byte(byte value)
        {
            _bytes.Add(value);
            return this;
        }

        public BigEndianWriter UInt16(ushort value) => Byte((byte)(value >> 8)).Byte((byte)value);

        public BigEndianWriter Int16(short value) => UInt16((ushort)value);

        public BigEndianWriter UInt16(int value) => UInt16((ushort)value);

        public BigEndianWriter UInt32(uint value) => UInt16((ushort)(value >> 16)).UInt16((ushort)value);

        public BigEndianWriter Int32(int value) => UInt32((uint)value);

        public BigEndianWriter Bytes(byte[] bytes)
        {
            _bytes.AddRange(bytes);
            return this;
        }

        public byte[] ToArray() => [.. _bytes];
    }
}
