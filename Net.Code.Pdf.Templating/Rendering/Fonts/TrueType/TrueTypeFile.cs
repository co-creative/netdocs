using System.Buffers.Binary;
using System.Text;

namespace Net.Code.Pdf.Templating.Rendering.Fonts.TrueType;

/// <summary>
/// A parsed TrueType font file (glyph outlines in <c>glyf</c>): the tables layout and embedding need. Required:
/// <c>head</c>, <c>hhea</c>, <c>maxp</c>, <c>hmtx</c>, <c>cmap</c> (a Unicode or Windows Symbol subtable in format 4 or 12),
/// <c>loca</c> and <c>glyf</c>; <c>name</c>, <c>OS/2</c> and <c>post</c> are read when present. Every offset and
/// count is checked against the data: a damaged font throws <see cref="InvalidDataException"/>. Instances are
/// immutable and safe to share between threads.
/// </summary>
internal sealed class TrueTypeFile
{
    /// <summary>OS/2 fsType bits (OpenType spec): usage permissions, then embedding restrictions.</summary>
    public const ushort RestrictedLicenseEmbedding = 0x0002;
    public const ushort PreviewAndPrintEmbedding = 0x0004;
    public const ushort EditableEmbedding = 0x0008;
    public const ushort NoSubsetting = 0x0100;
    public const ushort BitmapEmbeddingOnly = 0x0200;

    private const uint HeadMagic = 0x5F0F3CF5;
    private const ushort ArgsAreWords = 0x0001;
    private const ushort WeHaveAScale = 0x0008;
    private const ushort MoreComponents = 0x0020;
    private const ushort WeHaveAnXAndYScale = 0x0040;
    private const ushort WeHaveATwoByTwo = 0x0080;

    private readonly byte[] _data;
    private readonly Dictionary<string, TableRecord> _tables;
    private readonly TableRecord _hmtx;
    private readonly TableRecord _glyf;
    private readonly uint[] _glyphOffsets;
    private readonly CharacterMap? _cmap;

