using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Xml.Linq;
using Net.Code.Pdf.Templating;
using Net.Code.Pdf.Templating.Abstractions;
using Net.Code.Pdf.Templating.Assets;
using Net.Code.Pdf.Templating.Rendering.Archiving;
using Net.Code.Pdf.Templating.Services;
using UglyToad.PdfPig.Tokens;

namespace Net.Code.Pdf.UnitTests;

/// <summary>
/// Scenarios of specs/pdf-archiving/spec.md: PDF/A-2b/3b conformance, attachments, custom XMP and deterministic
/// archival output. veraPDF itself runs in CI (the conformance job); these tests check the structure veraPDF
/// validates: XMP identification, output intent, embedded fonts, embedded files and associated files.
/// </summary>
public sealed class PdfArchivingTests
{
    private const string UblInvoice = """
        <?xml version="1.0" encoding="UTF-8"?>
        <Invoice xmlns="urn:oasis:names:specification:ubl:schema:xsd:Invoice-2"
                 xmlns:cbc="urn:oasis:names:specification:ubl:schema:xsd:CommonBasicComponents-2">
          <cbc:ID>INV-2026-001</cbc:ID>
        </Invoice>
        """;

    private const string HelveticaTemplate = """
        ---
        documentTitle: "Plain {{ number }}"
        theme:
          fontName: Helvetica
        ---

        # Plain {{ number }}
        """;

    private static readonly DateTimeOffset CreationDate = new(2026, 2, 10, 9, 30, 0, TimeSpan.Zero);

    // ---- Requirement: Conformance level ----

    [Test]
    public async Task Render_InvoiceAsPdfA3b_DeclaresPdfA3bWithOutputIntentAndEmbeddedFonts()
    {
        var bytes = Invoice().Render(InvoiceRecord(), new RenderSettings { Conformance = PdfConformance.PdfA3B });

        using var pdf = new PdfArchiveReader(bytes);
        await Assert.That(pdf.PdfAIdentification).IsEqualTo("3B");
        await Assert.That(pdf.XmpTitle).IsEqualTo("Factuur INV-2026-001");
        await Assert.That(pdf.Document.Information.Title).IsEqualTo("Factuur INV-2026-001");
        await Assert.That(pdf.XmpText).Contains("<xmp:CreateDate>2000-01-01T00:00:00Z</xmp:CreateDate>");

        var intent = (await Assert.That(pdf.OutputIntent).IsTypeOf<DictionaryToken>())!;
        await Assert.That(((NameToken)intent.Data["S"]).Data).IsEqualTo("GTS_PDFA1");
        await Assert.That(((StringToken)intent.Data["OutputConditionIdentifier"]).Data).IsEqualTo("sRGB IEC61966-2.1");
        await Assert.That(intent.Data.ContainsKey("DestOutputProfile")).IsTrue();

        await Assert.That(pdf.Fonts).IsNotEmpty();
        foreach (var font in pdf.Fonts)
        {
            await Assert.That(font.Embedded).IsTrue().Because($"{font.Name} is not embedded.");
        }
    }

    [Test]
    public async Task Render_InvoiceAsPdfA2b_DeclaresPdfA2b()
    {
        var bytes = Invoice().Render(InvoiceRecord(), new RenderSettings { Conformance = PdfConformance.PdfA2B });

        using var pdf = new PdfArchiveReader(bytes);
        await Assert.That(pdf.PdfAIdentification).IsEqualTo("2B");
        Assert.NotNull(pdf.OutputIntent);
        await Assert.That(DocumentTemplateTests.PdfText(bytes)).Contains("Factuur INV-2026-001");
    }

    [Test]
    public async Task Render_WithoutConformance_HasNoXmpOrOutputIntent()
    {
        var bytes = Invoice().Render(InvoiceRecord());

        using var pdf = new PdfArchiveReader(bytes);
        Assert.Null(pdf.Xmp);
        Assert.Null(pdf.OutputIntent);
        await Assert.That(pdf.TrailerCount).IsEqualTo(1);
    }

    [Test]
    public async Task FrontMatterConformance_AppliesUnlessSettingsOverrideIt()
    {
        var template = InvoiceWithFrontMatter("conformance: pdfa-3b");

        await Assert.That(template.Conformance).IsEqualTo(PdfConformance.PdfA3B);
        using (var pdf = new PdfArchiveReader(template.Render(InvoiceRecord())))
        {
            await Assert.That(pdf.PdfAIdentification).IsEqualTo("3B");
        }

        using (var pdf = new PdfArchiveReader(template.Render(InvoiceRecord(), new RenderSettings { Conformance = PdfConformance.PdfA2B })))
        {
            await Assert.That(pdf.PdfAIdentification).IsEqualTo("2B");
        }

        using (var pdf = new PdfArchiveReader(template.Render(InvoiceRecord(), new RenderSettings { Conformance = PdfConformance.None })))
        {
            Assert.Null(pdf.PdfAIdentification);
        }
    }

