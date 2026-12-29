using System.Buffers;
using System.Globalization;
using System.IO.Compression;
using Net.Code.Pdf.Templating.IO;

namespace Net.Code.Pdf.Templating.Rendering.Pdf;

/// <summary>
/// Writes a PDF file in one pass: a PDF 1.7 header, indirect objects, a classic cross-reference table and a trailer.
/// Object numbers are handed out by <see cref="Allocate"/> in call order (1, 2, 3, …), so a caller that allocates and
/// writes in a fixed order gets the same bytes every time. Each allocated object is written exactly once, in any
/// order (a page tree can be allocated before its pages and written after them). Both <c>/ID</c> entries are the MD5
/// of every byte written before the trailer, so the identifier follows from the content. The output stream is never
/// closed. Streams are deflated with <see cref="ZLibStream"/> at <see cref="CompressionLevel.Optimal"/>.
/// </summary>
internal sealed class PdfWriter
{
    // The comment after the version holds bytes above 127, marking the file as binary (7.5.2).
    private static readonly byte[] Header = [.. "%PDF-1.7\n%"u8, 0xE2, 0xE3, 0xCF, 0xD3, (byte)'\n'];

    private readonly Stream _output;
    private readonly Md5 _hash = new();
    private readonly List<long> _offsets = [];

    // Given back by Finish; a document that fails leaves them to the garbage collector.
    private readonly ReusedBuffer _buffer = new();
    private readonly ReusedBuffer _compressed = new();
    private long _position;
    private bool _finished;

    public PdfWriter(Stream output)
    {
        ArgumentNullException.ThrowIfNull(output);
        if (!output.CanWrite)
        {
            throw new ArgumentException("The output stream is not writable.", nameof(output));
        }

        _output = output;
        Emit(Header);
    }

    /// <summary>The number of bytes written so far.</summary>
    public long Position => _position;

    /// <summary>Reserves the next object number; the object must be written later with <see cref="Write"/>.</summary>
    public PdfReference Allocate()
    {
        ThrowIfFinished();
        _offsets.Add(-1);
        return new PdfReference(_offsets.Count);
    }

    /// <summary>Allocates an object number and writes <paramref name="value"/> under it.</summary>
    public PdfReference Add(PdfObject value)
    {
        var reference = Allocate();
        Write(reference, value);
        return reference;
    }

    /// <summary>Writes the object for an allocated reference.</summary>
    public void Write(PdfReference reference, PdfObject value)
    {
        ArgumentNullException.ThrowIfNull(reference);
        ArgumentNullException.ThrowIfNull(value);
        ThrowIfFinished();

        if (reference.Number < 1 || reference.Number > _offsets.Count)
        {
            throw new ArgumentException($"Object {reference.Number} was not allocated by this writer.", nameof(reference));
        }

        if (_offsets[reference.Number - 1] >= 0)
        {
            throw new InvalidOperationException($"Object {reference.Number} has already been written.");
        }

        if (value is PdfReference)
        {
            throw new ArgumentException("An indirect object cannot be a reference.", nameof(value));
        }

        // Serialized completely before anything is emitted: an object that fails to serialize is not marked written.
        var offset = _position;
        _buffer.Reset();
        PdfNumber.Write(_buffer, reference.Number);
        Ascii(_buffer, " 0 obj\n");

        if (value is PdfStream stream)
        {
            WriteStream(stream);
        }
        else
        {
            value.WriteTo(_buffer);
            Ascii(_buffer, "\nendobj\n");
            Emit(_buffer.WrittenSpan);
        }

        _offsets[reference.Number - 1] = offset;
    }

    /// <summary>
    /// Writes the cross-reference table and the trailer. Every allocated object must have been written.
    /// </summary>
    public void Finish(PdfReference root, PdfReference? info = null)
    {
        ArgumentNullException.ThrowIfNull(root);
        ThrowIfFinished();

        var missing = _offsets.FindIndex(offset => offset < 0);
        if (missing >= 0)
        {
            throw new InvalidOperationException($"Object {missing + 1} was allocated but never written.");
        }

        var xrefOffset = _position;
        _buffer.Reset();
        Ascii(_buffer, $"xref\n0 {_offsets.Count + 1}\n0000000000 65535 f \n");
        foreach (var offset in _offsets)
        {
            offset.TryFormat(_buffer.GetSpan(20), out var length, "D10", CultureInfo.InvariantCulture);
            _buffer.Advance(length);
            _buffer.Write(" 00000 n \n"u8);
        }

        Emit(_buffer.WrittenSpan);

        var id = new PdfHexString(_hash.GetHash());
        var trailer = new PdfDictionary
        {
            ["Size"] = _offsets.Count + 1,
            ["Root"] = root,
        };
        if (info is not null)
        {
            trailer["Info"] = info;
        }

        trailer["ID"] = PdfArray.Of(id, id);

        _buffer.Reset();
        Ascii(_buffer, "trailer\n");
        trailer.WriteTo(_buffer);
        Ascii(_buffer, $"\nstartxref\n{PdfNumber.Format(xrefOffset)}\n%%EOF\n");
        Emit(_buffer.WrittenSpan);
        _buffer.Dispose();
        _compressed.Dispose();
        _finished = true;
    }

    /// <summary>Deflates <paramref name="data"/> into <paramref name="output"/> the way the writer compresses streams.</summary>
    public static void Deflate(ReadOnlySpan<byte> data, Stream output)
    {
        using var zlib = new ZLibStream(output, CompressionLevel.Optimal, leaveOpen: true);
        zlib.Write(data);
    }

    private void WriteStream(PdfStream stream)
    {
        var dictionary = new PdfDictionary();
        foreach (var (key, value) in stream.Dictionary)
        {
            if (key is not "Length")
            {
                dictionary[key] = value;
            }
        }

        ReadOnlyMemory<byte> data = stream.Data;
        // An empty stream (a blank page) stays as it is: .NET 10 deflates nothing to nothing, which isn't Flate data.
        if (stream.Compress && !data.IsEmpty)
        {
            _compressed.Reset();
            Deflate(data.Span, _compressed);
            data = _compressed.WrittenMemory;
            dictionary["Filter"] = PdfName.Of("FlateDecode");
        }

        dictionary["Length"] = data.Length;
        dictionary.WriteTo(_buffer);
        Ascii(_buffer, "\nstream\n");
        Emit(_buffer.WrittenSpan);
        Emit(data.Span);
        Emit("\nendstream\nendobj\n"u8);
    }

    private void Emit(ReadOnlySpan<byte> bytes)
    {
        _output.Write(bytes);
        _hash.Append(bytes);
        _position += bytes.Length;
    }

    private static void Ascii(IBufferWriter<byte> output, string text)
    {
        var span = output.GetSpan(text.Length);
        for (var i = 0; i < text.Length; i++)
        {
            span[i] = (byte)text[i];
        }

        output.Advance(text.Length);
    }

    private void ThrowIfFinished()
    {
        if (_finished)
        {
            throw new InvalidOperationException("The PDF has already been finished.");
        }
    }
}
