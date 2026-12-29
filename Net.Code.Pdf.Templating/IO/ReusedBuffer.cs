using System.Buffers;

namespace Net.Code.Pdf.Templating.IO;

/// <summary>
/// A growing buffer whose array comes from the shared pool and goes back with <see cref="Dispose(bool)"/>, for data that lives
/// only during a render: the pages, the font subsets, the compressed streams and the PDF before it is returned. Arrays of
/// more than <see cref="MaximumReused"/> bytes are left to the garbage collector, so one large document doesn't hold memory
/// for good. A buffer that is never disposed costs nothing but its reuse. What it gives out is valid until the next write,
/// <see cref="Reset"/> or dispose, and a span from <see cref="GetSpan"/> isn't empty: it holds bytes of an earlier use.
/// </summary>
internal sealed class ReusedBuffer : Stream, IBufferWriter<byte>
{
    public const int MaximumReused = 1024 * 1024;

    private const int MinimumSize = 256;

    private byte[] _bytes = [];
    private int _length;

    public ReadOnlySpan<byte> WrittenSpan => _bytes.AsSpan(0, _length);

    public ReadOnlyMemory<byte> WrittenMemory => _bytes.AsMemory(0, _length);

    public override bool CanRead => false;

    public override bool CanSeek => false;

    public override bool CanWrite => true;

    public override long Length => _length;

    public override long Position
    {
        get => _length;
        set => throw new NotSupportedException();
    }

    /// <summary>Starts again at the beginning, in the same array.</summary>
    public void Reset() => _length = 0;

    public void Advance(int count)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(count, _bytes.Length - _length);
        _length += count;
    }

    public Memory<byte> GetMemory(int sizeHint = 0)
    {
        Reserve(sizeHint);
        return _bytes.AsMemory(_length);
    }

    public Span<byte> GetSpan(int sizeHint = 0)
    {
        Reserve(sizeHint);
        return _bytes.AsSpan(_length);
    }

    public override void Write(ReadOnlySpan<byte> buffer)
    {
        Reserve(buffer.Length);
        buffer.CopyTo(_bytes.AsSpan(_length));
        _length += buffer.Length;
    }

    public override void Write(byte[] buffer, int offset, int count) => Write(buffer.AsSpan(offset, count));

    public override void Flush()
    {
    }

    public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

    public override void SetLength(long value) => throw new NotSupportedException();

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            var bytes = _bytes;
            _bytes = [];
            _length = 0;
            Return(bytes);
        }

        base.Dispose(disposing);
    }

    private void Reserve(int size)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(size);
        var needed = (long)_length + Math.Max(size, 1);
        if (needed <= _bytes.Length)
        {
            return;
        }

        if (needed > Array.MaxLength)
        {
            throw new OutOfMemoryException($"The document needs a buffer of {needed} bytes, and {Array.MaxLength} is the most there can be.");
        }

        var capacity = (int)Math.Min(Math.Max(needed, Math.Max(2L * _bytes.Length, MinimumSize)), Array.MaxLength);
        var bytes = capacity <= MaximumReused ? ArrayPool<byte>.Shared.Rent(capacity) : GC.AllocateUninitializedArray<byte>(capacity);
        WrittenSpan.CopyTo(bytes);
        Return(_bytes);
        _bytes = bytes;
    }

    private static void Return(byte[] bytes)
    {
        if (bytes.Length is > 0 and <= MaximumReused)
        {
            ArrayPool<byte>.Shared.Return(bytes);
        }
    }
}
