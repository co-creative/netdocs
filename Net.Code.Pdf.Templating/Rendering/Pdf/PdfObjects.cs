using System.Buffers;
using System.Collections;
using System.Text;

namespace Net.Code.Pdf.Templating.Rendering.Pdf;

/// <summary>
/// A direct PDF object (ISO 32000-1, 7.3). Objects serialize themselves; numbers use the invariant culture through
/// <see cref="PdfNumber"/>. Integers, reals, booleans and strings convert implicitly so dictionaries read naturally.
/// </summary>
internal abstract class PdfObject
{
    public abstract void WriteTo(IBufferWriter<byte> output);

    public static implicit operator PdfObject(int value) => new PdfInteger(value);

    public static implicit operator PdfObject(long value) => new PdfInteger(value);

    public static implicit operator PdfObject(double value) => new PdfReal(value);

    public static implicit operator PdfObject(bool value) => value ? PdfBoolean.True : PdfBoolean.False;

    /// <summary>The serialized bytes, for tests and diagnostics.</summary>
    public byte[] ToBytes()
    {
        var buffer = new ArrayBufferWriter<byte>();
        WriteTo(buffer);
        return buffer.WrittenSpan.ToArray();
    }

    public override string ToString() => Encoding.Latin1.GetString(ToBytes());

    protected static void WriteAscii(IBufferWriter<byte> output, string text)
    {
        var span = output.GetSpan(text.Length);
        for (var i = 0; i < text.Length; i++)
        {
            span[i] = (byte)text[i];
        }

        output.Advance(text.Length);
    }

    protected static void WriteByte(IBufferWriter<byte> output, byte value)
    {
        output.GetSpan(1)[0] = value;
        output.Advance(1);
    }
}

internal sealed class PdfNull : PdfObject
{
    public static PdfNull Instance { get; } = new();

    private PdfNull()
    {
    }

    public override void WriteTo(IBufferWriter<byte> output) => WriteAscii(output, "null");
}

internal sealed class PdfBoolean : PdfObject
{
    public static PdfBoolean True { get; } = new(true);

    public static PdfBoolean False { get; } = new(false);

    private PdfBoolean(bool value) => Value = value;

    public bool Value { get; }

    public override void WriteTo(IBufferWriter<byte> output) => WriteAscii(output, Value ? "true" : "false");
}

internal sealed class PdfInteger(long value) : PdfObject
{
    public long Value { get; } = value;

    public override void WriteTo(IBufferWriter<byte> output) => PdfNumber.Write(output, Value);
}

/// <summary>A real number, written with at most <see cref="PdfNumber.MaxDecimals"/> decimals and no exponent.</summary>
internal sealed class PdfReal(double value) : PdfObject
{
    public double Value { get; } = value;

    public override void WriteTo(IBufferWriter<byte> output) => PdfNumber.Write(output, Value);
}

/// <summary>
/// A name. The value is the name's text without the slash; it is written as UTF-8 with every byte outside
/// 0x21–0x7E, every delimiter and <c>#</c> escaped as <c>#xx</c>.
/// </summary>
internal sealed class PdfName : PdfObject, IEquatable<PdfName>
{
    public PdfName(string value)
    {
        ArgumentException.ThrowIfNullOrEmpty(value);
        Value = value;
    }

    public string Value { get; }

    public static PdfName Of(string value) => new(value);

    public override void WriteTo(IBufferWriter<byte> output) => Write(output, Value);

    /// <summary>Writes the name <paramref name="value"/>, as <see cref="WriteTo"/> does.</summary>
    public static void Write(IBufferWriter<byte> output, string value)
    {
        WriteByte(output, (byte)'/');
        if (!NeedsEscape(value))
        {
            WriteAscii(output, value);
            return;
        }

        foreach (var b in Encoding.UTF8.GetBytes(value))
        {
            if (NeedsEscape(b))
            {
                WriteByte(output, (byte)'#');
                WriteByte(output, PdfSyntax.HexDigit(b >> 4));
                WriteByte(output, PdfSyntax.HexDigit(b & 0xF));
            }
            else
            {
                WriteByte(output, b);
            }
        }
    }