    [Test]
    public async Task FrontMatterConformance_UnknownLevel_FailsParsingWithItsLine()
    {
        var ex = Assert.ThrowsExactly<DocumentTemplateException>(() => DocumentTemplate.Parse("""
            ---
            documentTitle: "X"
            conformance: pdfa-1b
            ---

            Text
            """));

        await Assert.That(ex.Line).IsEqualTo(3);
        await Assert.That(ex.Message).Contains("conformance 'pdfa-1b' is not a known conformance level");
        await Assert.That(ex.Message).Contains("none, pdfa-2b, pdfa-3b");
    }

    [Test]
    public async Task StandardFont_AsPdfA2b_FailsBeforeRenderingNamingHelvetica()
    {
        var template = DocumentTemplate.Parse(HelveticaTemplate, new TemplateOptions { Name = "plain.md" });

        var ex = Assert.ThrowsExactly<DocumentTemplateException>(() => template.Render(new { Number = "1" }, new RenderSettings { Conformance = PdfConformance.PdfA2B }));

        var error = await Assert.That(ex.Errors).HasSingleItem();
        await Assert.That(error).Contains("PDF/A-2b requires every font to be embedded");
        await Assert.That(error).Contains("Helvetica");
        await Assert.That(ex.Line).IsEqualTo(4);
    }

    [Test]
    public async Task StandardFontByDefault_AsPdfA3b_FailsNamingHelvetica()
    {
        var template = DocumentTemplate.Parse("# Plain");

        var ex = Assert.ThrowsExactly<DocumentTemplateException>(() => template.Render(new { }, new RenderSettings { Conformance = PdfConformance.PdfA3B }));

        await Assert.That(ex.Message).Contains("theme.fontName is not set, so the standard font Helvetica is used");
        await Assert.That(ex.Message).Contains("PDF/A-3b requires every font to be embedded");
    }

    [Test]
    public async Task StandardFont_WithFrontMatterConformance_FailsParsing()
    {
        var ex = Assert.ThrowsExactly<DocumentTemplateException>(() => DocumentTemplate.Parse("""
            ---
            conformance: pdfa-2b
            theme:
              fontName: Arial
            ---

            Text
            """));

        await Assert.That(ex.Message).Contains("theme.fontName 'Arial' is the standard font Helvetica");
        await Assert.That(ex.Message).Contains("every font to be embedded");
        await Assert.That(ex.Line).IsEqualTo(4);
    }

    [Test]
    public async Task Validate_WithSettings_ReportsConformanceErrors()
    {
        var template = DocumentTemplate.Parse(HelveticaTemplate);

        var result = template.Validate([new { Number = "1" }], new RenderSettings { Conformance = PdfConformance.PdfA2B });

        await Assert.That(result.IsValid).IsFalse();
        await Assert.That(result.Errors).Contains(error => error.Contains("every font to be embedded", StringComparison.Ordinal));
        await Assert.That(template.Validate([new { Number = "1" }]).IsValid).IsTrue();
    }

    [Test]
    public async Task ConformanceNames_ParseAndFormat()
    {
        await Assert.That(PdfConformanceNames.Parse("pdfa-2b")).IsEqualTo(PdfConformance.PdfA2B);
        await Assert.That(PdfConformanceNames.Parse(" PDFA-3B ")).IsEqualTo(PdfConformance.PdfA3B);
        await Assert.That(PdfConformanceNames.Parse("none")).IsEqualTo(PdfConformance.None);
        await Assert.That(PdfConformanceNames.TryParse("pdfa-1b", out _)).IsFalse();
        Assert.ThrowsExactly<ArgumentException>(() => PdfConformanceNames.Parse("pdf/a-3"));
        await Assert.That(PdfConformanceNames.ToName(PdfConformance.PdfA3B)).IsEqualTo("pdfa-3b");
        await Assert.That(PdfConformanceNames.ToDisplayName(PdfConformance.PdfA2B)).IsEqualTo("PDF/A-2b");
    }

    [Test]
    public async Task TemplateRenderService_AppliesTheConformanceToEveryRecord()
    {
        using var scope = new TempDirectory();
        var templatePath = TemplateRenderingIntegrationTests.ExamplePath("invoices", "templates", "invoice.md");
        var dataPath = TemplateRenderingIntegrationTests.ExamplePath("invoices", "data", "invoices.batch.json");
        using var records = JsonDocument.Parse(File.ReadAllText(dataPath));

        var result = new TemplateRenderService().Render(new RenderOptions(
            TemplateContent: File.ReadAllText(templatePath),
            TemplateName: templatePath,
            Records: records.RootElement.Clone(),
            OutputPath: scope.Path,
            NamePattern: "{invoiceNo}.pdf",
            Conformance: PdfConformance.PdfA2B), TestContext.Current!.Execution.CancellationToken);

        await Assert.That(result.WrittenFiles.Count > 1).IsTrue();
        foreach (var file in result.WrittenFiles)
        {
            using var pdf = new PdfArchiveReader(File.ReadAllBytes(file));
            await Assert.That(pdf.PdfAIdentification).IsEqualTo("2B");
        }
    }

