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

    [Fact]
    public void Render_InvoiceAsPdfA3b_DeclaresPdfA3bWithOutputIntentAndEmbeddedFonts()
    {
        var bytes = Invoice().Render(InvoiceRecord(), new RenderSettings { Conformance = PdfConformance.PdfA3B });

        using var pdf = new PdfArchiveReader(bytes);
        Assert.Equal("3B", pdf.PdfAIdentification);
        Assert.Equal("Factuur INV-2026-001", pdf.XmpTitle);
        Assert.Equal("Factuur INV-2026-001", pdf.Document.Information.Title);
        Assert.Contains("<xmp:CreateDate>2000-01-01T00:00:00Z</xmp:CreateDate>", pdf.XmpText);

        var intent = Assert.IsType<DictionaryToken>(pdf.OutputIntent);
        Assert.Equal("GTS_PDFA1", ((NameToken)intent.Data["S"]).Data);
        Assert.Equal("sRGB IEC61966-2.1", ((StringToken)intent.Data["OutputConditionIdentifier"]).Data);
        Assert.True(intent.Data.ContainsKey("DestOutputProfile"));

        Assert.NotEmpty(pdf.Fonts);
        Assert.All(pdf.Fonts, font => Assert.True(font.Embedded, $"{font.Name} is not embedded."));
    }

    [Fact]
    public void Render_InvoiceAsPdfA2b_DeclaresPdfA2b()
    {
        var bytes = Invoice().Render(InvoiceRecord(), new RenderSettings { Conformance = PdfConformance.PdfA2B });

        using var pdf = new PdfArchiveReader(bytes);
        Assert.Equal("2B", pdf.PdfAIdentification);
        Assert.NotNull(pdf.OutputIntent);
        Assert.Contains("Factuur INV-2026-001", DocumentTemplateTests.PdfText(bytes));
    }

    [Fact]
    public void Render_WithoutConformance_HasNoXmpOrOutputIntent()
    {
        var bytes = Invoice().Render(InvoiceRecord());

        using var pdf = new PdfArchiveReader(bytes);
        Assert.Null(pdf.Xmp);
        Assert.Null(pdf.OutputIntent);
        Assert.Equal(1, pdf.TrailerCount);
    }

    [Fact]
    public void FrontMatterConformance_AppliesUnlessSettingsOverrideIt()
    {
        var template = InvoiceWithFrontMatter("conformance: pdfa-3b");

        Assert.Equal(PdfConformance.PdfA3B, template.Conformance);
        using (var pdf = new PdfArchiveReader(template.Render(InvoiceRecord())))
        {
            Assert.Equal("3B", pdf.PdfAIdentification);
        }

        using (var pdf = new PdfArchiveReader(template.Render(InvoiceRecord(), new RenderSettings { Conformance = PdfConformance.PdfA2B })))
        {
            Assert.Equal("2B", pdf.PdfAIdentification);
        }

        using (var pdf = new PdfArchiveReader(template.Render(InvoiceRecord(), new RenderSettings { Conformance = PdfConformance.None })))
        {
            Assert.Null(pdf.PdfAIdentification);
        }
    }

    [Fact]
    public void FrontMatterConformance_UnknownLevel_FailsParsingWithItsLine()
    {
        var ex = Assert.Throws<DocumentTemplateException>(() => DocumentTemplate.Parse("""
            ---
            documentTitle: "X"
            conformance: pdfa-1b
            ---

            Text
            """));

        Assert.Equal(3, ex.Line);
        Assert.Contains("conformance 'pdfa-1b' is not a known conformance level", ex.Message);
        Assert.Contains("none, pdfa-2b, pdfa-3b", ex.Message);
    }

    [Fact]
    public void StandardFont_AsPdfA2b_FailsBeforeRenderingNamingHelvetica()
    {
        var template = DocumentTemplate.Parse(HelveticaTemplate, new TemplateOptions { Name = "plain.md" });

        var ex = Assert.Throws<DocumentTemplateException>(
            () => template.Render(new { Number = "1" }, new RenderSettings { Conformance = PdfConformance.PdfA2B }));

        var error = Assert.Single(ex.Errors);
        Assert.Contains("PDF/A-2b requires every font to be embedded", error);
        Assert.Contains("Helvetica", error);
        Assert.Equal(4, ex.Line);
    }

    [Fact]
    public void StandardFontByDefault_AsPdfA3b_FailsNamingHelvetica()
    {
        var template = DocumentTemplate.Parse("# Plain");

        var ex = Assert.Throws<DocumentTemplateException>(
            () => template.Render(new { }, new RenderSettings { Conformance = PdfConformance.PdfA3B }));

        Assert.Contains("theme.fontName is not set, so the standard font Helvetica is used", ex.Message);
        Assert.Contains("PDF/A-3b requires every font to be embedded", ex.Message);
    }

    [Fact]
    public void StandardFont_WithFrontMatterConformance_FailsParsing()
    {
        var ex = Assert.Throws<DocumentTemplateException>(() => DocumentTemplate.Parse("""
            ---
            conformance: pdfa-2b
            theme:
              fontName: Arial
            ---

            Text
            """));

        Assert.Contains("theme.fontName 'Arial' is the standard font Helvetica", ex.Message);
        Assert.Contains("every font to be embedded", ex.Message);
        Assert.Equal(4, ex.Line);
    }

    [Fact]
    public void Validate_WithSettings_ReportsConformanceErrors()
    {
        var template = DocumentTemplate.Parse(HelveticaTemplate);

        var result = template.Validate([new { Number = "1" }], new RenderSettings { Conformance = PdfConformance.PdfA2B });

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, error => error.Contains("every font to be embedded", StringComparison.Ordinal));
        Assert.True(template.Validate([new { Number = "1" }]).IsValid);
    }

    [Fact]
    public void ConformanceNames_ParseAndFormat()
    {
        Assert.Equal(PdfConformance.PdfA2B, PdfConformanceNames.Parse("pdfa-2b"));
        Assert.Equal(PdfConformance.PdfA3B, PdfConformanceNames.Parse(" PDFA-3B "));
        Assert.Equal(PdfConformance.None, PdfConformanceNames.Parse("none"));
        Assert.False(PdfConformanceNames.TryParse("pdfa-1b", out _));
        Assert.Throws<ArgumentException>(() => PdfConformanceNames.Parse("pdf/a-3"));
        Assert.Equal("pdfa-3b", PdfConformanceNames.ToName(PdfConformance.PdfA3B));
        Assert.Equal("PDF/A-2b", PdfConformanceNames.ToDisplayName(PdfConformance.PdfA2B));
    }

    [Fact]
    public void TemplateRenderService_AppliesTheConformanceToEveryRecord()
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
            Conformance: PdfConformance.PdfA2B), TestContext.Current.CancellationToken);

        Assert.True(result.WrittenFiles.Count > 1);
        Assert.All(result.WrittenFiles, file =>
        {
            using var pdf = new PdfArchiveReader(File.ReadAllBytes(file));
            Assert.Equal("2B", pdf.PdfAIdentification);
        });
    }

    [Fact]
    public void TemplateRenderService_ConformanceWithAStandardFont_FailsBeforeWritingAndValidateReportsIt()
    {
        using var scope = new TempDirectory();
        var templatePath = Path.Combine(scope.Path, "plain.md");
        using var records = JsonDocument.Parse("""[{ "number": "1" }]""");
        var service = new TemplateRenderService();

        var ex = Assert.Throws<DocumentTemplateException>(() => service.Render(new RenderOptions(
            TemplateContent: HelveticaTemplate,
            TemplateName: templatePath,
            Records: records.RootElement.Clone(),
            OutputPath: Path.Combine(scope.Path, "plain.pdf"),
            Conformance: PdfConformance.PdfA3B), TestContext.Current.CancellationToken));
        var validation = service.Validate(new TemplateValidationOptions(
            HelveticaTemplate, templatePath, Conformance: PdfConformance.PdfA2B));

        Assert.Contains("PDF/A-3b requires every font to be embedded", ex.Message);
        Assert.Empty(Directory.GetFiles(scope.Path));
        Assert.False(validation.IsValid);
        Assert.Contains("PDF/A-2b requires every font to be embedded", Assert.Single(validation.Errors));
    }

    // ---- Requirement: File attachments ----

    [Fact]
    public void UblInvoiceAttachment_IsListedAssociatedAndExtractableByteForByte()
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
        Assert.Equal("3B", pdf.PdfAIdentification);

        var (name, content) = Assert.Single(pdf.EmbeddedFiles);
        Assert.Equal("invoice.xml", name);
        Assert.Equal(xml, content);

        var specification = Assert.Single(pdf.AssociatedFiles);
        Assert.Equal("Filespec", ((NameToken)specification.Data["Type"]).Data);
        Assert.Equal("invoice.xml", PdfArchiveReader.TextOf(specification.Data["F"]));
        Assert.Equal("invoice.xml", PdfArchiveReader.TextOf(specification.Data["UF"]));
        Assert.Equal("UBL 2.1 invoice", PdfArchiveReader.TextOf(specification.Data["Desc"]));
        Assert.Equal("Alternative", ((NameToken)specification.Data["AFRelationship"]).Data);

        var stream = pdf.EmbeddedFileOf(specification);
        Assert.Equal("EmbeddedFile", ((NameToken)stream.StreamDictionary.Data["Type"]).Data);
        Assert.Equal("application/xml", ((NameToken)stream.StreamDictionary.Data["Subtype"]).Data);
        Assert.Equal(xml, pdf.Decode(stream));

        var parameters = (DictionaryToken)pdf.Resolve(stream.StreamDictionary.Data["Params"]);
        Assert.Equal(xml.Length, ((NumericToken)parameters.Data["Size"]).Int);
        Assert.Equal(MD5.HashData(xml), ((HexToken)parameters.Data["CheckSum"]).Bytes.ToArray());
        Assert.Equal("D:20000101000000Z", ((StringToken)parameters.Data["ModDate"]).Data);
    }

    [Theory]
    [InlineData(AttachmentRelationship.Source, "Source")]
    [InlineData(AttachmentRelationship.Data, "Data")]
    [InlineData(AttachmentRelationship.Alternative, "Alternative")]
    [InlineData(AttachmentRelationship.Supplement, "Supplement")]
    [InlineData(AttachmentRelationship.Unspecified, "Unspecified")]
    public void Attachment_WritesItsRelationship(AttachmentRelationship relationship, string expected)
    {
        var settings = new RenderSettings
        {
            Conformance = PdfConformance.PdfA3B,
            Attachments = [new PdfAttachment("data.json", "{}"u8.ToArray(), "application/json") { Relationship = relationship }]
        };

        using var pdf = new PdfArchiveReader(Invoice().Render(InvoiceRecord(), settings));

        Assert.Equal(expected, ((NameToken)Assert.Single(pdf.AssociatedFiles).Data["AFRelationship"]).Data);
    }

    [Fact]
    public void SeveralAttachments_KeepTheirOrderInAfAndAreSortedInTheNameTree()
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

        Assert.Equal(
            ["zeta.txt", "données.csv", "alpha.bin"],
            pdf.AssociatedFiles.Select(spec => PdfArchiveReader.TextOf(spec.Data["UF"])));
        Assert.Equal(["alpha.bin", "zeta.txt", "données.csv"], pdf.NameTreeKeys);

        var files = pdf.EmbeddedFiles.ToDictionary(file => file.Name, file => file.Bytes);
        Assert.Equal(csv, files["données.csv"]);
        Assert.Equal(new byte[] { 0, 1, 2, 255 }, files["alpha.bin"]);
        Assert.Equal("z"u8.ToArray(), files["zeta.txt"]);

        var csvParameters = (DictionaryToken)pdf.Resolve(
            pdf.EmbeddedFileOf(pdf.AssociatedFiles[1]).StreamDictionary.Data["Params"]);
        Assert.Equal("D:20260301110000Z", ((StringToken)csvParameters.Data["ModDate"]).Data);
        var zetaParameters = (DictionaryToken)pdf.Resolve(
            pdf.EmbeddedFileOf(pdf.AssociatedFiles[0]).StreamDictionary.Data["Params"]);
        Assert.Equal("D:20260210093000Z", ((StringToken)zetaParameters.Data["ModDate"]).Data);
    }

    [Fact]
    public void Attachment_WithoutConformance_IsEmbeddedInAPlainPdf()
    {
        var xml = Encoding.UTF8.GetBytes(UblInvoice);
        var settings = new RenderSettings { Attachments = [new PdfAttachment("invoice.xml", xml, "application/xml")] };

        var bytes = Invoice().Render(InvoiceRecord(), settings);

        using var pdf = new PdfArchiveReader(bytes);
        Assert.Null(pdf.Xmp);
        Assert.Equal(xml, Assert.Single(pdf.EmbeddedFiles).Bytes);
        Assert.Single(pdf.AssociatedFiles);
        Assert.Equal(1, pdf.TrailerCount);
        Assert.Contains("Factuur INV-2026-001", DocumentTemplateTests.PdfText(bytes));
    }

    [Fact]
    public void Attachment_WithPdfA2b_FailsStatingThatAttachmentsRequirePdfA3b()
    {
        var settings = new RenderSettings
        {
            Conformance = PdfConformance.PdfA2B,
            Attachments = [new PdfAttachment("invoice.xml", Encoding.UTF8.GetBytes(UblInvoice), "application/xml")]
        };

        var ex = Assert.Throws<DocumentTemplateException>(() => Invoice().Render(InvoiceRecord(), settings));

        Assert.Contains("Attachments require PDF/A-3b or no conformance level", ex.Message);
    }

    [Fact]
    public void Attachments_WithTheSameFileName_AreRejected()
    {
        var settings = new RenderSettings
        {
            Attachments =
            [
                new PdfAttachment("invoice.xml", "<a/>"u8.ToArray(), "application/xml"),
                new PdfAttachment("Invoice.XML", "<b/>"u8.ToArray(), "application/xml")
            ]
        };

        var ex = Assert.Throws<DocumentTemplateException>(() => Invoice().Render(InvoiceRecord(), settings));

        Assert.Contains(
            "attachments[1]: the file name 'Invoice.XML' is already used by attachments[0]; attachment file names must be unique.",
            ex.Message);
    }

    [Theory]
    [InlineData("", "application/xml", "the file name is empty")]
    [InlineData("data/invoice.xml", "application/xml", "must be a plain file name")]
    [InlineData("invoice.xml", "xml", "is not a 'type/subtype' MIME type")]
    [InlineData("invoice.xml", "text/xml; charset=utf-8", "is not a 'type/subtype' MIME type")]
    public void Attachment_WithAnInvalidNameOrMimeType_IsRejected(string fileName, string mimeType, string expected)
    {
        var settings = new RenderSettings { Attachments = [new PdfAttachment(fileName, "x"u8.ToArray(), mimeType)] };

        var ex = Assert.Throws<DocumentTemplateException>(() => Invoice().Render(InvoiceRecord(), settings));

        Assert.Contains(expected, ex.Message);
    }

    [Fact]
    public void Attachment_WithAnUnknownRelationship_IsRejected()
    {
        var settings = new RenderSettings
        {
            Attachments = [new PdfAttachment("a.txt", "x"u8.ToArray(), "text/plain") { Relationship = (AttachmentRelationship)42 }]
        };

        var ex = Assert.Throws<DocumentTemplateException>(() => Invoice().Render(InvoiceRecord(), settings));

        Assert.Contains("the relationship 42 is not a known relationship", ex.Message);
    }

    [Fact]
    public async Task Attachment_FromStream_ReadsTheWholeStream()
    {
        var xml = Encoding.UTF8.GetBytes(UblInvoice);
        using var syncStream = new MemoryStream(xml);
        using var asyncStream = new MemoryStream(xml);

        var fromStream = PdfAttachment.FromStream("invoice.xml", syncStream, "application/xml");
        var fromStreamAsync = await PdfAttachment.FromStreamAsync(
            "copy.xml", asyncStream, "application/xml", TestContext.Current.CancellationToken);

        using var output = new MemoryStream();
        await Invoice().RenderAsync(
            InvoiceRecord(),
            output,
            new RenderSettings { Conformance = PdfConformance.PdfA3B, Attachments = [fromStream, fromStreamAsync] },
            TestContext.Current.CancellationToken);

        using var pdf = new PdfArchiveReader(output.ToArray());
        Assert.All(pdf.EmbeddedFiles, file => Assert.Equal(xml, file.Bytes));
        Assert.Equal(2, pdf.EmbeddedFiles.Count);
    }

    // ---- Requirement: Custom XMP metadata ----

    [Fact]
    public void CustomXmp_PropertyAppearsNextToThePdfAIdentification()
    {
        var settings = new RenderSettings { Conformance = PdfConformance.PdfA3B, XmpMetadata = ExampleXmp() };

        using var pdf = new PdfArchiveReader(Invoice().Render(InvoiceRecord(), settings));

        XNamespace ex = "urn:example:invoice#";
        Assert.Equal("INVOICE", pdf.Xmp!.Descendants(ex + "DocumentType").Single().Value);
        Assert.Equal("3B", pdf.PdfAIdentification);
        Assert.Contains("<ex:DocumentType>INVOICE</ex:DocumentType>", pdf.XmpText);
        Assert.Contains("<pdfaSchema:prefix>ex</pdfaSchema:prefix>", pdf.XmpText);
    }

    [Fact]
    public void CustomXmp_MutatingTheOriginalOrTheReturnedDocument_DoesNotChangeRendering()
    {
        var xmp = ExampleXmp();
        var settings = new RenderSettings { Conformance = PdfConformance.PdfA3B, XmpMetadata = xmp };
        var before = Invoice().Render(InvoiceRecord(), settings);

        XNamespace ex = "urn:example:invoice#";
        xmp.Descendants(ex + "DocumentType").Single().Value = "CHANGED-ORIGINAL";
        settings.XmpMetadata!.Descendants(ex + "DocumentType").Single().Value = "CHANGED-RETURNED";

        Assert.Equal("INVOICE", settings.XmpMetadata!.Descendants(ex + "DocumentType").Single().Value);
        Assert.Equal(before, Invoice().Render(InvoiceRecord(), settings));
        Assert.Equal(before, Invoice().Render(InvoiceRecord(), settings with { }));
    }

    [Fact]
    public void CustomXmp_LibraryEntriesWinOnConflict()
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

        Assert.Equal("3B", pdf.PdfAIdentification);
        Assert.Equal("Factuur INV-2026-001", pdf.XmpTitle);
        Assert.DoesNotContain("Caller", pdf.XmpText);
        Assert.DoesNotContain("1999-01-01", pdf.XmpText);
        Assert.DoesNotContain("pdfaid:part=\"1\"", pdf.XmpText);
        Assert.Contains("<pdf:Producer>Net.Code.Pdf.Templating</pdf:Producer>", pdf.XmpText);
        Assert.Equal("Net.Code.Pdf.Templating", pdf.Document.Information.Producer);
        Assert.Contains("Contoso", pdf.XmpText);
        Assert.Contains("ex:Profile=\"BASIC\"", pdf.XmpText);
    }

    [Fact]
    public void CustomXmp_WithAnRdfRoot_IsMerged()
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

        Assert.Contains("<ex:DocumentType>INVOICE</ex:DocumentType>", pdf.XmpText);
    }

    [Fact]
    public void StandardHeadingFont_AsPdfA2b_FailsNamingTheKey()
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

        var ex = Assert.Throws<DocumentTemplateException>(
            () => template.Render(new { }, new RenderSettings { Conformance = PdfConformance.PdfA2B }));

        Assert.Contains("styles.heading.fontName 'Times' is the standard font", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void LongTitleAndDescription_AreShortenedToThePdfAStringLimit()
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
        Assert.Equal(16_382, infoTitle.Length);
        Assert.StartsWith(infoTitle, title, StringComparison.Ordinal);
        Assert.Equal(infoTitle, pdf.XmpTitle);
        var specification = Assert.Single(pdf.AssociatedFiles);
        Assert.Equal(description[..32_767], PdfArchiveReader.TextOf(specification.Data["Desc"]));
        Assert.Equal(bytes, template.Render(new { Title = title }, settings));
    }

    [Fact]
    public void Title_WithAControlCharacter_IsLeftOutOfTheXmpTitle()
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

        Assert.Equal("Quote Q1", pdf.XmpTitle);
    }

    [Fact]
    public void CustomXmp_DescriptionsGetTheEmptyAboutOfThePacket()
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
        Assert.Equal(3, descriptions.Count);
        Assert.All(descriptions, description => Assert.Equal(string.Empty, description.Attribute(rdf + "about")?.Value));
        Assert.DoesNotContain("uuid:6f3c0f4e-1", packet.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void XmpTitle_WithUnpairedSurrogates_DropsThemAndKeepsValidPairs()
    {
        // A lone high surrogate, a lone low surrogate and a valid pair (U+1F600). Library callers can pass such a
        // title in a template string; record values can't, as JSON serialisation replaces lone surrogates.
        var xmp = XmpMetadataWriter.Build("Q\uD8001\uDC00-\uD83D\uDE00\uD800", PdfRenderSettings.DefaultCreationDate, null);

        var text = xmp.ToString(SaveOptions.DisableFormatting);

        Assert.Contains("\">Q1-\uD83D\uDE00</rdf:li>", text, StringComparison.Ordinal);
    }

    [Fact]
    public void XmpPacket_HoldsTheIdentificationAndProducerWithUnixLineEnds()
    {
        var packet = Encoding.UTF8.GetString(XmpMetadataWriter.BuildPacket(
            "Title", PdfRenderSettings.DefaultCreationDate, PdfConformance.PdfA3B, "Producer 1", ExampleXmp()));

        Assert.StartsWith("<?xpacket begin=\"\uFEFF\" id=\"W5M0MpCehiHzreSzNTczkc9d\"?>\n", packet, StringComparison.Ordinal);
        Assert.EndsWith("\n<?xpacket end=\"r\"?>", packet, StringComparison.Ordinal);
        Assert.DoesNotContain('\r', packet);
        Assert.Contains("<pdfaid:part>3</pdfaid:part>", packet, StringComparison.Ordinal);
        Assert.Contains("<pdfaid:conformance>B</pdfaid:conformance>", packet, StringComparison.Ordinal);
        Assert.Contains("<pdf:Producer>Producer 1</pdf:Producer>", packet, StringComparison.Ordinal);
        Assert.Contains("<dc:format>application/pdf</dc:format>", packet, StringComparison.Ordinal);
        Assert.Contains("<ex:DocumentType>INVOICE</ex:DocumentType>", packet, StringComparison.Ordinal);
        Assert.NotNull(XDocument.Parse(packet[packet.IndexOf("<x:xmpmeta", StringComparison.Ordinal)..packet.LastIndexOf("<?xpacket", StringComparison.Ordinal)]));
    }

    [Fact]
    public void OutputIntentProfile_IsTheUnmodifiedIccSRgb2014Profile()
    {
        var profile = PdfArchiveObjects.SRgbProfile.ToArray();

        Assert.Equal(3024, profile.Length);
        Assert.Equal("acsp"u8.ToArray(), profile[36..40]);
        Assert.Equal(
            "384B832DE3412066743B52A75EE906B6FB9FB8D9E09E936FC2C43223815C6E0A",
            Convert.ToHexString(SHA256.HashData(profile)));
    }

    [Fact]
    public void CustomXmp_WithoutConformance_IsRejected()
    {
        var ex = Assert.Throws<DocumentTemplateException>(
            () => Invoice().Render(InvoiceRecord(), new RenderSettings { XmpMetadata = ExampleXmp() }));

        Assert.Contains("XMP metadata requires a conformance level", ex.Message);
    }

    [Fact]
    public void CustomXmp_WithoutRdf_IsRejected()
    {
        var settings = new RenderSettings
        {
            Conformance = PdfConformance.PdfA3B,
            XmpMetadata = XDocument.Parse("<metadata><type>INVOICE</type></metadata>")
        };

        var ex = Assert.Throws<DocumentTemplateException>(() => Invoice().Render(InvoiceRecord(), settings));

        Assert.Contains("XMP metadata must contain an rdf:RDF element", ex.Message);
    }

    // ---- Requirement: Deterministic archival output ----

    [Fact]
    public void PdfA3bWithAnAttachment_RenderedTwice_IsByteIdentical()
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

        Assert.Equal(first, second);
    }

    [Fact]
    public void PdfWithAnAttachment_IsWrittenInOnePassWithAContentDerivedId()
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
        Assert.Single(identifiers);
        Assert.DoesNotContain("00000000000000000000000000000000", identifiers);
        Assert.NotEqual(identifiers[0], otherPdf.TrailerIdentifiers()[0]);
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
