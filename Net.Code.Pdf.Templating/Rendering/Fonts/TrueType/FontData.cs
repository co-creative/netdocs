using System.Buffers.Binary;

namespace Net.Code.Pdf.Templating.Rendering.Fonts.TrueType;

/// <summary>
/// Bounds-checked big-endian reads from font data. Every read that would leave the data throws
/// <see cref="InvalidDataException"/>, so a damaged or hostile font fails with a message instead of an index
/// exception or an overflow.
/// </summary>
internal readonly ref struct FontData(ReadOnlySpan<byte> bytes, string table)
{
    private readonly ReadOnlySpan<byte> _bytes = bytes;

    public int Length => _bytes.Length;

    public ReadOnlySpan<byte> Bytes => _bytes;

    public byte Byte(long offset) => Slice(offset, 1)[0];

    public ushort UInt16(long offset) => BinaryPrimitives.ReadUInt16BigEndian(Slice(offset, 2));

    public short Int16(long offset) => BinaryPrimitives.ReadInt16BigEndian(Slice(offset, 2));

    public uint UInt32(long offset) => BinaryPrimitives.ReadUInt32BigEndian(Slice(offset, 4));

    public int Int32(long offset) => BinaryPrimitives.ReadInt32BigEndian(Slice(offset, 4));

    public ReadOnlySpan<byte> Slice(long offset, long length)
    {
        if (offset < 0 || length < 0 || offset > _bytes.Length || length > _bytes.Length - offset)
        {
            throw new InvalidDataException($"The '{table}' table is truncated or has an offset outside the table.");
        }

        return _bytes.Slice((int)offset, (int)length);
    }

    public FontData Sub(long offset, long length, string name) => new(Slice(offset, length), name);
}
