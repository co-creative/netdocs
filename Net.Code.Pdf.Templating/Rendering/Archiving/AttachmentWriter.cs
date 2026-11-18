using System.Globalization;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using Net.Code.Pdf.Templating.Abstractions;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Core;
using UglyToad.PdfPig.Tokens;
using UglyToad.PdfPig.Writer;

namespace Net.Code.Pdf.Templating.Rendering.Archiving;

/// <summary>
/// Embeds files in a PDF written by PdfPig, which has no API for embedded files or associated files. Appends one
/// incremental update with, per attachment, an embedded file stream (Flate-compressed, MIME type as
/// <c>/Subtype</c>, <c>/Params</c> with size, modification date and MD5 checksum) and a file specification
/// (<c>/F</c>, <c>/UF</c>, <c>/Desc</c>, <c>/AFRelationship</c>, <c>/EF</c>), plus a new revision of the catalog with
/// the <c>/Names /EmbeddedFiles</c> name tree (sorted by file name) and the <c>/AF</c> array; then its own
/// cross-reference section and a trailer with <c>/Prev</c>, <c>/Root</c>, <c>/Info</c> and an <c>/ID</c> placeholder
/// that <see cref="DeterministicPdfId"/> fills in. Objects are serialised with PdfPig's token writer.
/// </summary>
internal static class AttachmentWriter
{
    private static readonly NameToken EmbeddedFileType = NameToken.Create("EmbeddedFile");
    private static readonly NameToken FilespecType = NameToken.Create("Filespec");
    private static readonly NameToken AssociatedFiles = NameToken.Create("AF");
    private static readonly NameToken AssociatedFileRelationship = NameToken.Create("AFRelationship");
    private static readonly NameToken UnicodeFileName = NameToken.Create("UF");
    private static readonly NameToken FileName = NameToken.Create("F");
    private static readonly NameToken EmbeddedFiles = NameToken.Create("EmbeddedFiles");
    private static readonly NameToken EmbeddedFileDictionary = NameToken.Create("EF");
    private static readonly NameToken Description = NameToken.Create("Desc");
    private static readonly NameToken Parameters = NameToken.Create("Params");
    private static readonly NameToken CheckSum = NameToken.Create("CheckSum");
    private static readonly NameToken ModificationDate = NameToken.Create("ModDate");

    /// <summary>The placeholder <c>/ID</c> of the update's trailer; <see cref="DeterministicPdfId"/> replaces it.</summary>
    private static readonly string IdentifierPlaceholder = new('0', 32);

    public static byte[] Append(byte[] pdf, IReadOnlyList<PdfAttachment> attachments, DateTimeOffset defaultModificationDate)
    {
        ArgumentNullException.ThrowIfNull(pdf);
        ArgumentNullException.ThrowIfNull(attachments);

        if (attachments.Count == 0)
        {
            return pdf;
        }

        long previousCrossReference;
        IndirectReference root;
        IToken? info;
        int size;
        Dictionary<NameToken, IToken> catalog;
        using (var document = PdfDocument.Open(pdf))
        {
            var trailer = document.Structure.Trailer;
            previousCrossReference = document.Structure.XrefOffset;
            root = trailer.Root;
            info = trailer.Info;
            size = trailer.Size;
            catalog = document.Structure.Catalog.CatalogDictionary.Data
                .ToDictionary(pair => NameToken.Create(pair.Key), pair => pair.Value);
        }

        if (catalog.ContainsKey(NameToken.Names) || catalog.ContainsKey(AssociatedFiles))
        {
            throw new InvalidOperationException("The PDF writer already wrote a name dictionary or associated files.");
        }

        using var output = new MemoryStream(pdf.Length + attachments.Sum(attachment => attachment.Content.Length) + 4096);
        output.Write(pdf);
        if (pdf.Length == 0 || pdf[^1] is not ((byte)'\n' or (byte)'\r'))
        {
            output.WriteByte((byte)'\n');
        }

        var offsets = new SortedDictionary<long, long>();
        var nextObjectNumber = size;

        IndirectReferenceToken Write(IToken token, long objectNumber)
        {
            var reference = new IndirectReference(objectNumber, 0);
            offsets[objectNumber] = output.Position;
            TokenWriter.Instance.WriteToken(new ObjectToken(XrefLocation.File(output.Position), reference, token), output);
            return new IndirectReferenceToken(reference);
        }

        var fileSpecifications = new List<(byte[] Key, IToken Name, IndirectReferenceToken Reference)>();
        foreach (var attachment in attachments)
        {
            var modificationDate = PdfDates.ToPdfDate(attachment.ModificationDate ?? defaultModificationDate);
            var embeddedFile = Write(CreateEmbeddedFile(attachment, modificationDate), nextObjectNumber++);
            var fileName = CreateTextString(attachment.FileName);
            var specification = new Dictionary<NameToken, IToken>
            {
                { NameToken.Type, FilespecType },
                { FileName, fileName },
                { UnicodeFileName, fileName }
            };

            if (!string.IsNullOrEmpty(attachment.Description))
            {
                specification[Description] = CreateTextString(attachment.Description);
            }

            specification[AssociatedFileRelationship] = NameToken.Create(attachment.Relationship.ToString());
            specification[EmbeddedFileDictionary] = new DictionaryToken(new Dictionary<NameToken, IToken>
            {
                { FileName, embeddedFile },
                { UnicodeFileName, embeddedFile }
            });

            var reference = Write(new DictionaryToken(specification), nextObjectNumber++);
            fileSpecifications.Add((EncodeTextString(attachment.FileName), fileName, reference));
        }

        // Name tree keys are sorted by their bytes; /AF keeps the order the caller gave.
        var names = new List<IToken>();
        foreach (var (_, name, reference) in fileSpecifications.OrderBy(entry => entry.Key, ByteArrayComparer.Instance))
        {
            names.Add(name);
            names.Add(reference);
        }

        catalog[NameToken.Names] = new DictionaryToken(new Dictionary<NameToken, IToken>
        {
            {
                EmbeddedFiles,
                new DictionaryToken(new Dictionary<NameToken, IToken> { { NameToken.Names, new ArrayToken(names) } })
            }
        });
        catalog[AssociatedFiles] = new ArrayToken(fileSpecifications.Select(entry => (IToken)entry.Reference).ToArray());
        Write(new DictionaryToken(catalog), root.ObjectNumber);

        WriteCrossReferenceSection(output, offsets, nextObjectNumber, root, info, previousCrossReference);
        return output.ToArray();
    }

