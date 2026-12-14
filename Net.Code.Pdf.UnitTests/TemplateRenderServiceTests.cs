using System.Text;
using System.Text.Json;
using Net.Code.Pdf.Templating;
using Net.Code.Pdf.Templating.Abstractions;
using Net.Code.Pdf.Templating.IO;
using Net.Code.Pdf.Templating.Models;
using Net.Code.Pdf.Templating.Rendering;
using Net.Code.Pdf.Templating.Services;

namespace Net.Code.Pdf.UnitTests;

public class TemplateRenderServiceTests
{
    // A rooted, platform-neutral base for the in-memory file system (no disk I/O happens under it).
    private static readonly string Root = Path.Combine(Path.GetTempPath(), "netpdf-virtual");

    // Signature and IHDR (300 x 150, 8-bit RGBA): enough for validation, which reads the size.
    private static readonly byte[] PngHeader =
    [
        0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A,
        0, 0, 0, 13, (byte)'I', (byte)'H', (byte)'D', (byte)'R', 0, 0, 1, 44, 0, 0, 0, 150, 8, 6, 0, 0, 0
    ];

    private const string InvoiceMarkdownTemplate = """
        ---
        documentTitle: "Invoice {{ invoiceNo }}"
        page:
          size: A4
          marginsCm: [1.8, 1.8, 1.8, 1.8]
        theme:
          fontName: "Arial"
          fontSize: 10
          accentColor: "#11558F"
          footerText: "Contoso Ltd"
        defaults:
          paragraph:
            alignment: justify
        ---

        # Invoice {{ invoiceNo }}

        :::table rowsFrom=items zebra=true
        columns:
          - header: "Description"
            align: left
            widthCm: 8.5
          - header: "Qty"
            align: right
            widthCm: 2.0
          - header: "Unit"
            align: right
            widthCm: 3.0
          - header: "Tax %"
            align: right
            widthCm: 2.0
        cells:
          - "{{ description }}"
          - "{{ quantity }}"
          - "{{ unitPrice }}"
          - "{{ taxRate }}"
        :::

        :::spacer spacingCm=0.4
        :::

        {{ notes }}
        """;

    private const string InvoiceMarkdownTemplateWithImage = """
        ---
        documentTitle: "Invoice {{ invoiceNo }}"
        ---

        :::image path="logo.png" width=2.8
        :::

        # Invoice {{ invoiceNo }}

        :::table rowsFrom=items
        columns:
          - header: "Description"
            align: left
            widthCm: 10.0
          - header: "Amount"
            align: right
            widthCm: 5.0
        cells:
          - "{{ description }}"
          - "{{ unitPrice }}"
        :::
        """;

    private const string PositionedParagraphWithoutWidthTemplate = """
        ---
        documentTitle: "Positioned"
        ---

        :::paragraph left=2.0 top=3.0
        Positioned paragraph
        :::
        """;

    private const string PositionedParagraphWithMissingTopTemplate = """
        ---
        documentTitle: "Positioned"
        ---

        :::paragraph left=2.0 width=8.0
        Positioned paragraph
        :::
        """;

    private const string ParagraphWithInvalidFontSizeTemplate = """
        ---
        documentTitle: "Invalid Font"
        ---

        :::paragraph fontSize=0
        Invalid font size
        :::
        """;

    private const string ParagraphWithJustifyAlignmentTemplate = """
        ---
        documentTitle: "Justify"
        ---

        :::paragraph alignment=justify
        Justified text
        :::
        """;

    private const string ParagraphWithItalicTemplate = """
        ---
        documentTitle: "Italic"
        ---

        :::paragraph italic=true
        Italic text
        :::
        """;

    private const string ImageWithItalicTemplate = """
        ---
        documentTitle: "Image"
        ---

        :::image path="logo.png" width=2.0 italic=true
        :::
        """;

    private const string MarkdownTemplate = """
        ---
        documentTitle: "Invoice {{ invoiceNo }}"
        page:
          size: A4
          marginsCm: [1.8, 1.8, 1.8, 1.8]
        theme:
          fontName: "Arial"
          fontSize: 10
          accentColor: "#11558F"
          footerText: "Contoso Ltd"
        defaults:
          paragraph:
            alignment: justify
        ---

        :::paragraph left=2.0 top=3.0 width=8.0
        Customer: {{ customer.name }}
        :::

        ## Invoice {{ invoiceNo }}

        :::if condition="hasDiscount"
        Discount applies for this invoice.
        :::

        :::table rowsFrom=items zebra=true
        columns:
          - header: "Description"
            align: left
            widthCm: 8.5
          - header: "Qty"
            align: right
            widthCm: 2.0
        cells:
          - "{{ description }}"
          - "{{ quantity }}"
        :::

        Payment terms: {{ paymentTerms }}
        """;

    private const string MarkdownTemplateWithInvalidDirective = """
        ---
        documentTitle: "Invalid"
        ---

        :::paragraph left=abc
        Bad paragraph
        :::
        """;