    [Test]
    public async Task TemplateRenderService_ConformanceWithAStandardFont_FailsBeforeWritingAndValidateReportsIt()
    {
        using var scope = new TempDirectory();
        var templatePath = Path.Combine(scope.Path, "plain.md");
        using var records = JsonDocument.Parse("""[{ "number": "1" }]""");
        var service = new TemplateRenderService();

        var ex = Assert.ThrowsExactly<DocumentTemplateException>(() => service.Render(new RenderOptions(
            TemplateContent: HelveticaTemplate,
            TemplateName: templatePath,
            Records: records.RootElement.Clone(),
            OutputPath: Path.Combine(scope.Path, "plain.pdf"),
            Conformance: PdfConformance.PdfA3B), TestContext.Current!.Execution.CancellationToken));
        var validation = service.Validate(new TemplateValidationOptions(
            HelveticaTemplate, templatePath, Conformance: PdfConformance.PdfA2B));

        await Assert.That(ex.Message).Contains("PDF/A-3b requires every font to be embedded");
        await Assert.That(Directory.GetFiles(scope.Path)).IsEmpty();
        await Assert.That(validation.IsValid).IsFalse();
        await Assert.That(await Assert.That(validation.Errors).HasSingleItem()).Contains("PDF/A-2b requires every font to be embedded");
    }

    // ---- Requirement: File attachments ----

    [Test]
    public async Task UblInvoiceAttachment_IsListedAssociatedAndExtractableByteForByte()
    {
        // The UBL invoice of example/archiving, which the CI conformance job validates with veraPDF.
        var xml = File.ReadAllBytes(TemplateRenderingIntegrationTests.ExamplePath("archiving", "invoice.ubl.xml"));
        var settings = new RenderSettings
        {
            Conformance = PdfConformance.PdfA3B,
            Attachments =
            [
                new PdfAttachment("invoice.xml", xml, "application/xml")
                {
                    Relationship = AttachmentRelationship.Alternative,
                    Description = "UBL 2.1 invoice"
                }
            ]
        };

        var bytes = Invoice().Render(InvoiceRecord(), settings);

        using var pdf = new PdfArchiveReader(bytes);
        await Assert.That(pdf.PdfAIdentification).IsEqualTo("3B");

        var (name, content) = await Assert.That(pdf.EmbeddedFiles).HasSingleItem();
        await Assert.That(name).IsEqualTo("invoice.xml");
        await Assert.That(content).IsEquivalentTo(xml, CollectionOrdering.Matching);

        var specification = await Assert.That(pdf.AssociatedFiles).HasSingleItem();
        await Assert.That(((NameToken)specification.Data["Type"]).Data).IsEqualTo("Filespec");
        await Assert.That(PdfArchiveReader.TextOf(specification.Data["F"])).IsEqualTo("invoice.xml");
        await Assert.That(PdfArchiveReader.TextOf(specification.Data["UF"])).IsEqualTo("invoice.xml");
        await Assert.That(PdfArchiveReader.TextOf(specification.Data["Desc"])).IsEqualTo("UBL 2.1 invoice");
        await Assert.That(((NameToken)specification.Data["AFRelationship"]).Data).IsEqualTo("Alternative");

        var stream = pdf.EmbeddedFileOf(specification);
        await Assert.That(((NameToken)stream.StreamDictionary.Data["Type"]).Data).IsEqualTo("EmbeddedFile");
        await Assert.That(((NameToken)stream.StreamDictionary.Data["Subtype"]).Data).IsEqualTo("application/xml");
        await Assert.That(pdf.Decode(stream)).IsEquivalentTo(xml, CollectionOrdering.Matching);

        var parameters = (DictionaryToken)pdf.Resolve(stream.StreamDictionary.Data["Params"]);
        await Assert.That(((NumericToken)parameters.Data["Size"]).Int).IsEqualTo(xml.Length);
        await Assert.That(((HexToken)parameters.Data["CheckSum"]).Bytes.ToArray()).IsEquivalentTo(MD5.HashData(xml), CollectionOrdering.Matching);
        await Assert.That(((StringToken)parameters.Data["ModDate"]).Data).IsEqualTo("D:20000101000000Z");
    }

    [Test]
    [Arguments(AttachmentRelationship.Source, "Source")]
    [Arguments(AttachmentRelationship.Data, "Data")]
    [Arguments(AttachmentRelationship.Alternative, "Alternative")]
    [Arguments(AttachmentRelationship.Supplement, "Supplement")]
    [Arguments(AttachmentRelationship.Unspecified, "Unspecified")]
    public async Task Attachment_WritesItsRelationship(AttachmentRelationship relationship, string expected)
    {
        var settings = new RenderSettings
        {
            Conformance = PdfConformance.PdfA3B,
            Attachments = [new PdfAttachment("data.json", "{}"u8.ToArray(), "application/json") { Relationship = relationship }]
        };

        using var pdf = new PdfArchiveReader(Invoice().Render(InvoiceRecord(), settings));

        await Assert.That(((NameToken)(await Assert.That(pdf.AssociatedFiles).HasSingleItem()).Data["AFRelationship"]).Data).IsEqualTo(expected);
    }