    private TrueTypeFile(byte[] data, bool requireCharacterMap)
    {
        _data = data;
        var file = new FontData(data, "table directory");

        var version = file.UInt32(0);
        if (version is not (0x00010000 or 0x74727565 or CffVersion))
        {
            throw new InvalidDataException("The data is not an OpenType font (sfnt version 0x00010000, 'true' or 'OTTO').");
        }

        IsCff = version == CffVersion;

        int tableCount = file.UInt16(4);
        file.Slice(12, tableCount * 16L);
        _tables = new Dictionary<string, TableRecord>(StringComparer.Ordinal);
        for (var i = 0; i < tableCount; i++)
        {
            var record = 12 + (i * 16);
            var tag = Encoding.Latin1.GetString(file.Slice(record, 4));
            var offset = file.UInt32(record + 8);
            var length = file.UInt32(record + 12);
            if (offset > (uint)data.Length || length > (uint)data.Length - offset)
            {
                throw new InvalidDataException($"The '{tag}' table lies outside the font file.");
            }

            _tables.TryAdd(tag, new TableRecord((int)offset, (int)length));
        }

        var head = Table("head");
        if (head.Length < 54 || head.UInt32(12) != HeadMagic)
        {
            throw new InvalidDataException("The 'head' table is truncated or has a wrong magic number.");
        }

        UnitsPerEm = head.UInt16(18);
        if (UnitsPerEm is < 16 or > 16384)
        {
            throw new InvalidDataException($"The font has {UnitsPerEm} units per em (16 to 16384 allowed).");
        }

        XMin = head.Int16(36);
        YMin = head.Int16(38);
        XMax = head.Int16(40);
        YMax = head.Int16(42);
        MacStyle = head.UInt16(44);
        IndexToLocFormat = head.Int16(50);
        if (IndexToLocFormat is not (0 or 1))
        {
            throw new InvalidDataException($"The 'head' table has an unknown indexToLocFormat {IndexToLocFormat}.");
        }

        var maxp = Table("maxp");
        NumGlyphs = maxp.UInt16(4);
        if (NumGlyphs == 0)
        {
            throw new InvalidDataException("The font has no glyphs.");
        }

        var hhea = Table("hhea");
        Ascender = hhea.Int16(4);
        Descender = hhea.Int16(6);
        LineGap = hhea.Int16(8);
        NumberOfHMetrics = hhea.UInt16(34);
        if (NumberOfHMetrics == 0 || NumberOfHMetrics > NumGlyphs)
        {
            throw new InvalidDataException(
                $"The 'hhea' table has {NumberOfHMetrics} horizontal metrics for {NumGlyphs} glyphs.");
        }

        _hmtx = Record("hmtx");
        Table("hmtx").Slice(0, NumberOfHMetrics * 4L);

        // CFF outlines are embedded whole, so only TrueType outlines are read.
        if (IsCff)
        {
            IsCidKeyed = ReadIsCidKeyed(Table("CFF "));
            _glyphOffsets = [];
        }
        else
        {
            _glyf = Record("glyf");
            _glyphOffsets = ReadGlyphOffsets(Table("loca"), _glyf.Length);
        }
        if (requireCharacterMap || _tables.ContainsKey("cmap"))
        {
            _cmap = CharacterMap.Read(Table("cmap"), NumGlyphs);
        }

        if (_tables.ContainsKey("name"))
        {
            PostScriptName = ReadPostScriptName(Table("name"));
        }

        if (_tables.ContainsKey("OS/2"))
        {
            var os2 = Table("OS/2");
            var os2Version = os2.UInt16(0);
            WeightClass = os2.UInt16(4);
            FsType = os2.UInt16(8);
            if (os2.Length >= 78)
            {
                TypoAscender = os2.Int16(68);
                TypoDescender = os2.Int16(70);
            }

            if (os2Version >= 2 && os2.Length >= 90)
            {
                CapHeight = os2.Int16(88);
            }
        }

        if (_tables.ContainsKey("post"))
        {
            var post = Table("post");
            ItalicAngle = post.Int32(4) / 65536d;
            IsFixedPitch = post.UInt32(12) != 0;
        }
    }

    public int UnitsPerEm { get; }

    public short XMin { get; }

    public short YMin { get; }

    public short XMax { get; }

    public short YMax { get; }

    public ushort MacStyle { get; }

    public short IndexToLocFormat { get; }

    public int NumGlyphs { get; }

    public int NumberOfHMetrics { get; }

    /// <summary>hhea ascender, in font units.</summary>
    public short Ascender { get; }

    /// <summary>hhea descender (negative), in font units.</summary>
    public short Descender { get; }

    /// <summary>hhea line gap, in font units.</summary>
    public short LineGap { get; }

    public string? PostScriptName { get; }

    /// <summary>OS/2 usWeightClass (400 regular, 700 bold); 0 without an OS/2 table.</summary>
    public ushort WeightClass { get; }

    /// <summary>OS/2 fsType (embedding permissions); 0 without an OS/2 table.</summary>
    public ushort FsType { get; }

    /// <summary>Whether the licence allows embedding a subset (fsType without <see cref="NoSubsetting"/>).</summary>
    public bool AllowsSubsetting => (FsType & NoSubsetting) == 0;

    public short? TypoAscender { get; }

    public short? TypoDescender { get; }

    /// <summary>OS/2 sCapHeight (version 2 and later).</summary>
    public short? CapHeight { get; }

    public double ItalicAngle { get; }

    public bool IsFixedPitch { get; }

    /// <summary>The complete font file.</summary>
    public ReadOnlyMemory<byte> Data => _data;

