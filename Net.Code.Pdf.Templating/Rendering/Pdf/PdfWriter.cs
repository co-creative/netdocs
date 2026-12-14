using System.Buffers;
using System.Globalization;
using System.IO.Compression;
using System.Security.Cryptography;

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
    private readonly IncrementalHash _hash = IncrementalHash.CreateHash(HashAlgorithmName.MD5);
    private readonly List<long> _offsets = [];
    private readonly ArrayBufferWriter<byte> _buffer = new();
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
        _buffer.Clear();
        Ascii(_buffer, $"{PdfNumber.Format(reference.Number)} 0 obj\n");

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
        _buffer.Clear();
        Ascii(_buffer, $"xref\n0 {_offsets.Count + 1}\n0000000000 65535 f \n");
        foreach (var offset in _offsets)
        {
            Ascii(_buffer, $"{offset.ToString("D10", CultureInfo.InvariantCulture)} 00000 n \n");
        }

        Emit(_buffer.WrittenSpan);

        var id = new PdfHexString(_hash.GetHashAndReset());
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

        _buffer.Clear();
        Ascii(_buffer, "trailer\n");
        trailer.WriteTo(_buffer);
        Ascii(_buffer, $"\nstartxref\n{PdfNumber.Format(xrefOffset)}\n%%EOF\n");
        Emit(_buffer.WrittenSpan);
        _finished = true;
    }

    /// <summary>Deflates <paramref name="data"/> the way the writer compresses streams.</summary>
    public static byte[] Deflate(ReadOnlySpan<byte> data)
    {
        using var compressed = new MemoryStream();
        using (var zlib = new ZLibStream(compressed, CompressionLevel.Optimal, leaveOpen: true))
        {
            zlib.Write(data);
        }

        return compressed.ToArray();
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
        if (stream.Compress)
        {
            data = Deflate(stream.Data.Span);
            dictionary["Filter"] = PdfFilterWithFlate(dictionary["Filter"]);
        }

        dictionary["Length"] = data.Length;
        dictionary.WriteTo(_buffer);
        Ascii(_buffer, "\nstream\n");
        _buffer.Write(data.Span);
        Ascii(_buffer, "\nendstream\nendobj\n");
        Emit(_buffer.WrittenSpan);
    }

    // A stream that already has a filter (none of ours today) gets Flate applied on top of it.
    private static PdfObject PdfFilterWithFlate(PdfObject? existing)
    {
        var flate = PdfName.Of("FlateDecode");
        return existing switch
        {
            null => flate,
            PdfArray array => new PdfArray([flate, .. array]),
            _ => PdfArray.Of(flate, existing)
        };
    }

    private void Emit(ReadOnlySpan<byte> bytes)
    {
        _output.Write(bytes);
        _hash.AppendData(bytes);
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