    [Test]
    public async Task SeveralAttachments_KeepTheirOrderInAfAndAreSortedInTheNameTree()
    {
        var csv = Encoding.UTF8.GetBytes("nr;bedrag\n1;10,00\n");
        var settings = new RenderSettings
        {
            CreationDate = CreationDate,
            Attachments =
            [
                new PdfAttachment("zeta.txt", "z"u8.ToArray(), "text/plain"),
                new PdfAttachment("données.csv", csv, "text/csv")
                {
                    Relationship = AttachmentRelationship.Data,
                    ModificationDate = new DateTimeOffset(2026, 3, 1, 12, 0, 0, TimeSpan.FromHours(1))
                },
                new PdfAttachment("alpha.bin", new byte[] { 0, 1, 2, 255 }, "application/octet-stream")
            ]
        };

        using var pdf = new PdfArchiveReader(Invoice().Render(InvoiceRecord(), settings));

        await Assert.That(pdf.AssociatedFiles.Select(spec => PdfArchiveReader.TextOf(spec.Data["UF"]))).IsEquivalentTo(["zeta.txt", "données.csv", "alpha.bin"], CollectionOrdering.Matching);
        await Assert.That(pdf.NameTreeKeys).IsEquivalentTo(["alpha.bin", "zeta.txt", "données.csv"], CollectionOrdering.Matching);

        var files = pdf.EmbeddedFiles.ToDictionary(file => file.Name, file => file.Bytes);
        await Assert.That(files["données.csv"]).IsEquivalentTo(csv, CollectionOrdering.Matching);
        await Assert.That(files["alpha.bin"]).IsEquivalentTo(new byte[] { 0, 1, 2, 255 }, CollectionOrdering.Matching);
        await Assert.That(files["zeta.txt"]).IsEquivalentTo("z"u8.ToArray(), CollectionOrdering.Matching);

        var csvParameters = (DictionaryToken)pdf.Resolve(
            pdf.EmbeddedFileOf(pdf.AssociatedFiles[1]).StreamDictionary.Data["Params"]);
        await Assert.That(((StringToken)csvParameters.Data["ModDate"]).Data).IsEqualTo("D:20260301110000Z");
        var zetaParameters = (DictionaryToken)pdf.Resolve(
            pdf.EmbeddedFileOf(pdf.AssociatedFiles[0]).StreamDictionary.Data["Params"]);
        await Assert.That(((StringToken)zetaParameters.Data["ModDate"]).Data).IsEqualTo("D:20260210093000Z");
    }

    [Test]
    public async Task Attachment_WithoutConformance_IsEmbeddedInAPlainPdf()
    {
        var xml = Encoding.UTF8.GetBytes(UblInvoice);
        var settings = new RenderSettings { Attachments = [new PdfAttachment("invoice.xml", xml, "application/xml")] };

        var bytes = Invoice().Render(InvoiceRecord(), settings);

        using var pdf = new PdfArchiveReader(bytes);
        Assert.Null(pdf.Xmp);
        await Assert.That((await Assert.That(pdf.EmbeddedFiles).HasSingleItem()).Bytes).IsEquivalentTo(xml, CollectionOrdering.Matching);
        await Assert.That(pdf.AssociatedFiles).HasSingleItem();
        await Assert.That(pdf.TrailerCount).IsEqualTo(1);
        await Assert.That(DocumentTemplateTests.PdfText(bytes)).Contains("Factuur INV-2026-001");
    }

    [Test]
    public async Task Attachment_WithPdfA2b_FailsStatingThatAttachmentsRequirePdfA3b()
    {
        var settings = new RenderSettings
        {
            Conformance = PdfConformance.PdfA2B,
            Attachments = [new PdfAttachment("invoice.xml", Encoding.UTF8.GetBytes(UblInvoice), "application/xml")]
        };

        var ex = Assert.ThrowsExactly<DocumentTemplateException>(() => Invoice().Render(InvoiceRecord(), settings));

        await Assert.That(ex.Message).Contains("Attachments require PDF/A-3b or no conformance level");
    }

    [Test]
    public async Task Attachments_WithTheSameFileName_AreRejected()
    {
        var settings = new RenderSettings
        {
            Attachments =
            [
                new PdfAttachment("invoice.xml", "<a/>"u8.ToArray(), "application/xml"),
                new PdfAttachment("Invoice.XML", "<b/>"u8.ToArray(), "application/xml")
            ]
        };

        var ex = Assert.ThrowsExactly<DocumentTemplateException>(() => Invoice().Render(InvoiceRecord(), settings));

        await Assert.That(ex.Message).Contains("attachments[1]: the file name 'Invoice.XML' is already used by attachments[0]; attachment file names must be unique.");
    }