    /// <summary>
    /// The OS/2 fsType of a font file, read from its table directory without parsing the rest; null when the file
    /// has no readable OS/2 table (embedding is then unrestricted, as for <see cref="FsType"/>).
    /// </summary>
    public static ushort? ReadFsType(ReadOnlySpan<byte> data)
    {
        if (data.Length < 12)
        {
            return null;
        }

        int count = BinaryPrimitives.ReadUInt16BigEndian(data[4..]);
        for (var i = 0; i < count; i++)
        {
            var record = 12 + (i * 16);
            if (record + 16 > data.Length)
            {
                return null;
            }

            if (data.Slice(record, 4).SequenceEqual("OS/2"u8))
            {
                long offset = BinaryPrimitives.ReadUInt32BigEndian(data[(record + 8)..]);
                long length = BinaryPrimitives.ReadUInt32BigEndian(data[(record + 12)..]);
                return length >= 10 && offset + 10 <= data.Length
                    ? BinaryPrimitives.ReadUInt16BigEndian(data[((int)offset + 8)..])
                    : null;
            }
        }

        return null;
    }

    /// <summary>
    /// Parses a font file; throws <see cref="InvalidDataException"/> when it is not a usable TrueType font. Without
    /// <paramref name="requireCharacterMap"/> a font without <c>cmap</c> (such as a subset) is accepted and maps no
    /// code point.
    /// </summary>
    public static TrueTypeFile Parse(byte[] data, bool requireCharacterMap = true)
    {
        ArgumentNullException.ThrowIfNull(data);

        try
        {
            return new TrueTypeFile(data, requireCharacterMap);
        }
        catch (OverflowException ex)
        {
            throw new InvalidDataException("The font has a value out of range.", ex);
        }
    }

    private const uint CffVersion = 0x4F54544F; // 'OTTO'

    /// <summary>Whether the outlines are CFF (an OpenType font with sfnt version 'OTTO'), not TrueType.</summary>
    public bool IsCff { get; }

    /// <summary>Whether the CFF outlines are CID-keyed (the Top DICT has <c>ROS</c>): their glyphs are named by CID.</summary>
    public bool IsCidKeyed { get; }

    // The Top DICT of a CFF table holds the ROS operator (12 30) in a CID-keyed font.
    private static bool ReadIsCidKeyed(FontData cff)
    {
        long position = cff.Byte(2);
        position = SkipIndex(cff, position);
        int count = cff.UInt16(position);
        if (count == 0)
        {
            throw new InvalidDataException("The 'CFF ' table has no Top DICT.");
        }

        int offSize = cff.Byte(position + 2);
        var offsets = position + 3;
        var dataStart = offsets + ((count + 1) * offSize) - 1;
        var start = dataStart + ReadOffset(cff, offsets, offSize);
        var end = dataStart + ReadOffset(cff, offsets + offSize, offSize);
        for (var at = start; at < end;)
        {
            int b = cff.Byte(at);
            if (b == 12)
            {
                if (cff.Byte(at + 1) == 30)
                {
                    return true;
                }

                at += 2;
            }
            else if (b <= 21)
            {
                at++;
            }
            else if (b == 28)
            {
                at += 3;
            }
            else if (b == 29)
            {
                at += 5;
            }
            else if (b == 30)
            {
                at++;
                while (at < end && (cff.Byte(at) & 0x0F) != 0x0F && (cff.Byte(at) & 0xF0) != 0xF0)
                {
                    at++;
                }

                at++;
            }
            else
            {
                at += b <= 246 ? 1 : 2;
            }
        }

        return false;
    }

    private static long SkipIndex(FontData cff, long position)
    {
        int count = cff.UInt16(position);
        if (count == 0)
        {
            return position + 2;
        }

        int offSize = cff.Byte(position + 2);
        var offsets = position + 3;
        return offsets + ((count + 1) * offSize) - 1 + ReadOffset(cff, offsets + (count * offSize), offSize);
    }