    private static bool NeedsEscape(string value)
    {
        foreach (var c in value)
        {
            if (c > 0x7E || NeedsEscape((byte)c))
            {
                return true;
            }
        }

        return false;
    }

    private static bool NeedsEscape(byte value) => value is < 0x21 or > 0x7E or (byte)'#' || PdfSyntax.IsDelimiter(value);

    public bool Equals(PdfName? other) => other is not null && string.Equals(Value, other.Value, StringComparison.Ordinal);

    public override bool Equals(object? obj) => Equals(obj as PdfName);

    public override int GetHashCode() => StringComparer.Ordinal.GetHashCode(Value);
}

/// <summary>A literal string <c>(…)</c> of raw bytes; <c>\</c>, parentheses and line-end bytes are escaped.</summary>
internal sealed class PdfString : PdfObject
{
    private readonly byte[] _bytes;

    public PdfString(ReadOnlySpan<byte> bytes) => _bytes = bytes.ToArray();

    /// <summary>The longest string PDF/A allows, in bytes (ISO 32000-1, Annex C.2).</summary>
    public const int MaxLength = 32767;

    public ReadOnlySpan<byte> Bytes => _bytes;

    /// <summary>
    /// A text string (7.9.2.2): printable ASCII as is, anything else as UTF-16BE with a byte order mark.
    /// </summary>
    public static PdfString FromText(string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        if (!IsPrintableAscii(text))
        {
            var utf16 = Encoding.BigEndianUnicode.GetBytes(text);
            var bytes = new byte[utf16.Length + 2];
            bytes[0] = 0xFE;
            bytes[1] = 0xFF;
            utf16.CopyTo(bytes, 2);
            return new PdfString(bytes);
        }

        return new PdfString(Encoding.ASCII.GetBytes(text));
    }

    /// <summary>
    /// The longest prefix of <paramref name="text"/> whose <see cref="FromText"/> encoding has at most
    /// <see cref="MaxLength"/> bytes: <see cref="MaxLength"/> characters of printable ASCII, otherwise as many UTF-16
    /// code units as fit after the byte order mark, never splitting a surrogate pair.
    /// </summary>
    public static string TruncateText(string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        var length = IsPrintableAscii(text) ? MaxLength : (MaxLength - 2) / 2;
        if (text.Length <= length)
        {
            return text;
        }

        if (char.IsHighSurrogate(text[length - 1]))
        {
            length--;
        }

        return text[..length];
    }

    private static bool IsPrintableAscii(string text)
    {
        foreach (var character in text)
        {
            if (character is < ' ' or > '~')
            {
                return false;
            }
        }

        return true;
    }

    public override void WriteTo(IBufferWriter<byte> output) => PdfSyntax.WriteLiteralString(output, _bytes);
}

/// <summary>A hexadecimal string <c>&lt;…&gt;</c>, upper-case digits.</summary>
internal sealed class PdfHexString : PdfObject
{
    private readonly byte[] _bytes;

    public PdfHexString(ReadOnlySpan<byte> bytes) => _bytes = bytes.ToArray();

    public ReadOnlySpan<byte> Bytes => _bytes;

    public override void WriteTo(IBufferWriter<byte> output) => PdfSyntax.WriteHexString(output, _bytes);
}

internal sealed class PdfArray : PdfObject, IEnumerable<PdfObject>
{
    private readonly List<PdfObject> _items = [];

    public PdfArray()
    {
    }

    public PdfArray(IEnumerable<PdfObject> items) => _items.AddRange(items);

    public int Count => _items.Count;

    public PdfObject this[int index] => _items[index];

    public void Add(PdfObject item)
    {
        ArgumentNullException.ThrowIfNull(item);
        _items.Add(item);
    }

    public static PdfArray Of(params ReadOnlySpan<PdfObject> items)
    {
        var array = new PdfArray();
        foreach (var item in items)
        {
            array.Add(item);
        }

        return array;
    }

    public override void WriteTo(IBufferWriter<byte> output)
    {
        WriteByte(output, (byte)'[');
        for (var i = 0; i < _items.Count; i++)
        {
            if (i != 0)
            {
                WriteByte(output, (byte)' ');
            }

            _items[i].WriteTo(output);
        }

        WriteByte(output, (byte)']');
    }

