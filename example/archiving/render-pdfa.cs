#:project ../../Net.Code.Pdf.Templating/Net.Code.Pdf.Templating.csproj

// Renders the invoice example as an archival PDF/A-3b with its structured UBL invoice attached, plus the samples
// that CI validates with veraPDF. Usage (from the repository root):
//
//   dotnet run example/archiving/render-pdfa.cs [output directory]
//
// The library knows nothing about UBL: the XML is just a file with a MIME type and a relationship.

using System.Buffers.Binary;
using System.Text;
using System.Text.Json;
using System.Xml.Linq;
using Net.Code.Pdf.Templating;
using Net.Code.Pdf.Templating.Abstractions;
using Net.Code.Pdf.Templating.Assets;

var archiving = Path.GetDirectoryName(Path.GetFullPath(AppContext.GetData("EntryPointFilePath") as string ?? "example/archiving/render-pdfa.cs"))!;
var invoices = Path.GetFullPath(Path.Combine(archiving, "..", "invoices"));
var output = Path.GetFullPath(args.Length > 0 ? args[0] : Path.Combine(archiving, "output"));
Directory.CreateDirectory(output);

var template = DocumentTemplate.Load(
    Path.Combine(invoices, "templates", "invoice.md"),
    new TemplateOptions { Assets = new DirectoryAssetProvider(invoices, Path.Combine(invoices, "templates")) });

using var data = JsonDocument.Parse(File.ReadAllText(Path.Combine(invoices, "data", "invoices.single.json")));
var record = data.RootElement[0];

var ubl = new PdfAttachment("invoice.xml", File.ReadAllBytes(Path.Combine(archiving, "invoice.ubl.xml")), "application/xml")
{
    Relationship = AttachmentRelationship.Alternative,
    Description = "UBL 2.1 invoice INV-2026-001"
};

// An application-defined XMP property with the extension schema that PDF/A requires for custom properties.
var xmp = XDocument.Parse("""
    <x:xmpmeta xmlns:x="adobe:ns:meta/">
      <rdf:RDF xmlns:rdf="http://www.w3.org/1999/02/22-rdf-syntax-ns#"
               xmlns:ex="urn:example:document#"
               xmlns:pdfaExtension="http://www.aiim.org/pdfa/ns/extension/"
               xmlns:pdfaSchema="http://www.aiim.org/pdfa/ns/schema#"
               xmlns:pdfaProperty="http://www.aiim.org/pdfa/ns/property#">
        <rdf:Description rdf:about="">
          <ex:DocumentType>INVOICE</ex:DocumentType>
        </rdf:Description>
        <rdf:Description rdf:about="">
          <pdfaExtension:schemas>
            <rdf:Bag>
              <rdf:li rdf:parseType="Resource">
                <pdfaSchema:schema>Example document schema</pdfaSchema:schema>
                <pdfaSchema:namespaceURI>urn:example:document#</pdfaSchema:namespaceURI>
                <pdfaSchema:prefix>ex</pdfaSchema:prefix>
                <pdfaSchema:property>
                  <rdf:Seq>
                    <rdf:li rdf:parseType="Resource">
                      <pdfaProperty:name>DocumentType</pdfaProperty:name>
                      <pdfaProperty:valueType>Text</pdfaProperty:valueType>
                      <pdfaProperty:category>external</pdfaProperty:category>
                      <pdfaProperty:description>The type of the document</pdfaProperty:description>
                    </rdf:li>
                  </rdf:Seq>
                </pdfaSchema:property>
              </rdf:li>
            </rdf:Bag>
          </pdfaExtension:schemas>
        </rdf:Description>
      </rdf:RDF>
    </x:xmpmeta>
    """);

var samples = new (string FileName, RenderSettings Settings)[]
{
    ("invoice.pdf", new RenderSettings()),
    ("invoice.attachment.pdf", new RenderSettings { Attachments = [ubl] }),
    ("invoice.pdfa-2b.pdf", new RenderSettings { Conformance = PdfConformance.PdfA2B }),
    ("invoice.pdfa-3b.pdf", new RenderSettings { Conformance = PdfConformance.PdfA3B, Attachments = [ubl], XmpMetadata = xmp })
};

foreach (var (fileName, settings) in samples)
{
    var path = Path.Combine(output, fileName);
    await using var stream = File.Create(path);
    await template.RenderAsync(record, stream, settings);
    Console.WriteLine(path);
}