    private const string MarkdownTemplateWithMissingRowsSource = """
        ---
        documentTitle: "Rows source check"
        ---

        :::table rowsFrom=unknownRows
        columns:
          - header: "Description"
            align: left
            widthCm: 8.5
        cells:
          - "{{ description }}"
        :::
        """;

    private const string MarkdownTemplateWithInvalidDocumentSpec = """
        ---
        documentTitle: "Invalid Spec"
        theme:
          accentColor: "not-a-color"
        ---

        :::paragraph alignment=sideways
        This paragraph has invalid alignment.
        :::
        """;

    [Fact]
    public void Render_SingleRecord_WritesOnePdfWithoutDiskIo()
    {
        var renderer = new StubRenderer();
        var fileSystem = new InMemoryTemplateFileSystem(Root);
        var service = new TemplateRenderService(renderer, fileSystem);

        var outputPath = V("out", "invoice.pdf");
        var result = service.Render(
            new RenderOptions(
                TemplateContent: InvoiceMarkdownTemplate,
                TemplateName: V("templates", "invoice.md"),
                Records: ParseJson("""
                    [
                      {
                        "invoiceNo": "INV-001",
                        "items": [
                          { "description": "Widget", "quantity": 2, "unitPrice": 19.95, "taxRate": 21 }
                        ],
                        "notes": "Thanks for your business."
                      }
                    ]
                    """),
                OutputPath: outputPath), TestContext.Current.CancellationToken);

        Assert.Single(result.WrittenFiles);
        Assert.Equal(fileSystem.NormalizePath(outputPath), result.WrittenFiles[0]);
        Assert.Single(renderer.RenderCalls);
        Assert.True(fileSystem.FileExists(result.WrittenFiles[0]));
        Assert.Equal("%PDF-STUB", Encoding.ASCII.GetString(fileSystem.ReadFile(result.WrittenFiles[0])));
    }

    [Fact]
    public void Render_MultipleRecords_WritesOnePdfPerEntryWithoutDiskIo()
    {
        var renderer = new StubRenderer();
        var fileSystem = new InMemoryTemplateFileSystem(Root);
        var service = new TemplateRenderService(renderer, fileSystem);

        var result = service.Render(
            new RenderOptions(
                TemplateContent: InvoiceMarkdownTemplate,
                TemplateName: V("templates", "invoice.md"),
                Records: ParseJson("""
                    [
                      {
                        "invoiceNo": "INV-1001",
                        "items": [{ "description": "A", "quantity": 1, "unitPrice": 10.0, "taxRate": 21 }],
                        "notes": "Row 1"
                      },
                      {
                        "invoiceNo": "INV-1002",
                        "items": [{ "description": "B", "quantity": 3, "unitPrice": 20.0, "taxRate": 6 }],
                        "notes": "Row 2"
                      }
                    ]
                    """),
                OutputPath: V("out"),
                NamePattern: "{invoiceNo}.pdf"), TestContext.Current.CancellationToken);

        Assert.Equal(2, result.WrittenFiles.Count);
        Assert.Contains(fileSystem.NormalizePath(V("out", "INV-1001.pdf")), result.WrittenFiles);
        Assert.Contains(fileSystem.NormalizePath(V("out", "INV-1002.pdf")), result.WrittenFiles);
        Assert.Equal(2, renderer.RenderCalls.Count);
        Assert.All(result.WrittenFiles, file => Assert.True(fileSystem.FileExists(file)));
    }