    [Test]
    [Arguments("", "application/xml", "the file name is empty")]
    [Arguments("data/invoice.xml", "application/xml", "must be a plain file name")]
    [Arguments("invoice.xml", "xml", "is not a 'type/subtype' MIME type")]
    [Arguments("invoice.xml", "text/xml; charset=utf-8", "is not a 'type/subtype' MIME type")]
    public async Task Attachment_WithAnInvalidNameOrMimeType_IsRejected(string fileName, string mimeType, string expected)
    {
        var settings = new RenderSettings { Attachments = [new PdfAttachment(fileName, "x"u8.ToArray(), mimeType)] };

        var ex = Assert.ThrowsExactly<DocumentTemplateException>(() => Invoice().Render(InvoiceRecord(), settings));

        await Assert.That(ex.Message).Contains(expected);
    }

    [Test]
    public async Task Attachment_WithAnUnknownRelationship_IsRejected()
    {
        var settings = new RenderSettings
        {
            Attachments = [new PdfAttachment("a.txt", "x"u8.ToArray(), "text/plain") { Relationship = (AttachmentRelationship)42 }]
        };

        var ex = Assert.ThrowsExactly<DocumentTemplateException>(() => Invoice().Render(InvoiceRecord(), settings));

        await Assert.That(ex.Message).Contains("the relationship 42 is not a known relationship");
    }

    [Test]
    public async Task Attachment_FromStream_ReadsTheWholeStream()
    {
        var xml = Encoding.UTF8.GetBytes(UblInvoice);
        using var syncStream = new MemoryStream(xml);
        using var asyncStream = new MemoryStream(xml);

        var fromStream = PdfAttachment.FromStream("invoice.xml", syncStream, "application/xml");
        var fromStreamAsync = await PdfAttachment.FromStreamAsync(
            "copy.xml", asyncStream, "application/xml", TestContext.Current!.Execution.CancellationToken);

        using var output = new MemoryStream();
        await Invoice().RenderAsync(
            InvoiceRecord(),
            output,
            new RenderSettings { Conformance = PdfConformance.PdfA3B, Attachments = [fromStream, fromStreamAsync] },
            TestContext.Current!.Execution.CancellationToken);

        using var pdf = new PdfArchiveReader(output.ToArray());
        foreach (var file in pdf.EmbeddedFiles)
        {
            await Assert.That(file.Bytes).IsEquivalentTo(xml, CollectionOrdering.Matching);
        }
        await Assert.That(pdf.EmbeddedFiles.Count).IsEqualTo(2);
    }

    // ---- Requirement: Custom XMP metadata ----

    [Test]
    public async Task CustomXmp_PropertyAppearsNextToThePdfAIdentification()
    {
        var settings = new RenderSettings { Conformance = PdfConformance.PdfA3B, XmpMetadata = ExampleXmp() };

        using var pdf = new PdfArchiveReader(Invoice().Render(InvoiceRecord(), settings));

        XNamespace ex = "urn:example:invoice#";
        await Assert.That(pdf.Xmp!.Descendants(ex + "DocumentType").Single().Value).IsEqualTo("INVOICE");
        await Assert.That(pdf.PdfAIdentification).IsEqualTo("3B");
        await Assert.That(pdf.XmpText).Contains("<ex:DocumentType>INVOICE</ex:DocumentType>");
        await Assert.That(pdf.XmpText).Contains("<pdfaSchema:prefix>ex</pdfaSchema:prefix>");
    }

    [Test]
    public async Task CustomXmp_MutatingTheOriginalOrTheReturnedDocument_DoesNotChangeRendering()
    {
        var xmp = ExampleXmp();
        var settings = new RenderSettings { Conformance = PdfConformance.PdfA3B, XmpMetadata = xmp };
        var before = Invoice().Render(InvoiceRecord(), settings);

        XNamespace ex = "urn:example:invoice#";
        xmp.Descendants(ex + "DocumentType").Single().Value = "CHANGED-ORIGINAL";
        settings.XmpMetadata!.Descendants(ex + "DocumentType").Single().Value = "CHANGED-RETURNED";

        await Assert.That(settings.XmpMetadata!.Descendants(ex + "DocumentType").Single().Value).IsEqualTo("INVOICE");
        await Assert.That(Invoice().Render(InvoiceRecord(), settings)).IsEquivalentTo(before, CollectionOrdering.Matching);
        await Assert.That(Invoice().Render(InvoiceRecord(), settings with { })).IsEquivalentTo(before, CollectionOrdering.Matching);
    }

