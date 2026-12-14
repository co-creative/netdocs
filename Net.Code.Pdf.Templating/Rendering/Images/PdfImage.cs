using System.Security.Cryptography;
using Net.Code.Pdf.Templating.Rendering.Pdf;

namespace Net.Code.Pdf.Templating.Rendering.Images;

/// <summary>
/// A PNG or JPEG image prepared as a PDF image XObject (ISO 32000-1, 8.9.5): the sample data, already filtered or to
/// be deflated by the writer, its colour space, and an optional 8-bit soft mask (<c>/SMask</c>) for transparency.
/// <see cref="ContentHash"/> identifies the source bytes, so a painter embeds the same image once however often it
/// is used. Built by <see cref="JpegImage"/> and <see cref="PngImage"/>.
/// </summary>
internal sealed class PdfImage : IPaintedXObject
{
    private readonly PdfObject _colorSpace;
    private readonly ReadOnlyMemory<byte> _data;
    private readonly PdfName? _filter;
    private readonly PdfDictionary? _decodeParameters;
    private readonly PdfArray? _decode;
    private readonly byte[]? _softMask;

    public PdfImage(
        string contentHash,
        int width,
        int height,
        PdfObject colorSpace,
        ReadOnlyMemory<byte> data,
        PdfName? filter = null,
        PdfDictionary? decodeParameters = null,
        PdfArray? decode = null,
        byte[]? softMask = null)
    {
        ContentHash = contentHash ?? throw new ArgumentNullException(nameof(contentHash));
        Width = width;
        Height = height;
        _colorSpace = colorSpace ?? throw new ArgumentNullException(nameof(colorSpace));
        _data = data;
        _filter = filter;
        _decodeParameters = decodeParameters;
        _decode = decode;
        _softMask = softMask;
    }

    /// <summary>The SHA-256 of the source file, in hex.</summary>
    public string ContentHash { get; }

    public int Width { get; }

    public int Height { get; }

    /// <summary>An image XObject fills the unit square.</summary>
    public double BoxWidth => 1;

    public double BoxHeight => 1;

    /// <summary>Whether the image has a soft mask (any pixel not fully opaque).</summary>
    public bool HasSoftMask => _softMask is not null;

    /// <summary>The hex SHA-256 of <paramref name="bytes"/>, for <see cref="ContentHash"/>.</summary>
    public static string HashOf(ReadOnlySpan<byte> bytes) => Convert.ToHexString(SHA256.HashData(bytes));

    /// <summary>Writes the soft mask (if any) and the image; returns the image's reference.</summary>
    public PdfReference Write(PdfWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);

        PdfReference? softMask = null;
        if (_softMask is not null)
        {
            softMask = writer.Add(new PdfStream(Dictionary(PdfName.Of("DeviceGray")), _softMask));
        }

        var dictionary = Dictionary(_colorSpace);
        if (_decode is not null)
        {
            dictionary["Decode"] = _decode;
        }

        if (softMask is not null)
        {
            dictionary["SMask"] = softMask;
        }

        // Data that already has a filter (DCT, or PNG's own deflated scanlines) is written as is; raw samples are
        // deflated by the writer.
        if (_filter is null)
        {
            return writer.Add(new PdfStream(dictionary, _data));
        }

        dictionary["Filter"] = _filter;
        if (_decodeParameters is not null)
        {
            dictionary["DecodeParms"] = _decodeParameters;
        }

        return writer.Add(new PdfStream(dictionary, _data, compress: false));
    }

    private PdfDictionary Dictionary(PdfObject colorSpace)
    {
        return new PdfDictionary
        {
            ["Type"] = PdfName.Of("XObject"),
            ["Subtype"] = PdfName.Of("Image"),
            ["Width"] = Width,
            ["Height"] = Height,
            ["ColorSpace"] = colorSpace,
            ["BitsPerComponent"] = 8,
        };
    }
}