    [Fact]
    public void Render_NonObjectRecord_ThrowsDocumentTemplateExceptionNamingTheRecord()
    {
        var renderer = new StubRenderer();
        var fileSystem = new InMemoryTemplateFileSystem(Root);
        var service = new TemplateRenderService(renderer, fileSystem);
        var templateName = V("templates", "invoice.md");

        var exception = Assert.Throws<DocumentTemplateException>(() => service.Render(
            new RenderOptions(
                TemplateContent: InvoiceMarkdownTemplate,
                TemplateName: templateName,
                Records: ParseJson("""[{ "invoiceNo": "INV-1001" }, 42]"""),
                OutputPath: V("out"),
                NamePattern: "{invoiceNo}.pdf"), TestContext.Current.CancellationToken));

        Assert.Equal("2", exception.Record);
        Assert.Equal(templateName, exception.TemplateName);
        Assert.Contains("must be a JSON object", exception.Message, StringComparison.Ordinal);
        Assert.Contains("for record 2", exception.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("Parameter", exception.Message, StringComparison.Ordinal);
        Assert.Empty(renderer.RenderCalls);
    }

    [Fact]
    public void Render_EmptyPayload_ThrowsDocumentTemplateException()
    {
        var service = new TemplateRenderService(new StubRenderer(), new InMemoryTemplateFileSystem(Root));

        var exception = Assert.Throws<DocumentTemplateException>(() => service.Render(
            new RenderOptions(InvoiceMarkdownTemplate, V("templates", "invoice.md"), ParseJson("[]"), V("out", "a.pdf")),
            TestContext.Current.CancellationToken));

        Assert.Null(exception.Record);
        Assert.Contains("at least one record", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Render_InvalidTemplate_ThrowsDocumentTemplateExceptionWithTheLine()
    {
        var service = new TemplateRenderService(new StubRenderer(), new InMemoryTemplateFileSystem(Root));

        var exception = Assert.Throws<DocumentTemplateException>(() => service.Render(
            new RenderOptions("Intro\n\n::: unknown\n:::\n", V("templates", "broken.md"), ParseJson("[{}]"), V("out", "a.pdf")),
            TestContext.Current.CancellationToken));

        Assert.Equal(3, exception.Line);
        Assert.Null(exception.Record);
    }

    [Fact]
    public void Render_MultipleRecords_InvalidLaterRecord_WritesNoFiles()
    {
        var renderer = new StubRenderer();
        var fileSystem = new InMemoryTemplateFileSystem(Root);
        var service = new TemplateRenderService(renderer, fileSystem);

        var exception = Assert.Throws<DocumentTemplateException>(() => service.Render(
            new RenderOptions(
                TemplateContent: InvoiceMarkdownTemplate,
                TemplateName: V("templates", "invoice.md"),
                Records: ParseJson("""
                    [
                      {
                        "invoiceNo": "INV-1001",
                        "items": [{ "description": "A", "quantity": 1, "unitPrice": 10.0, "taxRate": 21 }],
                        "notes": "Row 1"
                      },
                      { "invoiceNo": "INV-1002", "notes": "Row 2, no items" }
                    ]
                    """),
                OutputPath: V("out"),
                NamePattern: "{invoiceNo}.pdf"), TestContext.Current.CancellationToken));

        Assert.Contains("record 2", exception.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Equal("2", exception.Record);
        Assert.Equal(18, exception.Line);
        Assert.Empty(renderer.RenderCalls);
        Assert.False(fileSystem.FileExists(V("out", "INV-1001.pdf")));
    }

    [Fact]
    public void Render_RendererFails_LeavesNoPartialFile()
    {
        var fileSystem = new InMemoryTemplateFileSystem(Root);
        var service = new TemplateRenderService(new ThrowingRenderer(), fileSystem);

        Assert.Throws<InvalidOperationException>(() => service.Render(
            new RenderOptions(
                TemplateContent: InvoiceMarkdownTemplate,
                TemplateName: V("templates", "invoice.md"),
                Records: ParseJson("""
                    [
                      {
                        "invoiceNo": "INV-1001",
                        "items": [{ "description": "A", "quantity": 1, "unitPrice": 10.0, "taxRate": 21 }],
                        "notes": "Row 1"
                      }
                    ]
                    """),
                OutputPath: V("out", "invoice.pdf")), TestContext.Current.CancellationToken));

        Assert.False(fileSystem.FileExists(V("out", "invoice.pdf")));
        Assert.DoesNotContain(fileSystem.Files, f => f.EndsWith(".tmp", StringComparison.Ordinal));
    }

    [Fact]
    public void Render_RendererFailsWithForce_KeepsTheExistingOutput()
    {
        var fileSystem = new InMemoryTemplateFileSystem(Root);
        var existing = "%PDF-EXISTING"u8.ToArray();
        fileSystem.SeedFile(V("out", "invoice.pdf"), existing);
        var service = new TemplateRenderService(new ThrowingRenderer(), fileSystem);

        var exception = Assert.Throws<InvalidOperationException>(() => service.Render(
            new RenderOptions(
                TemplateContent: InvoiceMarkdownTemplate,
                TemplateName: V("templates", "invoice.md"),
                Records: ParseJson("""[{ "invoiceNo": "INV-1001", "items": [{ "description": "A", "quantity": 1, "unitPrice": 10.0, "taxRate": 21 }], "notes": "Row 1" }]"""),
                OutputPath: V("out", "invoice.pdf"),
                Force: true), TestContext.Current.CancellationToken));

        Assert.Equal("Renderer failed.", exception.Message);
        Assert.Equal(existing, fileSystem.ReadFile(V("out", "invoice.pdf")));
        Assert.Equal([V("out", "invoice.pdf")], fileSystem.Files.Where(f => f.StartsWith(V("out"), StringComparison.OrdinalIgnoreCase)));
    }

    [Fact]
    public void Render_BatchFailsOnALaterRecord_WritesNothingOfTheBatchAndKeepsExistingOutputs()
    {
        var fileSystem = new InMemoryTemplateFileSystem(Root);
        var existing = "%PDF-EXISTING"u8.ToArray();
        fileSystem.SeedFile(V("out", "INV-1001.pdf"), existing);
        var service = new TemplateRenderService(new FailingOnCallRenderer(failingCall: 2), fileSystem);

        var exception = Assert.Throws<InvalidOperationException>(() => service.Render(
            new RenderOptions(
                TemplateContent: InvoiceMarkdownTemplate,
                TemplateName: V("templates", "invoice.md"),
                Records: ParseJson("""
                    [
                      { "invoiceNo": "INV-1001", "items": [{ "description": "A", "quantity": 1, "unitPrice": 10.0, "taxRate": 21 }], "notes": "Row 1" },
                      { "invoiceNo": "INV-1002", "items": [{ "description": "A", "quantity": 1, "unitPrice": 10.0, "taxRate": 21 }], "notes": "Row 2" },
                      { "invoiceNo": "INV-1003", "items": [{ "description": "A", "quantity": 1, "unitPrice": 10.0, "taxRate": 21 }], "notes": "Row 3" }
                    ]
                    """),
                OutputPath: V("out"),
                NamePattern: "{invoiceNo}.pdf",
                Force: true), TestContext.Current.CancellationToken));

        Assert.Equal("Renderer failed on call 2.", exception.Message);

        // The first record rendered fine, but the batch failed: its existing output is kept, nothing else written.
        Assert.Equal(existing, fileSystem.ReadFile(V("out", "INV-1001.pdf")));
        Assert.Equal([V("out", "INV-1001.pdf")], fileSystem.Files.Where(f => f.StartsWith(V("out"), StringComparison.OrdinalIgnoreCase)));
    }

    [Fact]
    public void Render_Batch_MovesEveryFileIntoPlaceAndLeavesNoTemporaryFiles()
    {
        var fileSystem = new InMemoryTemplateFileSystem(Root);
        fileSystem.SeedFile(V("out", "INV-1001.pdf"), "%PDF-EXISTING"u8.ToArray());
        var service = new TemplateRenderService(new StubRenderer(), fileSystem);

        var result = service.Render(
            new RenderOptions(
                TemplateContent: InvoiceMarkdownTemplate,
                TemplateName: V("templates", "invoice.md"),
                Records: ParseJson("""
                    [
                      { "invoiceNo": "INV-1001", "items": [{ "description": "A", "quantity": 1, "unitPrice": 10.0, "taxRate": 21 }], "notes": "Row 1" },
                      { "invoiceNo": "INV-1002", "items": [{ "description": "A", "quantity": 1, "unitPrice": 10.0, "taxRate": 21 }], "notes": "Row 2" }
                    ]
                    """),
                OutputPath: V("out"),
                NamePattern: "{invoiceNo}.pdf",
                Force: true), TestContext.Current.CancellationToken);

        Assert.Equal(2, result.WrittenFiles.Count);
        Assert.Equal(
            [V("out", "INV-1001.pdf"), V("out", "INV-1002.pdf")],
            fileSystem.Files.Where(f => f.StartsWith(V("out"), StringComparison.OrdinalIgnoreCase)).Order());
        Assert.All(result.WrittenFiles, f => Assert.Equal("%PDF-STUB"u8.ToArray(), fileSystem.ReadFile(f)));
    }

    [Fact]
    public void Render_OutputCreatedDuringRenderWithoutForce_FailsAndKeepsThatFile()
    {
        var fileSystem = new InMemoryTemplateFileSystem(Root);
        var other = "%PDF-OTHER"u8.ToArray();
        var output = V("out", "invoice.pdf");
        var service = new TemplateRenderService(new CallbackRenderer(() => fileSystem.SeedFile(output, other)), fileSystem);

        var exception = Assert.Throws<IOException>(() => service.Render(
            new RenderOptions(
                TemplateContent: InvoiceMarkdownTemplate,
                TemplateName: V("templates", "invoice.md"),
                Records: ParseJson("""[{ "invoiceNo": "INV-1001", "items": [{ "description": "A", "quantity": 1, "unitPrice": 10.0, "taxRate": 21 }], "notes": "Row 1" }]"""),
                OutputPath: output), TestContext.Current.CancellationToken));

        Assert.Contains("--force", exception.Message, StringComparison.Ordinal);
        Assert.Equal(other, fileSystem.ReadFile(output));
        Assert.Equal([output], fileSystem.Files.Where(f => f.StartsWith(V("out"), StringComparison.OrdinalIgnoreCase)));
    }

    [Fact]
    public void Render_OutputCreatedDuringRenderWithForce_ReplacesThatFile()
    {
        var fileSystem = new InMemoryTemplateFileSystem(Root);
        var output = V("out", "invoice.pdf");
        var service = new TemplateRenderService(
            new CallbackRenderer(() => fileSystem.SeedFile(output, "%PDF-OTHER"u8.ToArray())),
            fileSystem);

        service.Render(
            new RenderOptions(
                TemplateContent: InvoiceMarkdownTemplate,
                TemplateName: V("templates", "invoice.md"),
                Records: ParseJson("""[{ "invoiceNo": "INV-1001", "items": [{ "description": "A", "quantity": 1, "unitPrice": 10.0, "taxRate": 21 }], "notes": "Row 1" }]"""),
                OutputPath: output,
                Force: true), TestContext.Current.CancellationToken);

        Assert.Equal("%PDF-STUB"u8.ToArray(), fileSystem.ReadFile(output));
        Assert.Equal([output], fileSystem.Files.Where(f => f.StartsWith(V("out"), StringComparison.OrdinalIgnoreCase)));
    }

    [Fact]
    public void Render_CancelledBeforeStart_ThrowsAndWritesNothing()
    {
        using var scope = new TempDirectory();
        var outputDirectory = Path.Combine(scope.Path, "out");
        var service = new TemplateRenderService();

        Assert.ThrowsAny<OperationCanceledException>(() => service.Render(
            new RenderOptions(
                TemplateContent: InvoiceMarkdownTemplate,
                TemplateName: Path.Combine(scope.Path, "invoice.md"),
                Records: ParseJson("""[{ "invoiceNo": "INV-1001", "items": [{ "description": "A", "quantity": 1, "unitPrice": 10.0, "taxRate": 21 }], "notes": "Row 1" }]"""),
                OutputPath: Path.Combine(outputDirectory, "invoice.pdf")),
            new CancellationToken(canceled: true)));

        Assert.Empty(Directory.GetFileSystemEntries(scope.Path));
    }

    [Fact]
    public void Render_CancelledDuringABatch_StopsAndRemovesTemporaryFilesAndCreatedDirectories()
    {
        var fileSystem = new InMemoryTemplateFileSystem(Root);
        using var cancellation = new CancellationTokenSource();
        var renderer = new CallbackRenderer(cancellation.Cancel);
        var service = new TemplateRenderService(renderer, fileSystem);

        Assert.ThrowsAny<OperationCanceledException>(() => service.Render(
            new RenderOptions(
                TemplateContent: InvoiceMarkdownTemplate,
                TemplateName: V("templates", "invoice.md"),
                Records: ParseJson("""
                    [
                      { "invoiceNo": "INV-1001", "items": [{ "description": "A", "quantity": 1, "unitPrice": 10.0, "taxRate": 21 }], "notes": "Row 1" },
                      { "invoiceNo": "INV-1002", "items": [{ "description": "A", "quantity": 1, "unitPrice": 10.0, "taxRate": 21 }], "notes": "Row 2" }
                    ]
                    """),
                OutputPath: V("out"),
                NamePattern: "{invoiceNo}.pdf"),
            cancellation.Token));

        Assert.DoesNotContain(fileSystem.Files, f => f.StartsWith(V("out"), StringComparison.OrdinalIgnoreCase));
        Assert.False(fileSystem.DirectoryExists(V("out")));
    }

    [Fact]
    public void Render_RendererFailsWithForceOnDisk_KeepsTheExistingFileAndLeavesNoTemporaryFile()
    {
        using var scope = new TempDirectory();
        var output = Path.Combine(scope.Path, "invoice.pdf");
        File.WriteAllText(output, "existing");
        var service = new TemplateRenderService(new ThrowingRenderer(), new TemplateFileSystem());

        var exception = Assert.Throws<InvalidOperationException>(() => service.Render(
            new RenderOptions(
                TemplateContent: InvoiceMarkdownTemplate,
                TemplateName: Path.Combine(scope.Path, "invoice.md"),
                Records: ParseJson("""[{ "invoiceNo": "INV-1001", "items": [{ "description": "A", "quantity": 1, "unitPrice": 10.0, "taxRate": 21 }], "notes": "Row 1" }]"""),
                OutputPath: output,
                Force: true), TestContext.Current.CancellationToken));

        Assert.Equal("Renderer failed.", exception.Message);
        Assert.Equal("existing", File.ReadAllText(output));
        Assert.Equal([output], Directory.GetFiles(scope.Path));
    }

    [Fact]
    public void Render_MultipleRecords_WithoutNamePattern_Throws()
    {
        var service = new TemplateRenderService(new StubRenderer(), new InMemoryTemplateFileSystem(Root));

        var exception = Assert.Throws<ArgumentException>(
            () => service.Render(
                new RenderOptions(
                    TemplateContent: InvoiceMarkdownTemplate,
                    TemplateName: V("templates", "invoice.md"),
                    Records: ParseJson("""
                        [
                          { "invoiceNo": "INV-001", "items": [{ "description": "X", "quantity": 1, "unitPrice": 1, "taxRate": 21 }], "notes": "N1" },
                          { "invoiceNo": "INV-002", "items": [{ "description": "Y", "quantity": 1, "unitPrice": 1, "taxRate": 21 }], "notes": "N2" }
                        ]
                        """),
                    OutputPath: V("output")), TestContext.Current.CancellationToken));

        Assert.Contains("Name pattern", exception.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Validate_InvalidTemplate_ReturnsFailure()
    {
        var service = new TemplateRenderService(new StubRenderer(), new InMemoryTemplateFileSystem(Root));

        var result = service.Validate(
            new TemplateValidationOptions(
                TemplateContent: ":::if condition=\"x\"",
                TemplateName: V("templates", "broken.md"),
                Records: ParseJson("[{\"id\":1}]")));

        Assert.False(result.IsValid);
        Assert.NotEmpty(result.Errors);
    }

    [Fact]
    public void Validate_NonArrayPayload_ReturnsFailure()
    {
        var service = new TemplateRenderService(new StubRenderer(), new InMemoryTemplateFileSystem(Root));

        var result = service.Validate(
            new TemplateValidationOptions(
                TemplateContent: InvoiceMarkdownTemplate,
                TemplateName: V("templates", "invoice.md"),
                Records: ParseJson("{\"invoiceNo\":\"INV-001\"}")));

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, error => error.Contains("JSON array", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Render_TemplateWithImage_WritesPdfWithoutDiskIo()
    {
        var renderer = new StubRenderer();
        var fileSystem = new InMemoryTemplateFileSystem(Root);
        fileSystem.SeedFile(V("templates", "logo.png"), PngHeader);

        var service = new TemplateRenderService(renderer, fileSystem);
        var templatePath = V("templates", "document.md");

        var result = service.Render(
            new RenderOptions(
                TemplateContent: InvoiceMarkdownTemplateWithImage,
                TemplateName: templatePath,
                Records: ParseJson("""
                    [
                      {
                        "invoiceNo": "INV-4501",
                        "items": [
                          { "description": "Line A", "unitPrice": 12.50 },
                          { "description": "Line B", "unitPrice": 42.00 }
                        ]
                      }
                    ]
                    """),
                OutputPath: V("out", "document-with-image.pdf")), TestContext.Current.CancellationToken);

        Assert.Single(result.WrittenFiles);
        Assert.Single(renderer.RenderCalls);
        Assert.Equal(fileSystem.NormalizePath(V("templates")), renderer.RenderCalls[0].AssetBaseDirectory);
        Assert.True(fileSystem.FileExists(result.WrittenFiles[0]));
    }

    [Fact]
    public void Validate_TemplateWithMissingImage_ReturnsFailure()
    {
        var service = new TemplateRenderService(new StubRenderer(), new InMemoryTemplateFileSystem(Root));

        var result = service.Validate(
            new TemplateValidationOptions(
                TemplateContent: InvoiceMarkdownTemplateWithImage,
                TemplateName: V("templates", "document.md"),
                Records: ParseJson("""
                    [
                      {
                        "invoiceNo": "INV-9999",
                        "items": [{ "description": "Item", "unitPrice": 10.0 }]
                      }
                    ]
                    """)));

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, error => error.Contains("blocks[0].imagePath", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Validate_InvalidDocumentSpec_ReturnsFailure()
    {
        var service = new TemplateRenderService(new StubRenderer(), new InMemoryTemplateFileSystem(Root));
        var result = service.Validate(
            new TemplateValidationOptions(
                TemplateContent: MarkdownTemplateWithInvalidDocumentSpec,
                TemplateName: V("templates", "invalid.md"),
                Records: ParseJson("[{\"items\":[{\"value\":\"1\"}]}]")));

        // The theme and block attributes are checked once per template, at parse time, before any record is bound.
        Assert.False(result.IsValid);
        Assert.Equal(2, result.Errors.Count);
        Assert.Single(result.Errors, error => error.Contains("theme.accentColor", StringComparison.OrdinalIgnoreCase));
        Assert.Single(result.Errors, error => error.Contains("paragraph.alignment", StringComparison.OrdinalIgnoreCase));
        Assert.All(result.Errors, error => Assert.DoesNotContain("record", error, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void InvalidBlockAttribute_InAMultiRecordBatch_IsReportedOnceWithoutARecord()
    {
        const string template = """
            Intro {{ name }}

            :::if condition="name"
            :::paragraph alignment=sideways fontSize=0
            This paragraph has invalid attributes.
            :::
            :::

            :::table rowsFrom=lines
            columns:
              - header: Item
                align: diagonal
            cells:
              - "{{ item }}"
            :::
            """;
        var renderer = new StubRenderer();
        var service = new TemplateRenderService(renderer, new InMemoryTemplateFileSystem(Root));
        var records = ParseJson("""[{ "name": "a", "lines": [] }, { "name": "b", "lines": [] }, { "name": "c", "lines": [] }]""");

        var validation = service.Validate(new TemplateValidationOptions(template, V("templates", "t.md"), records));
        var exception = Assert.Throws<DocumentTemplateException>(() => service.Render(
            new RenderOptions(template, V("templates", "t.md"), records, V("out"), "{name}.pdf"),
            TestContext.Current.CancellationToken));

        Assert.False(validation.IsValid);
        Assert.Equal(3, validation.Errors.Count);
        Assert.Single(validation.Errors, error => error.Contains("paragraph.alignment", StringComparison.Ordinal) &&
            error.Contains("at line 4", StringComparison.Ordinal));
        Assert.Single(validation.Errors, error => error.Contains("paragraph.fontSize", StringComparison.Ordinal));
        Assert.Single(validation.Errors, error => error.Contains("table.columns[0].align", StringComparison.Ordinal) &&
            error.Contains("at line 11", StringComparison.Ordinal));
        Assert.All(validation.Errors, error => Assert.DoesNotContain("record", error, StringComparison.OrdinalIgnoreCase));
        Assert.Null(exception.Record);
        Assert.Equal(4, exception.Line);
        Assert.Empty(renderer.RenderCalls);
    }

    [Fact]
    public void InvalidDefaultParagraphAlignment_IsReportedOnceAtItsFrontMatterLine()
    {
        const string template = """
            ---
            defaults:
              paragraph:
                alignment: sideways
            ---

            One {{ name }}

            Two
            """;
        var service = new TemplateRenderService(new StubRenderer(), new InMemoryTemplateFileSystem(Root));

        var validation = service.Validate(new TemplateValidationOptions(
            template, V("templates", "t.md"), ParseJson("""[{ "name": "a" }, { "name": "b" }]""")));

        var error = Assert.Single(validation.Errors);
        Assert.Contains("defaults.paragraph.alignment", error, StringComparison.Ordinal);
        Assert.Contains("at line 4", error, StringComparison.Ordinal);
    }

    [Fact]
    public void TemplateLevelError_InAMultiRecordBatch_IsReportedOnceWithoutARecord()
    {
        const string template = """
            ---
            page:
              marginLeftCm: -3
            theme:
              accentColor: "not-a-color"
            ---

            Hello {{ name }}
            """;
        var renderer = new StubRenderer();
        var service = new TemplateRenderService(renderer, new InMemoryTemplateFileSystem(Root));
        var records = ParseJson("""[{ "name": "a" }, { "name": "b" }, { "name": "c" }]""");

        var validation = service.Validate(new TemplateValidationOptions(template, V("templates", "t.md"), records));
        var exception = Assert.Throws<DocumentTemplateException>(() => service.Render(
            new RenderOptions(template, V("templates", "t.md"), records, V("out"), "{name}.pdf"),
            TestContext.Current.CancellationToken));

        Assert.False(validation.IsValid);
        Assert.Equal(2, validation.Errors.Count);
        Assert.Single(validation.Errors, error => error.Contains("theme.accentColor", StringComparison.Ordinal));
        Assert.Single(validation.Errors, error => error.Contains("page.marginLeftCm", StringComparison.Ordinal));
        Assert.All(validation.Errors, error => Assert.DoesNotContain("record", error, StringComparison.OrdinalIgnoreCase));
        Assert.Null(exception.Record);
        Assert.Equal(2, exception.Errors.Count);
        Assert.Empty(renderer.RenderCalls);
    }

    [Fact]
    public void Validate_PositionedParagraphWithoutWidth_ReturnsFailure()
    {
        var service = new TemplateRenderService(new StubRenderer(), new InMemoryTemplateFileSystem(Root));
        var result = service.Validate(
            new TemplateValidationOptions(
                TemplateContent: PositionedParagraphWithoutWidthTemplate,
                TemplateName: V("templates", "positioned.md"),
                Records: ParseJson("[{\"id\":1}]")));

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, error => error.Contains("widthCm", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Validate_PositionedParagraphWithMissingTop_ReturnsFailure()
    {
        var service = new TemplateRenderService(new StubRenderer(), new InMemoryTemplateFileSystem(Root));
        var result = service.Validate(
            new TemplateValidationOptions(
                TemplateContent: PositionedParagraphWithMissingTopTemplate,
                TemplateName: V("templates", "positioned.md"),
                Records: ParseJson("[{\"id\":1}]")));

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, error => error.Contains("leftCm", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(result.Errors, error => error.Contains("topCm", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Validate_ParagraphWithInvalidFontSize_ReturnsFailure()
    {
        var service = new TemplateRenderService(new StubRenderer(), new InMemoryTemplateFileSystem(Root));
        var result = service.Validate(
            new TemplateValidationOptions(
                TemplateContent: ParagraphWithInvalidFontSizeTemplate,
                TemplateName: V("templates", "font.md"),
                Records: ParseJson("[{\"id\":1}]")));

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, error => error.Contains("fontSize", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Validate_ParagraphWithJustifyAlignment_IsValid()
    {
        var service = new TemplateRenderService(new StubRenderer(), new InMemoryTemplateFileSystem(Root));
        var result = service.Validate(
            new TemplateValidationOptions(
                TemplateContent: ParagraphWithJustifyAlignmentTemplate,
                TemplateName: V("templates", "justify.md"),
                Records: ParseJson("[{\"id\":1}]")));

        Assert.True(result.IsValid);
    }

    [Fact]
    public void Validate_ParagraphWithItalic_IsValid()
    {
        var service = new TemplateRenderService(new StubRenderer(), new InMemoryTemplateFileSystem(Root));
        var result = service.Validate(
            new TemplateValidationOptions(
                TemplateContent: ParagraphWithItalicTemplate,
                TemplateName: V("templates", "italic.md"),
                Records: ParseJson("[{\"id\":1}]")));

        Assert.True(result.IsValid);
    }

    [Fact]
    public void Validate_ImageWithItalic_ReturnsFailure()
    {
        var service = new TemplateRenderService(new StubRenderer(), new InMemoryTemplateFileSystem(Root));
        var result = service.Validate(
            new TemplateValidationOptions(
                TemplateContent: ImageWithItalicTemplate,
                TemplateName: V("templates", "image.md"),
                Records: ParseJson("[{\"id\":1}]")));

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, error => error.Contains("does not support attribute 'italic'", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Render_MarkdownTemplate_WritesPdfWithoutDiskIo()
    {
        var renderer = new StubRenderer();
        var fileSystem = new InMemoryTemplateFileSystem(Root);
        var service = new TemplateRenderService(renderer, fileSystem);

        var result = service.Render(
            new RenderOptions(
                TemplateContent: MarkdownTemplate,
                TemplateName: V("templates", "invoice.md"),
                Records: ParseJson("""
                    [
                      {
                        "invoiceNo": "INV-MD-001",
                        "hasDiscount": true,
                        "customer": { "name": "Acme Corp" },
                        "items": [
                          { "description": "Widget", "quantity": 2 },
                          { "description": "Support", "quantity": 1 }
                        ],
                        "paymentTerms": "30 days"
                      }
                    ]
                    """),
                OutputPath: V("out", "invoice.md.pdf")), TestContext.Current.CancellationToken);

        Assert.Single(result.WrittenFiles);
        Assert.Single(renderer.RenderCalls);

        var spec = renderer.RenderCalls[0].Spec;
        Assert.Equal("Invoice INV-MD-001", spec.DocumentTitle);
        Assert.Equal("A4", spec.Page?.Size);
        Assert.Equal("Arial", spec.Theme?.FontName);
        Assert.Contains(spec.Blocks, block => block.Type.Equals(DocumentBlockTypes.Heading, StringComparison.OrdinalIgnoreCase));
        Assert.Contains(spec.Blocks, block => block.Type.Equals(DocumentBlockTypes.Table, StringComparison.OrdinalIgnoreCase));

        var table = Assert.Single(
            spec.Blocks,
            block => block.Type.Equals(DocumentBlockTypes.Table, StringComparison.OrdinalIgnoreCase));
        Assert.NotNull(table.Rows);
        Assert.Equal(2, table.Rows!.Count);

        var flowParagraph = Assert.Single(
            spec.Blocks,
            block =>
                block.Type.Equals(DocumentBlockTypes.Paragraph, StringComparison.OrdinalIgnoreCase) &&
                block.Text?.Contains("Payment terms", StringComparison.OrdinalIgnoreCase) == true);
        Assert.Equal("justify", flowParagraph.Alignment, StringComparer.OrdinalIgnoreCase);
    }

    [Fact]
    public void Validate_MarkdownTemplateWithInvalidDirective_ReturnsFailure()
    {
        var service = new TemplateRenderService(new StubRenderer(), new InMemoryTemplateFileSystem(Root));

        var result = service.Validate(
            new TemplateValidationOptions(
                TemplateContent: MarkdownTemplateWithInvalidDirective,
                TemplateName: V("templates", "invalid-template.md")));

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, error => error.Contains("left/leftCm", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Validate_MarkdownTemplateWithMissingRowsSource_ReturnsFailure()
    {
        var service = new TemplateRenderService(new StubRenderer(), new InMemoryTemplateFileSystem(Root));

        var result = service.Validate(
            new TemplateValidationOptions(
                TemplateContent: MarkdownTemplateWithMissingRowsSource,
                TemplateName: V("templates", "rows-source.md"),
                Records: ParseJson("""
                    [
                      {
                        "invoiceNo": "INV-MD-002",
                        "items": [{ "description": "Widget" }]
                      }
                    ]
                    """)));

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, error => error.Contains("unknownRows", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Validate_SbnTemplate_ReturnsUnsupportedFormat()
    {
        var service = new TemplateRenderService(new StubRenderer(), new InMemoryTemplateFileSystem(Root));

        var result = service.Validate(
            new TemplateValidationOptions(
                TemplateContent: "{ \"blocks\": [] }",
                TemplateName: V("templates", "legacy.sbn"),
                Records: ParseJson("[{\"id\":1}]")));

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, error => error.Contains("Only Markdown templates", StringComparison.OrdinalIgnoreCase));
    }

    private static string V(params string[] parts) => Path.Combine([Root, .. parts]);

    private static JsonElement ParseJson(string json)
    {
        using var document = JsonDocument.Parse(json);
        return document.RootElement.Clone();
    }
}