    private static long ReadOffset(FontData cff, long position, int offSize)
    {
        if (offSize is < 1 or > 4)
        {
            throw new InvalidDataException($"The 'CFF ' table has an offset size of {offSize}.");
        }

        long value = 0;
        for (var i = 0; i < offSize; i++)
        {
            value = (value << 8) | cff.Byte(position + i);
        }

        return value;
    }

    /// <summary>The glyph for a Unicode code point, or 0 (.notdef) when the font has none.</summary>
    public ushort GetGlyphId(int codePoint) => _cmap?.Lookup(codePoint) ?? 0;

    /// <summary>The advance width of a glyph in font units; glyphs past the last full metric share its width.</summary>
    public ushort GetAdvanceWidth(int glyphId)
    {
        CheckGlyph(glyphId);
        var index = Math.Min(glyphId, NumberOfHMetrics - 1);
        return Table(_hmtx, "hmtx").UInt16(index * 4L);
    }

    /// <summary>The outline data of a glyph (empty for a glyph without contours, such as the space).</summary>
    public ReadOnlySpan<byte> GetGlyph(int glyphId)
    {
        CheckGlyph(glyphId);
        if (IsCff)
        {
            throw new InvalidOperationException("A CFF font has no TrueType outlines.");
        }

        var start = _glyphOffsets[glyphId];
        var end = _glyphOffsets[glyphId + 1];
        return _data.AsSpan(_glyf.Offset + (int)start, (int)(end - start));
    }

    /// <summary>The glyphs a composite glyph is built from (empty for a simple glyph).</summary>
    public IReadOnlyList<ushort> GetComponents(int glyphId)
    {
        var glyph = new FontData(GetGlyph(glyphId), "glyf");
        if (glyph.Length == 0 || glyph.Int16(0) >= 0)
        {
            return [];
        }

        var components = new List<ushort>();
        long offset = 10;
        ushort flags;
        do
        {
            flags = glyph.UInt16(offset);
            var component = glyph.UInt16(offset + 2);
            if (component >= NumGlyphs)
            {
                throw new InvalidDataException($"Composite glyph {glyphId} refers to glyph {component}, which does not exist.");
            }

            components.Add(component);
            offset += 4 + ((flags & ArgsAreWords) != 0 ? 4 : 2);
            if ((flags & WeHaveAScale) != 0)
            {
                offset += 2;
            }
            else if ((flags & WeHaveAnXAndYScale) != 0)
            {
                offset += 4;
            }
            else if ((flags & WeHaveATwoByTwo) != 0)
            {
                offset += 8;
            }
        }
        while ((flags & MoreComponents) != 0);

        return components;
    }

    /// <summary>The raw bytes of a table, or false when the font has no such table.</summary>
    public bool TryGetTable(string tag, out ReadOnlyMemory<byte> table)
    {
        if (_tables.TryGetValue(tag, out var record))
        {
            table = _data.AsMemory(record.Offset, record.Length);
            return true;
        }

        table = default;
        return false;
    }

    private void CheckGlyph(int glyphId)
    {
        if ((uint)glyphId >= (uint)NumGlyphs)
        {
            throw new ArgumentOutOfRangeException(nameof(glyphId), glyphId, $"The font has {NumGlyphs} glyphs.");
        }
    }

    private TableRecord Record(string tag)
    {
        return _tables.TryGetValue(tag, out var record)
            ? record
            : throw new InvalidDataException($"The font has no '{tag}' table.");
    }

    private FontData Table(string tag) => Table(Record(tag), tag);

    private FontData Table(TableRecord record, string tag) => new(_data.AsSpan(record.Offset, record.Length), tag);