    [Test]
    public async Task CustomXmp_LibraryEntriesWinOnConflict()
    {
        var xmp = XDocument.Parse("""
            <x:xmpmeta xmlns:x="adobe:ns:meta/">
              <rdf:RDF xmlns:rdf="http://www.w3.org/1999/02/22-rdf-syntax-ns#">
                <rdf:Description rdf:about="" xmlns:pdfaid="http://www.aiim.org/pdfa/ns/id/"
                    xmlns:dc="http://purl.org/dc/elements/1.1/" xmlns:pdf="http://ns.adobe.com/pdf/1.3/"
                    xmlns:xmp="http://ns.adobe.com/xap/1.0/" pdfaid:part="1"
                    xmlns:ex="urn:example:invoice#" ex:Profile="BASIC">
                  <pdfaid:conformance>A</pdfaid:conformance>
                  <dc:title><rdf:Alt><rdf:li xml:lang="x-default">Caller title</rdf:li></rdf:Alt></dc:title>
                  <pdf:Producer>Caller</pdf:Producer>
                  <xmp:CreateDate>1999-01-01T00:00:00Z</xmp:CreateDate>
                  <dc:creator><rdf:Seq><rdf:li>Contoso</rdf:li></rdf:Seq></dc:creator>
                </rdf:Description>
              </rdf:RDF>
            </x:xmpmeta>
            """);
        var settings = new RenderSettings { Conformance = PdfConformance.PdfA3B, XmpMetadata = xmp };

        using var pdf = new PdfArchiveReader(Invoice().Render(InvoiceRecord(), settings));

        await Assert.That(pdf.PdfAIdentification).IsEqualTo("3B");
        await Assert.That(pdf.XmpTitle).IsEqualTo("Factuur INV-2026-001");
        await Assert.That(pdf.XmpText).DoesNotContain("Caller");
        await Assert.That(pdf.XmpText).DoesNotContain("1999-01-01");
        await Assert.That(pdf.XmpText).DoesNotContain("pdfaid:part=\"1\"");
        await Assert.That(pdf.XmpText).Contains("<pdf:Producer>Net.Code.Pdf.Templating</pdf:Producer>");
        await Assert.That(pdf.Document.Information.Producer).IsEqualTo("Net.Code.Pdf.Templating");
        await Assert.That(pdf.XmpText).Contains("Contoso");
        await Assert.That(pdf.XmpText).Contains("ex:Profile=\"BASIC\"");
    }

    [Test]
    public async Task CustomXmp_WithAnRdfRoot_IsMerged()
    {
        var xmp = XDocument.Parse("""
            <rdf:RDF xmlns:rdf="http://www.w3.org/1999/02/22-rdf-syntax-ns#">
              <rdf:Description rdf:about="" xmlns:ex="urn:example:invoice#">
                <ex:DocumentType>INVOICE</ex:DocumentType>
              </rdf:Description>
            </rdf:RDF>
            """);

        using var pdf = new PdfArchiveReader(Invoice().Render(
            InvoiceRecord(),
            new RenderSettings { Conformance = PdfConformance.PdfA2B, XmpMetadata = xmp }));

        await Assert.That(pdf.XmpText).Contains("<ex:DocumentType>INVOICE</ex:DocumentType>");
    }

    [Test]
    public async Task StandardHeadingFont_AsPdfA2b_FailsNamingTheKey()
    {
        var template = DocumentTemplate.Parse(
            """
            ---
            fonts:
              Lato:
                regular: ../fonts/Lato-Regular.ttf
            theme:
              fontName: Lato
            styles:
              heading:
                fontName: Times
            ---

            # Quote
            """,
            InvoiceOptions());

        var ex = Assert.ThrowsExactly<DocumentTemplateException>(() => template.Render(new { }, new RenderSettings { Conformance = PdfConformance.PdfA2B }));

        await Assert.That(ex.Message).Contains("styles.heading.fontName 'Times' is the standard font", StringComparison.Ordinal);
    }

    [Test]
    public async Task LongTitleAndDescription_AreShortenedToThePdfAStringLimit()
    {
        var template = DocumentTemplate.Parse(
            """
            ---
            documentTitle: "{{ title }}"
            fonts:
              Lato:
                regular: ../fonts/Lato-Regular.ttf
            theme:
              fontName: Lato
            ---

            Quote
            """,
            InvoiceOptions());
        var title = string.Concat(Enumerable.Repeat("Offerte \u00E9 ", 3000));
        var description = new string('d', 40_000);
        var settings = new RenderSettings
        {
            Conformance = PdfConformance.PdfA3B,
            Attachments = [new PdfAttachment("data.json", "{}"u8.ToArray(), "application/json") { Description = description }]
        };

        var bytes = template.Render(new { Title = title }, settings);

        using var pdf = new PdfArchiveReader(bytes);
        var infoTitle = pdf.Document.Information.Title!;
        await Assert.That(infoTitle.Length).IsEqualTo(16_382);
        await Assert.That(title).StartsWith(infoTitle, StringComparison.Ordinal);
        await Assert.That(pdf.XmpTitle).IsEqualTo(infoTitle);
        var specification = await Assert.That(pdf.AssociatedFiles).HasSingleItem();
        await Assert.That(PdfArchiveReader.TextOf(specification.Data["Desc"])).IsEqualTo(description[..32_767]);
        await Assert.That(template.Render(new { Title = title }, settings)).IsEquivalentTo(bytes, CollectionOrdering.Matching);
    }