// A PDF/A-2b sample with a font whose licence forbids subsetting (OS/2 fsType bit 0x0100): the library then embeds
// the whole font program instead of a subset, and veraPDF checks that case too. Lato allows subsetting, so its fsType
// is patched in memory for this sample only.
//
// Licence note (SIL OFL 1.1, example/fiscal-certifications/fonts/OFL.txt): the patched font exists only in memory
// while this sample renders; it is never saved or distributed as Font Software, so this isn't a Modified Version
// being distributed. The PDF is a document created with the font, to which the OFL's requirements don't apply.
var fonts = Path.GetFullPath(Path.Combine(archiving, "..", "fiscal-certifications", "fonts"));
var regular = ForbidSubsetting(File.ReadAllBytes(Path.Combine(fonts, "Lato-Regular.ttf")));
var fullFontTemplate = DocumentTemplate.Parse(
    File.ReadAllText(Path.Combine(invoices, "templates", "invoice.md")),
    new TemplateOptions
    {
        Name = "invoice.md",
        Assets = new InMemoryAssetProvider(
        [
            new("../fonts/Lato-Regular.ttf", regular),
            new("../fonts/Lato-Bold.ttf", ForbidSubsetting(File.ReadAllBytes(Path.Combine(fonts, "Lato-Bold.ttf")))),
            new("../assets/logo.png", File.ReadAllBytes(Path.Combine(invoices, "assets", "logo.png"))),
        ])
    });

var fullFontPath = Path.Combine(output, "invoice.fullfont.pdfa-2b.pdf");
var fullFontPdf = fullFontTemplate.Render(record, new RenderSettings { Conformance = PdfConformance.PdfA2B });

// The whole font program is embedded: no subset tag, and the font file is as long as the font.
var pdfText = Encoding.Latin1.GetString(fullFontPdf);
if (!pdfText.Contains($"/Length1 {regular.Length}", StringComparison.Ordinal) || pdfText.Contains("+Lato-", StringComparison.Ordinal))
{
    throw new InvalidOperationException($"{fullFontPath}: the font that forbids subsetting was not embedded whole.");
}

await File.WriteAllBytesAsync(fullFontPath, fullFontPdf);
Console.WriteLine(fullFontPath);

// Sets the no-subsetting bit in the OS/2 table and repairs the table checksum and head.checkSumAdjustment, so the
// font stays a consistent TrueType file.
static byte[] ForbidSubsetting(byte[] font)
{
    var patched = (byte[])font.Clone();
    var (os2Record, os2Offset, os2Length) = FindTable(patched, "OS/2");
    var fsType = BinaryPrimitives.ReadUInt16BigEndian(patched.AsSpan(os2Offset + 8));
    BinaryPrimitives.WriteUInt16BigEndian(patched.AsSpan(os2Offset + 8), (ushort)(fsType | 0x0100));
    BinaryPrimitives.WriteUInt32BigEndian(patched.AsSpan(os2Record + 4), Checksum(patched.AsSpan(os2Offset, os2Length)));

    var (_, headOffset, _) = FindTable(patched, "head");
    BinaryPrimitives.WriteUInt32BigEndian(patched.AsSpan(headOffset + 8), 0);
    BinaryPrimitives.WriteUInt32BigEndian(patched.AsSpan(headOffset + 8), unchecked(0xB1B0AFBA - Checksum(patched)));
    return patched;
}

static (int Record, int Offset, int Length) FindTable(byte[] font, string tag)
{
    int count = BinaryPrimitives.ReadUInt16BigEndian(font.AsSpan(4));
    for (var i = 0; i < count; i++)
    {
        var record = 12 + (i * 16);
        if (Encoding.ASCII.GetString(font, record, 4) == tag)
        {
            return (record, (int)BinaryPrimitives.ReadUInt32BigEndian(font.AsSpan(record + 8)),
                (int)BinaryPrimitives.ReadUInt32BigEndian(font.AsSpan(record + 12)));
        }
    }

    throw new InvalidDataException($"The font has no '{tag}' table.");
}

// The TrueType checksum: the sum of the big-endian 32-bit words, the last one padded with zeros.
static uint Checksum(ReadOnlySpan<byte> data)
{
    uint sum = 0;
    Span<byte> word = stackalloc byte[4];
    for (var i = 0; i < data.Length; i += 4)
    {
        word.Clear();
        data[i..Math.Min(i + 4, data.Length)].CopyTo(word);
        sum = unchecked(sum + BinaryPrimitives.ReadUInt32BigEndian(word));
    }

    return sum;
}