    private uint[] ReadGlyphOffsets(FontData loca, int glyfLength)
    {
        var offsets = new uint[NumGlyphs + 1];
        for (var i = 0; i <= NumGlyphs; i++)
        {
            offsets[i] = IndexToLocFormat == 0 ? loca.UInt16(i * 2L) * 2u : loca.UInt32(i * 4L);
            if (offsets[i] > glyfLength || (i > 0 && offsets[i] < offsets[i - 1]))
            {
                throw new InvalidDataException($"The 'loca' table has an invalid offset for glyph {Math.Max(0, i - 1)}.");
            }
        }

        return offsets;
    }

    private static string? ReadPostScriptName(FontData name)
    {
        int count = name.UInt16(2);
        int stringsOffset = name.UInt16(4);
        string? macName = null;
        for (var i = 0; i < count; i++)
        {
            var record = 6 + (i * 12L);
            var platform = name.UInt16(record);
            var encoding = name.UInt16(record + 2);
            var nameId = name.UInt16(record + 6);
            if (nameId != 6)
            {
                continue;
            }

            var bytes = name.Slice(stringsOffset + (long)name.UInt16(record + 10), name.UInt16(record + 8));
            if (platform == 3 && encoding is 0 or 1)
            {
                return Encoding.BigEndianUnicode.GetString(bytes);
            }

            if (platform == 1 && encoding == 0)
            {
                macName ??= Encoding.Latin1.GetString(bytes);
            }
        }

        return macName;
    }

    private readonly record struct TableRecord(int Offset, int Length);

    /// <summary>The chosen Unicode cmap subtable (format 4 or 12), searched per lookup.</summary>
    private sealed class CharacterMap
    {
        private readonly byte[] _subtable;
        private readonly int _format;
        private readonly int _numGlyphs;
        private readonly bool _symbol;

        private CharacterMap(byte[] subtable, int format, int numGlyphs, bool symbol)
        {
            _subtable = subtable;
            _format = format;
            _numGlyphs = numGlyphs;
            _symbol = symbol;
        }

        // Windows full Unicode first, then Windows BMP, then the Unicode platform from the widest encoding down, and
        // last Windows Symbol (symbol fonts such as Wingdings, whose codes are U+F020-U+F0FF).
        private static readonly (ushort Platform, ushort Encoding)[] Preference =
            [(3, 10), (3, 1), (0, 6), (0, 4), (0, 3), (0, 2), (0, 1), (0, 0), (3, 0)];

        private static readonly (ushort Platform, ushort Encoding) WindowsSymbol = (3, 0);

        public static CharacterMap Read(FontData cmap, int numGlyphs)
        {
            int count = cmap.UInt16(2);
            var best = int.MaxValue;
            CharacterMap? chosen = null;
            for (var i = 0; i < count; i++)
            {
                var record = 4 + (i * 8L);
                var key = (cmap.UInt16(record), cmap.UInt16(record + 2));
                var rank = Array.IndexOf(Preference, key);
                if (rank < 0 || rank >= best)
                {
                    continue;
                }

                var offset = cmap.UInt32(record + 4);
                int format = cmap.UInt16(offset);
                if (format is not (4 or 12))
                {
                    continue;
                }

                // Format 4 lengths are 16-bit and often wrong in large fonts: the rest of the table bounds the lookups.
                var available = cmap.Length - offset;
                var length = format == 4 ? available : Math.Min(cmap.UInt32(offset + 4), available);
                var subtable = cmap.Slice(offset, length).ToArray();
                Validate(new FontData(subtable, "cmap"), format);
                chosen = new CharacterMap(subtable, format, numGlyphs, key == WindowsSymbol);
                best = rank;
            }

            return chosen ?? throw new InvalidDataException("The font has no Unicode or symbol 'cmap' subtable in format 4 or 12.");
        }

        /// <summary>
        /// The glyph of a code point, 0 when there is none. A symbol cmap maps U+F020-U+F0FF; as other readers do,
        /// U+0020-U+00FF then find the glyph of U+F000 plus the code when the cmap doesn't map them itself.
        /// </summary>
        public ushort Lookup(int codePoint)
        {
            var glyph = LookupCode(codePoint);
            return glyph == 0 && _symbol && codePoint is >= 0x20 and <= 0xFF ? LookupCode(0xF000 + codePoint) : glyph;
        }