    [Test]
    public async Task Title_WithAControlCharacter_IsLeftOutOfTheXmpTitle()
    {
        var template = DocumentTemplate.Parse(
            """
            ---
            documentTitle: "Quote {{ number }}"
            fonts:
              Lato:
                regular: ../fonts/Lato-Regular.ttf
            theme:
              fontName: Lato
            ---

            Quote
            """,
            InvoiceOptions());

        using var pdf = new PdfArchiveReader(template.Render(
            new { Number = "Q\u00071" },
            new RenderSettings { Conformance = PdfConformance.PdfA3B }));

        await Assert.That(pdf.XmpTitle).IsEqualTo("Quote Q1");
    }

    [Test]
    public async Task CustomXmp_DescriptionsGetTheEmptyAboutOfThePacket()
    {
        // XMP requires every rdf:Description in a packet to describe the same resource.
        var xmp = XDocument.Parse(
            """
            <rdf:RDF xmlns:rdf="http://www.w3.org/1999/02/22-rdf-syntax-ns#">
              <rdf:Description rdf:about="uuid:6f3c0f4e-1" xmlns:ex="urn:example:invoice#">
                <ex:DocumentType>INVOICE</ex:DocumentType>
              </rdf:Description>
              <rdf:Description xmlns:ex2="urn:example:other#" ex2:Profile="BASIC" />
            </rdf:RDF>
            """);

        var packet = XmpMetadataWriter.Build("Quote", PdfRenderSettings.DefaultCreationDate, xmp);

        var rdf = XNamespace.Get("http://www.w3.org/1999/02/22-rdf-syntax-ns#");
        var descriptions = packet.Descendants(rdf + "Description").ToList();
        await Assert.That(descriptions.Count).IsEqualTo(3);
        foreach (var description in descriptions)
        {
            await Assert.That(description.Attribute(rdf + "about")?.Value).IsEqualTo(string.Empty);
        }
        await Assert.That(packet.ToString()).DoesNotContain("uuid:6f3c0f4e-1", StringComparison.Ordinal);
    }

    [Test]
    public async Task XmpTitle_WithUnpairedSurrogates_DropsThemAndKeepsValidPairs()
    {
        // A lone high surrogate, a lone low surrogate and a valid pair (U+1F600). Library callers can pass such a
        // title in a template string; record values can't, as JSON serialisation replaces lone surrogates.
        var xmp = XmpMetadataWriter.Build("Q\uD8001\uDC00-\uD83D\uDE00\uD800", PdfRenderSettings.DefaultCreationDate, null);

        var text = xmp.ToString(SaveOptions.DisableFormatting);

        await Assert.That(text).Contains("\">Q1-\uD83D\uDE00</rdf:li>", StringComparison.Ordinal);
    }

    [Test]
    public async Task XmpPacket_HoldsTheIdentificationAndProducerWithUnixLineEnds()
    {
        var packet = Encoding.UTF8.GetString(XmpMetadataWriter.BuildPacket(
            "Title", PdfRenderSettings.DefaultCreationDate, PdfConformance.PdfA3B, "Producer 1", ExampleXmp()));

        await Assert.That(packet).StartsWith("<?xpacket begin=\"\uFEFF\" id=\"W5M0MpCehiHzreSzNTczkc9d\"?>\n", StringComparison.Ordinal);
        await Assert.That(packet).EndsWith("\n<?xpacket end=\"r\"?>", StringComparison.Ordinal);
        await Assert.That(packet).DoesNotContain("\r");
        await Assert.That(packet).Contains("<pdfaid:part>3</pdfaid:part>", StringComparison.Ordinal);
        await Assert.That(packet).Contains("<pdfaid:conformance>B</pdfaid:conformance>", StringComparison.Ordinal);
        await Assert.That(packet).Contains("<pdf:Producer>Producer 1</pdf:Producer>", StringComparison.Ordinal);
        await Assert.That(packet).Contains("<dc:format>application/pdf</dc:format>", StringComparison.Ordinal);
        await Assert.That(packet).Contains("<ex:DocumentType>INVOICE</ex:DocumentType>", StringComparison.Ordinal);
        Assert.NotNull(XDocument.Parse(packet[packet.IndexOf("<x:xmpmeta", StringComparison.Ordinal)..packet.LastIndexOf("<?xpacket", StringComparison.Ordinal)]));
    }

    [Test]
    public async Task OutputIntentProfile_IsTheUnmodifiedIccSRgb2014Profile()
    {
        var profile = PdfArchiveObjects.SRgbProfile.ToArray();

        await Assert.That(profile.Length).IsEqualTo(3024);
        await Assert.That(profile[36..40]).IsEquivalentTo("acsp"u8.ToArray(), CollectionOrdering.Matching);
        await Assert.That(Convert.ToHexString(SHA256.HashData(profile))).IsEqualTo("384B832DE3412066743B52A75EE906B6FB9FB8D9E09E936FC2C43223815C6E0A");
    }

