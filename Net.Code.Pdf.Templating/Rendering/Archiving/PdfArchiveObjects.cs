using System.Security.Cryptography;
using Net.Code.Pdf.Templating.Abstractions;
using Net.Code.Pdf.Templating.Rendering.Pdf;

namespace Net.Code.Pdf.Templating.Rendering.Archiving;

/// <summary>
/// The document-level objects of an archival PDF, written with <see cref="PdfWriter"/> in the same pass as the pages:
/// the document information dictionary, the sRGB output intent (ISO 19005-2, 6.2.3), the XMP metadata stream and the
/// attachments (embedded file streams, file specifications, the <c>/Names /EmbeddedFiles</c> name tree and the
/// catalog's <c>/AF</c> array, ISO 19005-3 6.8). The library never interprets an attachment's content.
/// </summary>
internal static class PdfArchiveObjects
{
    /// <summary>The producer written to the document information dictionary and to XMP (<c>pdf:Producer</c>).</summary>
    public const string Producer = "Net.Code.Pdf.Templating";

    private const string SRgbCondition = "sRGB IEC61966-2.1";
    private const string ProfileResource = "Net.Code.Pdf.Templating.sRGB2014.icc";

    private static readonly Lazy<byte[]> SRgbProfileBytes = new(LoadProfile);

    /// <summary>The ICC's sRGB2014 profile (see <c>sRGB2014-LICENSE.txt</c>).</summary>
    public static ReadOnlyMemory<byte> SRgbProfile => SRgbProfileBytes.Value;

    /// <summary>
    /// The document information dictionary: title (shortened to the PDF/A string limit, see
    /// <see cref="PdfString.TruncateText"/>), producer, creation and modification date.
    /// </summary>
    public static PdfDictionary Information(string title, DateTimeOffset date)
    {
        ArgumentNullException.ThrowIfNull(title);

        var pdfDate = PdfString.FromText(PdfDates.ToPdfDate(date));
        return new PdfDictionary
        {
            ["Title"] = PdfString.FromText(PdfString.TruncateText(title)),
            ["Producer"] = PdfString.FromText(Producer),
            ["CreationDate"] = pdfDate,
            ["ModDate"] = pdfDate,
        };
    }

    /// <summary>Writes the sRGB profile and returns the catalog's <c>/OutputIntents</c> array.</summary>
    public static PdfArray WriteOutputIntents(PdfWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);

        var profile = writer.Add(new PdfStream(new PdfDictionary { ["N"] = 3 }, SRgbProfile));
        var condition = PdfString.FromText(SRgbCondition);
        return PdfArray.Of(new PdfDictionary
        {
            ["Type"] = PdfName.Of("OutputIntent"),
            ["S"] = PdfName.Of("GTS_PDFA1"),
            ["OutputCondition"] = condition,
            ["OutputConditionIdentifier"] = condition,
            ["RegistryName"] = PdfString.FromText("http://www.color.org"),
            ["Info"] = condition,
            ["DestOutputProfile"] = profile,
        });
    }

    /// <summary>Writes an XMP packet as the catalog's uncompressed metadata stream (ISO 19005-2, 6.6.2.1).</summary>
    public static PdfReference WriteMetadata(PdfWriter writer, byte[] packet)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(packet);

        var dictionary = new PdfDictionary { ["Type"] = PdfName.Of("Metadata"), ["Subtype"] = PdfName.Of("XML") };
        return writer.Add(new PdfStream(dictionary, packet, compress: false));
    }

    /// <summary>
    /// Writes each attachment as a deflated embedded file stream (MIME type as <c>/Subtype</c>, <c>/Params</c> with
    /// size, modification date and MD5 checksum) and a file specification (<c>/F</c>, <c>/UF</c>, <c>/Desc</c>,
    /// <c>/AFRelationship</c>, <c>/EF</c>); a description longer than the PDF/A string limit is shortened. Returns the catalog's <c>/Names</c> dictionary, whose name tree is sorted
    /// by the encoded file names, and its <c>/AF</c> array, which keeps the caller's order.
    /// </summary>
    public static (PdfDictionary Names, PdfArray AssociatedFiles) WriteAttachments(
        PdfWriter writer,
        IReadOnlyList<PdfAttachment> attachments,
        DateTimeOffset defaultModificationDate)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(attachments);

        var specifications = new List<(PdfString Name, PdfReference Reference)>();
        var associatedFiles = new PdfArray();
        foreach (var attachment in attachments)
        {
            var content = attachment.Content;

            // MD5 is what the PDF format prescribes for /CheckSum; an integrity check, not a security measure.
#pragma warning disable CA5351
            var checksum = MD5.HashData(content.Span);
#pragma warning restore CA5351

            var modificationDate = PdfDates.ToPdfDate(attachment.ModificationDate ?? defaultModificationDate);
            var embeddedFile = writer.Add(new PdfStream(
                new PdfDictionary
                {
                    ["Type"] = PdfName.Of("EmbeddedFile"),
                    ["Subtype"] = PdfName.Of(attachment.MimeType),
                    ["Params"] = new PdfDictionary
                    {
                        ["Size"] = content.Length,
                        ["ModDate"] = PdfString.FromText(modificationDate),
                        ["CheckSum"] = new PdfHexString(checksum),
                    },
                },
                content));

            var fileName = PdfString.FromText(attachment.FileName);
            var specification = new PdfDictionary
            {
                ["Type"] = PdfName.Of("Filespec"),
                ["F"] = fileName,
                ["UF"] = fileName,
            };
            if (!string.IsNullOrEmpty(attachment.Description))
            {
                specification["Desc"] = PdfString.FromText(PdfString.TruncateText(attachment.Description));
            }

            specification["AFRelationship"] = PdfName.Of(attachment.Relationship.ToString());
            specification["EF"] = new PdfDictionary { ["F"] = embeddedFile, ["UF"] = embeddedFile };

            var reference = writer.Add(specification);
            specifications.Add((fileName, reference));
            associatedFiles.Add(reference);
        }

        var names = new PdfArray();
        foreach (var (name, reference) in specifications.OrderBy(entry => entry.Name.Bytes.ToArray(), ByteComparer.Instance))
        {
            names.Add(name);
            names.Add(reference);
        }

        var nameDictionary = new PdfDictionary
        {
            ["EmbeddedFiles"] = new PdfDictionary { ["Names"] = names },
        };
        return (nameDictionary, associatedFiles);
    }

    private static byte[] LoadProfile()
    {
        using var stream = typeof(PdfArchiveObjects).Assembly.GetManifestResourceStream(ProfileResource)
            ?? throw new InvalidOperationException($"The embedded resource {ProfileResource} is missing.");
        using var buffer = new MemoryStream();
        stream.CopyTo(buffer);
        return buffer.ToArray();
    }

    private sealed class ByteComparer : IComparer<byte[]>
    {
        public static ByteComparer Instance { get; } = new();

        public int Compare(byte[]? x, byte[]? y) => x.AsSpan().SequenceCompareTo(y.AsSpan());
    }
}
