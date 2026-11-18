#:project ../../Net.Code.Pdf.Templating/Net.Code.Pdf.Templating.csproj

// Renders the invoice example as an archival PDF/A-3b with its structured UBL invoice attached, plus the samples
// that CI validates with veraPDF. Usage (from the repository root):
//
//   dotnet run example/archiving/render-pdfa.cs [output directory]
//
// The library knows nothing about UBL: the XML is just a file with a MIME type and a relationship.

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