    [Test]
    public async Task CustomXmp_WithoutConformance_IsRejected()
    {
        var ex = Assert.ThrowsExactly<DocumentTemplateException>(() => Invoice().Render(InvoiceRecord(), new RenderSettings { XmpMetadata = ExampleXmp() }));

        await Assert.That(ex.Message).Contains("XMP metadata requires a conformance level");
    }

    [Test]
    public async Task CustomXmp_WithoutRdf_IsRejected()
    {
        var settings = new RenderSettings
        {
            Conformance = PdfConformance.PdfA3B,
            XmpMetadata = XDocument.Parse("<metadata><type>INVOICE</type></metadata>")
        };

        var ex = Assert.ThrowsExactly<DocumentTemplateException>(() => Invoice().Render(InvoiceRecord(), settings));

        await Assert.That(ex.Message).Contains("XMP metadata must contain an rdf:RDF element");
    }

    // ---- Requirement: Deterministic archival output ----

    [Test]
    public async Task PdfA3bWithAnAttachment_RenderedTwice_IsByteIdentical()
    {
        RenderSettings Settings() => new()
        {
            Conformance = PdfConformance.PdfA3B,
            CreationDate = CreationDate,
            Attachments =
            [
                new PdfAttachment("invoice.xml", Encoding.UTF8.GetBytes(UblInvoice), "application/xml")
                {
                    Relationship = AttachmentRelationship.Alternative
                }
            ],
            XmpMetadata = ExampleXmp()
        };

        var first = Invoice().Render(InvoiceRecord(), Settings());
        var second = Invoice().Render(InvoiceRecord(), Settings());

        await Assert.That(second).IsEquivalentTo(first, CollectionOrdering.Matching);
    }

    [Test]
    public async Task PdfWithAnAttachment_IsWrittenInOnePassWithAContentDerivedId()
    {
        var settings = new RenderSettings
        {
            Attachments = [new PdfAttachment("invoice.xml", Encoding.UTF8.GetBytes(UblInvoice), "application/xml")]
        };
        var other = settings with
        {
            Attachments = [new PdfAttachment("invoice.xml", Encoding.UTF8.GetBytes(UblInvoice + " "), "application/xml")]
        };

        using var pdf = new PdfArchiveReader(Invoice().Render(InvoiceRecord(), settings));
        using var otherPdf = new PdfArchiveReader(Invoice().Render(InvoiceRecord(), other));

        // Attachments are written with the pages: one cross-reference section, one trailer, one /ID.
        var identifiers = pdf.TrailerIdentifiers();
        await Assert.That(identifiers).HasSingleItem();
        await Assert.That(identifiers).DoesNotContain("00000000000000000000000000000000");
        await Assert.That(otherPdf.TrailerIdentifiers()[0]).IsNotEqualTo(identifiers[0]);
    }

    // ---- helpers ----

    internal static XDocument ExampleXmp()
    {
        return XDocument.Parse("""
            <x:xmpmeta xmlns:x="adobe:ns:meta/">
              <rdf:RDF xmlns:rdf="http://www.w3.org/1999/02/22-rdf-syntax-ns#"
                       xmlns:ex="urn:example:invoice#"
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
                        <pdfaSchema:schema>Example invoice schema</pdfaSchema:schema>
                        <pdfaSchema:namespaceURI>urn:example:invoice#</pdfaSchema:namespaceURI>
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
    }

    internal static DocumentTemplate Invoice()
    {
        return DocumentTemplate.Load(
            TemplateRenderingIntegrationTests.ExamplePath("invoices", "templates", "invoice.md"),
            InvoiceOptions());
    }

    internal static JsonElement InvoiceRecord()
    {
        var path = TemplateRenderingIntegrationTests.ExamplePath("invoices", "data", "invoices.single.json");
        using var document = JsonDocument.Parse(File.ReadAllText(path));
        return document.RootElement[0].Clone();
    }

    private static DocumentTemplate InvoiceWithFrontMatter(string line)
    {
        var path = TemplateRenderingIntegrationTests.ExamplePath("invoices", "templates", "invoice.md");
        var markdown = File.ReadAllText(path).Replace("culture: nl-BE", "culture: nl-BE\n" + line, StringComparison.Ordinal);
        return DocumentTemplate.Parse(markdown, InvoiceOptions());
    }

    private static TemplateOptions InvoiceOptions()
    {
        return new TemplateOptions
        {
            Name = "invoice.md",
            Assets = new DirectoryAssetProvider(
                TemplateRenderingIntegrationTests.ExamplePath("invoices"),
                TemplateRenderingIntegrationTests.ExamplePath("invoices", "templates"))
        };
    }
}