    public IEnumerator<PdfObject> GetEnumerator() => _items.GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}

/// <summary>A dictionary; keys are written in insertion order (setting an existing key keeps its position).</summary>
internal sealed class PdfDictionary : PdfObject, IEnumerable<KeyValuePair<string, PdfObject>>
{
    private readonly List<KeyValuePair<string, PdfObject>> _entries = [];

    public int Count => _entries.Count;

    public PdfObject? this[string key]
    {
        get => TryGetValue(key, out var value) ? value : null;
        set
        {
            if (value is null)
            {
                Remove(key);
            }
            else
            {
                Set(key, value);
            }
        }
    }

    public void Add(string key, PdfObject value) => Set(key, value);

    public PdfDictionary Set(string key, PdfObject value)
    {
        ArgumentException.ThrowIfNullOrEmpty(key);
        ArgumentNullException.ThrowIfNull(value);

        var index = IndexOf(key);
        if (index >= 0)
        {
            _entries[index] = new(key, value);
        }
        else
        {
            _entries.Add(new(key, value));
        }

        return this;
    }

    public bool Remove(string key)
    {
        var index = IndexOf(key);
        if (index < 0)
        {
            return false;
        }

        _entries.RemoveAt(index);
        return true;
    }

    public bool ContainsKey(string key) => IndexOf(key) >= 0;

    public bool TryGetValue(string key, out PdfObject value)
    {
        var index = IndexOf(key);
        value = index >= 0 ? _entries[index].Value : null!;
        return index >= 0;
    }

    public override void WriteTo(IBufferWriter<byte> output)
    {
        WriteAscii(output, "<<");
        foreach (var (key, value) in _entries)
        {
            PdfName.Write(output, key);
            WriteByte(output, (byte)' ');
            value.WriteTo(output);
        }

        WriteAscii(output, ">>");
    }

    public IEnumerator<KeyValuePair<string, PdfObject>> GetEnumerator() => _entries.GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    private int IndexOf(string key)
    {
        for (var i = 0; i < _entries.Count; i++)
        {
            if (string.Equals(_entries[i].Key, key, StringComparison.Ordinal))
            {
                return i;
            }
        }

        return -1;
    }
}

/// <summary>An indirect reference <c>n 0 R</c> to an object allocated by <see cref="PdfWriter"/>.</summary>
internal sealed class PdfReference : PdfObject, IEquatable<PdfReference>
{
    internal PdfReference(int number) => Number = number;

    public int Number { get; }

    public override void WriteTo(IBufferWriter<byte> output)
    {
        PdfNumber.Write(output, Number);
        WriteAscii(output, " 0 R");
    }

    public bool Equals(PdfReference? other) => other is not null && other.Number == Number;

    public override bool Equals(object? obj) => Equals(obj as PdfReference);

    public override int GetHashCode() => Number;
}

/// <summary>
/// A stream: a dictionary and its data. With <paramref name="compress"/> the writer deflates the data and adds
/// <c>/Filter /FlateDecode</c>; otherwise the data is written as given (already encoded data sets its own
/// <c>/Filter</c>, and must not be compressed again). The writer always sets <c>/Length</c>. Streams are only
/// written as indirect objects.
/// </summary>
internal sealed class PdfStream(PdfDictionary dictionary, ReadOnlyMemory<byte> data, bool compress = true) : PdfObject
{
    public PdfDictionary Dictionary { get; } = Checked(dictionary, compress);

    public ReadOnlyMemory<byte> Data { get; } = data;

    public bool Compress { get; } = compress;

    public override void WriteTo(IBufferWriter<byte> output)
    {
        throw new InvalidOperationException("A stream can only be written as an indirect object.");
    }

    private static PdfDictionary Checked(PdfDictionary dictionary, bool compress)
    {
        ArgumentNullException.ThrowIfNull(dictionary);
        if (compress && (dictionary.ContainsKey("Filter") || dictionary.ContainsKey("DecodeParms")))
        {
            throw new ArgumentException(
                "A stream with its own /Filter or /DecodeParms is already encoded; write it with compress: false.",
                nameof(dictionary));
        }

        return dictionary;
    }
}