        private ushort LookupCode(int codePoint)
        {
            if (codePoint < 0)
            {
                return 0;
            }

            var data = new FontData(_subtable, "cmap");
            var glyph = _format == 4 ? LookupFormat4(data, codePoint) : LookupFormat12(data, codePoint);
            return glyph < _numGlyphs ? (ushort)glyph : (ushort)0;
        }

        private static void Validate(FontData data, int format)
        {
            if (format == 4)
            {
                int segCountX2 = data.UInt16(6);
                if (segCountX2 == 0 || segCountX2 % 2 != 0)
                {
                    throw new InvalidDataException("The 'cmap' format 4 subtable has an invalid segment count.");
                }

                // endCode, reservedPad, startCode, idDelta and idRangeOffset arrays.
                data.Slice(14, (segCountX2 * 4L) + 2);
                return;
            }

            var groups = data.UInt32(12);
            data.Slice(16, groups * 12L);
            long previousEnd = -1;
            for (long i = 0; i < groups; i++)
            {
                var start = data.UInt32(16 + (i * 12));
                var end = data.UInt32(20 + (i * 12));
                if (start > end || start <= previousEnd || end > 0x10FFFF)
                {
                    throw new InvalidDataException("The 'cmap' format 12 subtable has unsorted or overlapping groups.");
                }

                previousEnd = end;
            }
        }

        private static int LookupFormat4(FontData data, int codePoint)
        {
            if (codePoint > 0xFFFF)
            {
                return 0;
            }

            var segCount = data.UInt16(6) / 2;
            const int endCodes = 14;
            var startCodes = endCodes + (segCount * 2) + 2;
            var idDeltas = startCodes + (segCount * 2);
            var idRangeOffsets = idDeltas + (segCount * 2);

            // The first segment whose end code is at or above the code point (end codes are sorted).
            int low = 0, high = segCount - 1, segment = -1;
            while (low <= high)
            {
                var middle = (low + high) / 2;
                if (data.UInt16(endCodes + (middle * 2L)) >= codePoint)
                {
                    segment = middle;
                    high = middle - 1;
                }
                else
                {
                    low = middle + 1;
                }
            }

            if (segment < 0)
            {
                return 0;
            }

            var startCode = data.UInt16(startCodes + (segment * 2L));
            if (startCode > codePoint)
            {
                return 0;
            }

            var idDelta = data.Int16(idDeltas + (segment * 2L));
            var rangeOffsetPosition = idRangeOffsets + (segment * 2L);
            var idRangeOffset = data.UInt16(rangeOffsetPosition);
            if (idRangeOffset == 0)
            {
                return (codePoint + idDelta) & 0xFFFF;
            }

            var glyphPosition = rangeOffsetPosition + idRangeOffset + (2L * (codePoint - startCode));
            if (glyphPosition + 2 > data.Length)
            {
                return 0;
            }

            var glyph = data.UInt16(glyphPosition);
            return glyph == 0 ? 0 : (glyph + idDelta) & 0xFFFF;
        }

        private static int LookupFormat12(FontData data, int codePoint)
        {
            var groups = (long)data.UInt32(12);
            long low = 0, high = groups - 1;
            while (low <= high)
            {
                var middle = (low + high) / 2;
                var record = 16 + (middle * 12);
                var start = data.UInt32(record);
                var end = data.UInt32(record + 4);
                if (codePoint < start)
                {
                    high = middle - 1;
                }
                else if (codePoint > end)
                {
                    low = middle + 1;
                }
                else
                {
                    var glyph = data.UInt32(record + 8) + (uint)(codePoint - start);
                    return glyph > int.MaxValue ? 0 : (int)glyph;
                }
            }

            return 0;
        }
    }
}