    private static StreamToken CreateEmbeddedFile(PdfAttachment attachment, string modificationDate)
    {
        var content = attachment.Content.Span;
        byte[] compressed;
        using (var buffer = new MemoryStream())
        {
            using (var zlib = new ZLibStream(buffer, CompressionLevel.Optimal, leaveOpen: true))
            {
                zlib.Write(content);
            }

            compressed = buffer.ToArray();
        }

        // MD5 is what the PDF format prescribes for /CheckSum; it is an integrity check, not a security measure.
#pragma warning disable CA5351
        var checksum = MD5.HashData(content);
#pragma warning restore CA5351

        var dictionary = new Dictionary<NameToken, IToken>
        {
            { NameToken.Type, EmbeddedFileType },
            { NameToken.Subtype, NameToken.Create(attachment.MimeType) },
            { NameToken.Filter, NameToken.FlateDecode },
            { NameToken.Length, new NumericToken(compressed.Length) },
            {
                Parameters,
                new DictionaryToken(new Dictionary<NameToken, IToken>
                {
                    { NameToken.Size, new NumericToken(attachment.Content.Length) },
                    { ModificationDate, new StringToken(modificationDate) },
                    { CheckSum, new HexToken(Convert.ToHexString(checksum).AsSpan()) }
                })
            }
        };

        return new StreamToken(new DictionaryToken(dictionary), compressed);
    }

    private static void WriteCrossReferenceSection(
        MemoryStream output,
        SortedDictionary<long, long> offsets,
        long size,
        IndirectReference root,
        IToken? info,
        long previousCrossReference)
    {
        var crossReference = output.Position;
        var text = new StringBuilder();
        text.Append("xref\n");

        var entries = offsets.ToList();
        for (var start = 0; start < entries.Count;)
        {
            var end = start + 1;
            while (end < entries.Count && entries[end].Key == entries[end - 1].Key + 1)
            {
                end++;
            }

            text.Append(CultureInfo.InvariantCulture, $"{entries[start].Key} {end - start}\n");
            for (var i = start; i < end; i++)
            {
                text.Append(CultureInfo.InvariantCulture, $"{entries[i].Value:D10} 00000 n \n");
            }

            start = end;
        }

        text.Append("trailer\n");
        output.Write(Encoding.ASCII.GetBytes(text.ToString()));

        var trailer = new Dictionary<NameToken, IToken>
        {
            { NameToken.Size, new NumericToken(size) },
            { NameToken.Root, new IndirectReferenceToken(root) }
        };

        if (info is not null)
        {
            trailer[NameToken.Info] = info;
        }

        trailer[NameToken.Id] = new ArrayToken(
        [
            new HexToken(IdentifierPlaceholder.AsSpan()),
            new HexToken(IdentifierPlaceholder.AsSpan())
        ]);
        trailer[NameToken.Prev] = new NumericToken(previousCrossReference);
        TokenWriter.Instance.WriteToken(new DictionaryToken(trailer), output);

        var tail = string.Create(CultureInfo.InvariantCulture, $"\nstartxref\n{crossReference}\n%%EOF\n");
        output.Write(Encoding.ASCII.GetBytes(tail));
    }

    /// <summary>A text string: printable ASCII as a literal string, anything else as UTF-16BE with a byte order mark.</summary>
    private static IToken CreateTextString(string value)
    {
        return IsPrintableAscii(value)
            ? new StringToken(value)
            : new HexToken(Convert.ToHexString(EncodeTextString(value)).AsSpan());
    }

    private static byte[] EncodeTextString(string value)
    {
        if (IsPrintableAscii(value))
        {
            return Encoding.ASCII.GetBytes(value);
        }

        var utf16 = Encoding.BigEndianUnicode.GetBytes(value);
        var bytes = new byte[utf16.Length + 2];
        bytes[0] = 0xFE;
        bytes[1] = 0xFF;
        utf16.CopyTo(bytes, 2);
        return bytes;
    }

    private static bool IsPrintableAscii(string value)
    {
        foreach (var character in value)
        {
            if (character is < ' ' or > '~')
            {
                return false;
            }
        }

        return true;
    }

    private sealed class ByteArrayComparer : IComparer<byte[]>
    {
        public static ByteArrayComparer Instance { get; } = new();

        public int Compare(byte[]? x, byte[]? y) => x.AsSpan().SequenceCompareTo(y.AsSpan());
    }
}
