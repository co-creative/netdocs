using System.Text;
using System.Text.Json;
using Net.Code.Pdf.Templating;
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
          margins: [1.8, 1.8, 1.8, 1.8]
        theme:
          fontName: "Arial"
          fontSize: 10
          accentColor: "#11558F"
          footerText: "Contoso Ltd"
        styles:
          paragraph:
            alignment: justify
        ---

        # Invoice {{ invoiceNo }}

        :::table rowsFrom=items zebra=true widths="8.5 2 3 2"
        | Description | Qty | Unit | Tax % |
        |:---|---:|---:|---:|
        | {{ description }} | {{ quantity }} | {{ unitPrice }} | {{ taxRate }} |
        :::

        :::spacer height=0.4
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

        :::table rowsFrom=items widths="10 5"
        | Description | Amount |
        |:---|---:|
        | {{ description }} | {{ unitPrice }} |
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
          margins: [1.8, 1.8, 1.8, 1.8]
        theme:
          fontName: "Arial"
          fontSize: 10
          accentColor: "#11558F"
          footerText: "Contoso Ltd"
        styles:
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

        :::table rowsFrom=items zebra=true widths="8.5 2"
        | Description | Qty |
        |:---|---:|
        | {{ description }} | {{ quantity }} |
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

        :::table rowsFrom=unknownRows widths="8.5"
        | Description |
        |:---|
        | {{ description }} |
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

    [Test]
    public async Task Render_ReadsAnImageOfTheTemplateOncePerRun()
    {
        var fileSystem = new InMemoryTemplateFileSystem(V());
        fileSystem.SeedFile(V("templates", "logo.png"), TestPng.Build(4, 4, 8, 0, (x, y) => (x + y) * 30));
        fileSystem.SeedFile(V("templates", "a.png"), TestPng.Build(4, 4, 8, 0, (x, y) => x * 30));
        fileSystem.SeedFile(V("templates", "b.png"), TestPng.Build(4, 4, 8, 0, (x, y) => y * 30));
        const string content = ":::image path=\"logo.png\" width=2\n:::\n\n:::image path=\"{{ photo }}\" width=2\n:::\n\n{{ id }}";
        RenderOptions Options(string records, string output, string? names) =>
            new(content, V("templates", "doc.md"), ParseJson(records), V(output), names);

        new TemplateRenderService(fileSystem).Render(
            Options("""[{ "id": "1", "photo": "a.png" }, { "id": "2", "photo": "b.png" }, { "id": "3", "photo": "a.png" }]""", "run", "{id}.pdf"),
            TestContext.Current!.Execution.CancellationToken);

        await Assert.That(fileSystem.Opened.Count(name => name == "logo.png")).IsEqualTo(1);

        // The same bytes as a run of its own.
        new TemplateRenderService(fileSystem).Render(Options("""[{ "id": "2", "photo": "b.png" }]""", "alone.pdf", names: null), TestContext.Current!.Execution.CancellationToken);
        await Assert.That(Bytes(V("run", "2.pdf")).AsSpan().SequenceEqual(Bytes(V("alone.pdf")))).IsTrue();

        byte[] Bytes(string path)
        {
            using var stream = fileSystem.OpenRead(path);
            using var buffer = new MemoryStream();
            stream.CopyTo(buffer);
            return buffer.ToArray();
        }
    }

    [Test]
    public async Task Render_SingleRecord_WritesOnePdfWithoutDiskIo()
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
                OutputPath: outputPath), TestContext.Current!.Execution.CancellationToken);

        await Assert.That(result.WrittenFiles).HasSingleItem();
        await Assert.That(result.WrittenFiles[0]).IsEqualTo(fileSystem.NormalizePath(outputPath));
        await Assert.That(renderer.RenderCalls).HasSingleItem();
        await Assert.That(fileSystem.FileExists(result.WrittenFiles[0])).IsTrue();
        await Assert.That(Encoding.ASCII.GetString(fileSystem.ReadFile(result.WrittenFiles[0]))).IsEqualTo("%PDF-STUB");
    }

    [Test]
    public async Task Render_MultipleRecords_WritesOnePdfPerEntryWithoutDiskIo()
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
                NamePattern: "{invoiceNo}.pdf"), TestContext.Current!.Execution.CancellationToken);

        await Assert.That(result.WrittenFiles.Count).IsEqualTo(2);
        await Assert.That(result.WrittenFiles).Contains(fileSystem.NormalizePath(V("out", "INV-1001.pdf")));
        await Assert.That(result.WrittenFiles).Contains(fileSystem.NormalizePath(V("out", "INV-1002.pdf")));
        await Assert.That(renderer.RenderCalls.Count).IsEqualTo(2);
        foreach (var file in result.WrittenFiles)
        {
            await Assert.That(fileSystem.FileExists(file)).IsTrue();
        }
    }

    [Test]
    public async Task Render_NonObjectRecord_ThrowsDocumentTemplateExceptionNamingTheRecord()
    {
        var renderer = new StubRenderer();
        var fileSystem = new InMemoryTemplateFileSystem(Root);
        var service = new TemplateRenderService(renderer, fileSystem);
        var templateName = V("templates", "invoice.md");

        var exception = Assert.ThrowsExactly<DocumentTemplateException>(() => service.Render(
            new RenderOptions(
                TemplateContent: InvoiceMarkdownTemplate,
                TemplateName: templateName,
                Records: ParseJson("""[{ "invoiceNo": "INV-1001" }, 42]"""),
                OutputPath: V("out"),
                NamePattern: "{invoiceNo}.pdf"), TestContext.Current!.Execution.CancellationToken));

        await Assert.That(exception.Record).IsEqualTo("2");
        await Assert.That(exception.TemplateName).IsEqualTo(templateName);
        await Assert.That(exception.Message).Contains("must be a JSON object", StringComparison.Ordinal);
        await Assert.That(exception.Message).Contains("for record 2", StringComparison.Ordinal);
        await Assert.That(exception.Message).DoesNotContain("Parameter", StringComparison.Ordinal);
        await Assert.That(renderer.RenderCalls).IsEmpty();
    }

    [Test]
    public async Task Render_EmptyPayload_ThrowsDocumentTemplateException()
    {
        var service = new TemplateRenderService(new StubRenderer(), new InMemoryTemplateFileSystem(Root));

        var exception = Assert.ThrowsExactly<DocumentTemplateException>(() => service.Render(
            new RenderOptions(InvoiceMarkdownTemplate, V("templates", "invoice.md"), ParseJson("[]"), V("out", "a.pdf")),
            TestContext.Current!.Execution.CancellationToken));

        Assert.Null(exception.Record);
        await Assert.That(exception.Message).Contains("at least one record", StringComparison.Ordinal);
    }

    [Test]
    public async Task Render_InvalidTemplate_ThrowsDocumentTemplateExceptionWithTheLine()
    {
        var service = new TemplateRenderService(new StubRenderer(), new InMemoryTemplateFileSystem(Root));

        var exception = Assert.ThrowsExactly<DocumentTemplateException>(() => service.Render(
            new RenderOptions("Intro\n\n::: unknown\n:::\n", V("templates", "broken.md"), ParseJson("[{}]"), V("out", "a.pdf")),
            TestContext.Current!.Execution.CancellationToken));

        await Assert.That(exception.Line).IsEqualTo(3);
        Assert.Null(exception.Record);
    }

    [Test]
    public async Task Render_MultipleRecords_InvalidLaterRecord_WritesNoFiles()
    {
        var renderer = new StubRenderer();
        var fileSystem = new InMemoryTemplateFileSystem(Root);
        var service = new TemplateRenderService(renderer, fileSystem);

        var exception = Assert.ThrowsExactly<DocumentTemplateException>(() => service.Render(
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
                NamePattern: "{invoiceNo}.pdf"), TestContext.Current!.Execution.CancellationToken));

        await Assert.That(exception.Message).Contains("record 2", StringComparison.OrdinalIgnoreCase);
        await Assert.That(exception.Record).IsEqualTo("2");
        await Assert.That(exception.Line).IsEqualTo(18);
        await Assert.That(renderer.RenderCalls).IsEmpty();
        await Assert.That(fileSystem.FileExists(V("out", "INV-1001.pdf"))).IsFalse();
    }

    [Test]
    public async Task Render_RendererFails_LeavesNoPartialFile()
    {
        var fileSystem = new InMemoryTemplateFileSystem(Root);
        var service = new TemplateRenderService(new ThrowingRenderer(), fileSystem);

        Assert.ThrowsExactly<InvalidOperationException>(() => service.Render(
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
                OutputPath: V("out", "invoice.pdf")), TestContext.Current!.Execution.CancellationToken));

        await Assert.That(fileSystem.FileExists(V("out", "invoice.pdf"))).IsFalse();
        await Assert.That(fileSystem.Files).DoesNotContain(f => f.EndsWith(".tmp", StringComparison.Ordinal));
    }

    [Test]
    public async Task Render_RendererFailsWithForce_KeepsTheExistingOutput()
    {
        var fileSystem = new InMemoryTemplateFileSystem(Root);
        var existing = "%PDF-EXISTING"u8.ToArray();
        fileSystem.SeedFile(V("out", "invoice.pdf"), existing);
        var service = new TemplateRenderService(new ThrowingRenderer(), fileSystem);

        var exception = Assert.ThrowsExactly<InvalidOperationException>(() => service.Render(
            new RenderOptions(
                TemplateContent: InvoiceMarkdownTemplate,
                TemplateName: V("templates", "invoice.md"),
                Records: ParseJson("""[{ "invoiceNo": "INV-1001", "items": [{ "description": "A", "quantity": 1, "unitPrice": 10.0, "taxRate": 21 }], "notes": "Row 1" }]"""),
                OutputPath: V("out", "invoice.pdf"),
                Force: true), TestContext.Current!.Execution.CancellationToken));

        await Assert.That(exception.Message).IsEqualTo("Renderer failed.");
        await Assert.That(fileSystem.ReadFile(V("out", "invoice.pdf"))).IsEquivalentTo(existing, CollectionOrdering.Matching);
        await Assert.That(fileSystem.Files.Where(f => f.StartsWith(V("out"), StringComparison.OrdinalIgnoreCase))).IsEquivalentTo([V("out", "invoice.pdf")], CollectionOrdering.Matching);
    }

    [Test]
    public async Task Render_BatchFailsOnALaterRecord_WritesNothingOfTheBatchAndKeepsExistingOutputs()
    {
        var fileSystem = new InMemoryTemplateFileSystem(Root);
        var existing = "%PDF-EXISTING"u8.ToArray();
        fileSystem.SeedFile(V("out", "INV-1001.pdf"), existing);
        var service = new TemplateRenderService(new FailingOnCallRenderer(failingCall: 2), fileSystem);

        var exception = Assert.ThrowsExactly<InvalidOperationException>(() => service.Render(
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
                Force: true), TestContext.Current!.Execution.CancellationToken));

        await Assert.That(exception.Message).IsEqualTo("Renderer failed on call 2.");

        // The first record rendered fine, but the batch failed: its existing output is kept, nothing else written.
        await Assert.That(fileSystem.ReadFile(V("out", "INV-1001.pdf"))).IsEquivalentTo(existing, CollectionOrdering.Matching);
        await Assert.That(fileSystem.Files.Where(f => f.StartsWith(V("out"), StringComparison.OrdinalIgnoreCase))).IsEquivalentTo([V("out", "INV-1001.pdf")], CollectionOrdering.Matching);
    }

    [Test]
    public async Task Render_Batch_MovesEveryFileIntoPlaceAndLeavesNoTemporaryFiles()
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
                Force: true), TestContext.Current!.Execution.CancellationToken);

        await Assert.That(result.WrittenFiles.Count).IsEqualTo(2);
        await Assert.That(fileSystem.Files.Where(f => f.StartsWith(V("out"), StringComparison.OrdinalIgnoreCase)).Order()).IsEquivalentTo([V("out", "INV-1001.pdf"), V("out", "INV-1002.pdf")], CollectionOrdering.Matching);
        foreach (var f in result.WrittenFiles)
        {
            await Assert.That(fileSystem.ReadFile(f)).IsEquivalentTo("%PDF-STUB"u8.ToArray(), CollectionOrdering.Matching);
        }
    }

    [Test]
    public async Task Render_OutputCreatedDuringRenderWithoutForce_FailsAndKeepsThatFile()
    {
        var fileSystem = new InMemoryTemplateFileSystem(Root);
        var other = "%PDF-OTHER"u8.ToArray();
        var output = V("out", "invoice.pdf");
        var service = new TemplateRenderService(new CallbackRenderer(() => fileSystem.SeedFile(output, other)), fileSystem);

        var exception = Assert.ThrowsExactly<IOException>(() => service.Render(
            new RenderOptions(
                TemplateContent: InvoiceMarkdownTemplate,
                TemplateName: V("templates", "invoice.md"),
                Records: ParseJson("""[{ "invoiceNo": "INV-1001", "items": [{ "description": "A", "quantity": 1, "unitPrice": 10.0, "taxRate": 21 }], "notes": "Row 1" }]"""),
                OutputPath: output), TestContext.Current!.Execution.CancellationToken));

        await Assert.That(exception.Message).Contains("--force", StringComparison.Ordinal);
        await Assert.That(fileSystem.ReadFile(output)).IsEquivalentTo(other, CollectionOrdering.Matching);
        await Assert.That(fileSystem.Files.Where(f => f.StartsWith(V("out"), StringComparison.OrdinalIgnoreCase))).IsEquivalentTo([output], CollectionOrdering.Matching);
    }

    [Test]
    public async Task Render_OutputCreatedDuringRenderWithForce_ReplacesThatFile()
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
                Force: true), TestContext.Current!.Execution.CancellationToken);

        await Assert.That(fileSystem.ReadFile(output)).IsEquivalentTo("%PDF-STUB"u8.ToArray(), CollectionOrdering.Matching);
        await Assert.That(fileSystem.Files.Where(f => f.StartsWith(V("out"), StringComparison.OrdinalIgnoreCase))).IsEquivalentTo([output], CollectionOrdering.Matching);
    }

    [Test]
    public async Task Render_CancelledBeforeStart_ThrowsAndWritesNothing()
    {
        using var scope = new TempDirectory();
        var outputDirectory = Path.Combine(scope.Path, "out");
        var service = new TemplateRenderService();

        Assert.Throws<OperationCanceledException>(() => service.Render(
            new RenderOptions(
                TemplateContent: InvoiceMarkdownTemplate,
                TemplateName: Path.Combine(scope.Path, "invoice.md"),
                Records: ParseJson("""[{ "invoiceNo": "INV-1001", "items": [{ "description": "A", "quantity": 1, "unitPrice": 10.0, "taxRate": 21 }], "notes": "Row 1" }]"""),
                OutputPath: Path.Combine(outputDirectory, "invoice.pdf")),
            new CancellationToken(canceled: true)));

        await Assert.That(Directory.GetFileSystemEntries(scope.Path)).IsEmpty();
    }

    [Test]
    public async Task Render_CancelledDuringABatch_StopsAndRemovesTemporaryFilesAndCreatedDirectories()
    {
        var fileSystem = new InMemoryTemplateFileSystem(Root);
        using var cancellation = new CancellationTokenSource();
        var renderer = new CallbackRenderer(cancellation.Cancel);
        var service = new TemplateRenderService(renderer, fileSystem);

        Assert.Throws<OperationCanceledException>(() => service.Render(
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

        await Assert.That(fileSystem.Files).DoesNotContain(f => f.StartsWith(V("out"), StringComparison.OrdinalIgnoreCase));
        await Assert.That(fileSystem.DirectoryExists(V("out"))).IsFalse();
    }

    [Test]
    public async Task Render_RendererFailsWithForceOnDisk_KeepsTheExistingFileAndLeavesNoTemporaryFile()
    {
        using var scope = new TempDirectory();
        var output = Path.Combine(scope.Path, "invoice.pdf");
        File.WriteAllText(output, "existing");
        var service = new TemplateRenderService(new ThrowingRenderer(), new TemplateFileSystem());

        var exception = Assert.ThrowsExactly<InvalidOperationException>(() => service.Render(
            new RenderOptions(
                TemplateContent: InvoiceMarkdownTemplate,
                TemplateName: Path.Combine(scope.Path, "invoice.md"),
                Records: ParseJson("""[{ "invoiceNo": "INV-1001", "items": [{ "description": "A", "quantity": 1, "unitPrice": 10.0, "taxRate": 21 }], "notes": "Row 1" }]"""),
                OutputPath: output,
                Force: true), TestContext.Current!.Execution.CancellationToken));

        await Assert.That(exception.Message).IsEqualTo("Renderer failed.");
        await Assert.That(File.ReadAllText(output)).IsEqualTo("existing");
        await Assert.That(Directory.GetFiles(scope.Path)).IsEquivalentTo([output], CollectionOrdering.Matching);
    }

    [Test]
    public async Task Render_MultipleRecords_WithoutNamePattern_Throws()
    {
        var service = new TemplateRenderService(new StubRenderer(), new InMemoryTemplateFileSystem(Root));

        var exception = Assert.ThrowsExactly<ArgumentException>(() => service.Render(
                new RenderOptions(
                    TemplateContent: InvoiceMarkdownTemplate,
                    TemplateName: V("templates", "invoice.md"),
                    Records: ParseJson("""
                        [
                          { "invoiceNo": "INV-001", "items": [{ "description": "X", "quantity": 1, "unitPrice": 1, "taxRate": 21 }], "notes": "N1" },
                          { "invoiceNo": "INV-002", "items": [{ "description": "Y", "quantity": 1, "unitPrice": 1, "taxRate": 21 }], "notes": "N2" }
                        ]
                        """),
                    OutputPath: V("output")), TestContext.Current!.Execution.CancellationToken));

        await Assert.That(exception.Message).Contains("Name pattern", StringComparison.OrdinalIgnoreCase);
    }

    [Test]
    public async Task Validate_InvalidTemplate_ReturnsFailure()
    {
        var service = new TemplateRenderService(new StubRenderer(), new InMemoryTemplateFileSystem(Root));

        var result = service.Validate(
            new TemplateValidationOptions(
                TemplateContent: ":::if condition=\"x\"",
                TemplateName: V("templates", "broken.md"),
                Records: ParseJson("[{\"id\":1}]")));

        await Assert.That(result.IsValid).IsFalse();
        await Assert.That(result.Errors).IsNotEmpty();
    }

    [Test]
    public async Task Validate_NonArrayPayload_ReturnsFailure()
    {
        var service = new TemplateRenderService(new StubRenderer(), new InMemoryTemplateFileSystem(Root));

        var result = service.Validate(
            new TemplateValidationOptions(
                TemplateContent: InvoiceMarkdownTemplate,
                TemplateName: V("templates", "invoice.md"),
                Records: ParseJson("{\"invoiceNo\":\"INV-001\"}")));

        await Assert.That(result.IsValid).IsFalse();
        await Assert.That(result.Errors).Contains(error => error.Contains("JSON array", StringComparison.OrdinalIgnoreCase));
    }

    [Test]
    public async Task Render_TemplateWithImage_WritesPdfWithoutDiskIo()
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
                OutputPath: V("out", "document-with-image.pdf")), TestContext.Current!.Execution.CancellationToken);

        await Assert.That(result.WrittenFiles).HasSingleItem();
        await Assert.That(renderer.RenderCalls).HasSingleItem();
        await Assert.That(renderer.RenderCalls[0].AssetBaseDirectory).IsEqualTo(fileSystem.NormalizePath(V("templates")));
        await Assert.That(fileSystem.FileExists(result.WrittenFiles[0])).IsTrue();
    }

    [Test]
    public async Task Validate_TemplateWithMissingImage_ReturnsFailure()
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

        await Assert.That(result.IsValid).IsFalse();
        await Assert.That(result.Errors).Contains(error => error.Contains("blocks[0].imagePath", StringComparison.OrdinalIgnoreCase));
    }

    [Test]
    public async Task Validate_InvalidDocumentSpec_ReturnsFailure()
    {
        var service = new TemplateRenderService(new StubRenderer(), new InMemoryTemplateFileSystem(Root));
        var result = service.Validate(
            new TemplateValidationOptions(
                TemplateContent: MarkdownTemplateWithInvalidDocumentSpec,
                TemplateName: V("templates", "invalid.md"),
                Records: ParseJson("[{\"items\":[{\"value\":\"1\"}]}]")));

        // The theme and block attributes are checked once per template, at parse time, before any record is bound.
        await Assert.That(result.IsValid).IsFalse();
        await Assert.That(result.Errors.Count).IsEqualTo(2);
        await Assert.That(result.Errors).HasSingleItem(error => error.Contains("theme.accentColor", StringComparison.OrdinalIgnoreCase));
        await Assert.That(result.Errors).HasSingleItem(error => error.Contains("paragraph.alignment", StringComparison.OrdinalIgnoreCase));
        foreach (var error in result.Errors)
        {
            await Assert.That(error).DoesNotContain("record", StringComparison.OrdinalIgnoreCase);
        }
    }

    [Test]
    public async Task InvalidBlockAttribute_InAMultiRecordBatch_IsReportedOnceWithoutARecord()
    {
        const string template = """
            Intro {{ name }}

            :::if condition="name"
            :::paragraph alignment=sideways fontSize=0
            This paragraph has invalid attributes.
            :::
            :::

            :::image path="logo.png" width=0
            :::
            """;
        var renderer = new StubRenderer();
        var service = new TemplateRenderService(renderer, new InMemoryTemplateFileSystem(Root));
        var records = ParseJson("""[{ "name": "a", "lines": [] }, { "name": "b", "lines": [] }, { "name": "c", "lines": [] }]""");

        var validation = service.Validate(new TemplateValidationOptions(template, V("templates", "t.md"), records));
        var exception = Assert.ThrowsExactly<DocumentTemplateException>(() => service.Render(
            new RenderOptions(template, V("templates", "t.md"), records, V("out"), "{name}.pdf"),
            TestContext.Current!.Execution.CancellationToken));

        await Assert.That(validation.IsValid).IsFalse();
        await Assert.That(validation.Errors.Count).IsEqualTo(3);
        await Assert.That(validation.Errors).HasSingleItem(error => error.Contains("paragraph.alignment", StringComparison.Ordinal) &&
            error.Contains("at line 4", StringComparison.Ordinal));
        await Assert.That(validation.Errors).HasSingleItem(error => error.Contains("paragraph.fontSize", StringComparison.Ordinal));
        await Assert.That(validation.Errors).HasSingleItem(error => error.Contains("image.width", StringComparison.Ordinal) &&
            error.Contains("at line 9", StringComparison.Ordinal));
        foreach (var error in validation.Errors)
        {
            await Assert.That(error).DoesNotContain("record", StringComparison.OrdinalIgnoreCase);
        }
        Assert.Null(exception.Record);
        await Assert.That(exception.Line).IsEqualTo(4);
        await Assert.That(renderer.RenderCalls).IsEmpty();
    }

    [Test]
    public async Task InvalidDefaultParagraphAlignment_IsReportedOnceAtItsFrontMatterLine()
    {
        const string template = """
            ---
            styles:
              paragraph:
                alignment: sideways
            ---

            One {{ name }}

            Two
            """;
        var service = new TemplateRenderService(new StubRenderer(), new InMemoryTemplateFileSystem(Root));

        var validation = service.Validate(new TemplateValidationOptions(
            template, V("templates", "t.md"), ParseJson("""[{ "name": "a" }, { "name": "b" }]""")));

        var error = await Assert.That(validation.Errors).HasSingleItem();
        await Assert.That(error).Contains("styles.paragraph.alignment", StringComparison.Ordinal);
        await Assert.That(error).Contains("at line 4", StringComparison.Ordinal);
    }

    [Test]
    public async Task TemplateLevelError_InAMultiRecordBatch_IsReportedOnceWithoutARecord()
    {
        const string template = """
            ---
            page:
              marginLeft: -3
            theme:
              accentColor: "not-a-color"
            ---

            Hello {{ name }}
            """;
        var renderer = new StubRenderer();
        var service = new TemplateRenderService(renderer, new InMemoryTemplateFileSystem(Root));
        var records = ParseJson("""[{ "name": "a" }, { "name": "b" }, { "name": "c" }]""");

        var validation = service.Validate(new TemplateValidationOptions(template, V("templates", "t.md"), records));
        var exception = Assert.ThrowsExactly<DocumentTemplateException>(() => service.Render(
            new RenderOptions(template, V("templates", "t.md"), records, V("out"), "{name}.pdf"),
            TestContext.Current!.Execution.CancellationToken));

        await Assert.That(validation.IsValid).IsFalse();
        await Assert.That(validation.Errors.Count).IsEqualTo(2);
        await Assert.That(validation.Errors).HasSingleItem(error => error.Contains("theme.accentColor", StringComparison.Ordinal));
        await Assert.That(validation.Errors).HasSingleItem(error => error.Contains("page.marginLeft", StringComparison.Ordinal));
        foreach (var error in validation.Errors)
        {
            await Assert.That(error).DoesNotContain("record", StringComparison.OrdinalIgnoreCase);
        }
        Assert.Null(exception.Record);
        await Assert.That(exception.Errors.Count).IsEqualTo(2);
        await Assert.That(renderer.RenderCalls).IsEmpty();
    }

    [Test]
    public async Task Validate_PositionedParagraphWithoutWidth_ReturnsFailure()
    {
        var service = new TemplateRenderService(new StubRenderer(), new InMemoryTemplateFileSystem(Root));
        var result = service.Validate(
            new TemplateValidationOptions(
                TemplateContent: PositionedParagraphWithoutWidthTemplate,
                TemplateName: V("templates", "positioned.md"),
                Records: ParseJson("[{\"id\":1}]")));

        await Assert.That(result.IsValid).IsFalse();
        await Assert.That(result.Errors).Contains(error => error.Contains(".width", StringComparison.OrdinalIgnoreCase));
    }

    [Test]
    public async Task Validate_PositionedParagraphWithMissingTop_ReturnsFailure()
    {
        var service = new TemplateRenderService(new StubRenderer(), new InMemoryTemplateFileSystem(Root));
        var result = service.Validate(
            new TemplateValidationOptions(
                TemplateContent: PositionedParagraphWithMissingTopTemplate,
                TemplateName: V("templates", "positioned.md"),
                Records: ParseJson("[{\"id\":1}]")));

        await Assert.That(result.IsValid).IsFalse();
        await Assert.That(result.Errors).Contains(error => error.Contains(".left", StringComparison.OrdinalIgnoreCase));
        await Assert.That(result.Errors).Contains(error => error.Contains(".top", StringComparison.OrdinalIgnoreCase));
    }

    [Test]
    public async Task Validate_ParagraphWithInvalidFontSize_ReturnsFailure()
    {
        var service = new TemplateRenderService(new StubRenderer(), new InMemoryTemplateFileSystem(Root));
        var result = service.Validate(
            new TemplateValidationOptions(
                TemplateContent: ParagraphWithInvalidFontSizeTemplate,
                TemplateName: V("templates", "font.md"),
                Records: ParseJson("[{\"id\":1}]")));

        await Assert.That(result.IsValid).IsFalse();
        await Assert.That(result.Errors).Contains(error => error.Contains("fontSize", StringComparison.OrdinalIgnoreCase));
    }

    [Test]
    public async Task Validate_ParagraphWithJustifyAlignment_IsValid()
    {
        var service = new TemplateRenderService(new StubRenderer(), new InMemoryTemplateFileSystem(Root));
        var result = service.Validate(
            new TemplateValidationOptions(
                TemplateContent: ParagraphWithJustifyAlignmentTemplate,
                TemplateName: V("templates", "justify.md"),
                Records: ParseJson("[{\"id\":1}]")));

        await Assert.That(result.IsValid).IsTrue();
    }

    [Test]
    public async Task Validate_ParagraphWithItalic_IsValid()
    {
        var service = new TemplateRenderService(new StubRenderer(), new InMemoryTemplateFileSystem(Root));
        var result = service.Validate(
            new TemplateValidationOptions(
                TemplateContent: ParagraphWithItalicTemplate,
                TemplateName: V("templates", "italic.md"),
                Records: ParseJson("[{\"id\":1}]")));

        await Assert.That(result.IsValid).IsTrue();
    }

    [Test]
    public async Task Validate_ImageWithItalic_ReturnsFailure()
    {
        var service = new TemplateRenderService(new StubRenderer(), new InMemoryTemplateFileSystem(Root));
        var result = service.Validate(
            new TemplateValidationOptions(
                TemplateContent: ImageWithItalicTemplate,
                TemplateName: V("templates", "image.md"),
                Records: ParseJson("[{\"id\":1}]")));

        await Assert.That(result.IsValid).IsFalse();
        await Assert.That(result.Errors).Contains(error => error.Contains("does not support attribute 'italic'", StringComparison.OrdinalIgnoreCase));
    }

    [Test]
    public async Task Render_MarkdownTemplate_WritesPdfWithoutDiskIo()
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
                OutputPath: V("out", "invoice.md.pdf")), TestContext.Current!.Execution.CancellationToken);

        await Assert.That(result.WrittenFiles).HasSingleItem();
        await Assert.That(renderer.RenderCalls).HasSingleItem();

        var spec = renderer.RenderCalls[0].Spec;
        await Assert.That(spec.DocumentTitle).IsEqualTo("Invoice INV-MD-001");
        await Assert.That(spec.Page?.Size).IsEqualTo("A4");
        await Assert.That(spec.Theme?.FontName).IsEqualTo("Arial");
        await Assert.That(spec.Blocks).Contains(block => block.Type.Equals(DocumentBlockTypes.Heading, StringComparison.OrdinalIgnoreCase));
        await Assert.That(spec.Blocks).Contains(block => block.Type.Equals(DocumentBlockTypes.Table, StringComparison.OrdinalIgnoreCase));

        var table = await Assert.That(spec.Blocks).HasSingleItem(block => block.Type.Equals(DocumentBlockTypes.Table, StringComparison.OrdinalIgnoreCase));
        Assert.NotNull(table.Rows);
        await Assert.That(table.Rows!.Count).IsEqualTo(2);

        await Assert.That(spec.Blocks).HasSingleItem(block =>
                block.Type.Equals(DocumentBlockTypes.Paragraph, StringComparison.OrdinalIgnoreCase) &&
                block.Text?.Contains("Payment terms", StringComparison.OrdinalIgnoreCase) == true);
        await Assert.That(spec.Styles["paragraph"].Alignment).IsEqualTo("justify", StringComparer.OrdinalIgnoreCase);
    }

    [Test]
    public async Task Validate_MarkdownTemplateWithInvalidDirective_ReturnsFailure()
    {
        var service = new TemplateRenderService(new StubRenderer(), new InMemoryTemplateFileSystem(Root));

        var result = service.Validate(
            new TemplateValidationOptions(
                TemplateContent: MarkdownTemplateWithInvalidDirective,
                TemplateName: V("templates", "invalid-template.md")));

        await Assert.That(result.IsValid).IsFalse();
        await Assert.That(result.Errors).Contains(error => error.Contains("left", StringComparison.OrdinalIgnoreCase));
    }

    [Test]
    public async Task Validate_MarkdownTemplateWithMissingRowsSource_ReturnsFailure()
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

        await Assert.That(result.IsValid).IsFalse();
        await Assert.That(result.Errors).Contains(error => error.Contains("unknownRows", StringComparison.OrdinalIgnoreCase));
    }

    [Test]
    public async Task Validate_SbnTemplate_ReturnsUnsupportedFormat()
    {
        var service = new TemplateRenderService(new StubRenderer(), new InMemoryTemplateFileSystem(Root));

        var result = service.Validate(
            new TemplateValidationOptions(
                TemplateContent: "{ \"blocks\": [] }",
                TemplateName: V("templates", "legacy.sbn"),
                Records: ParseJson("[{\"id\":1}]")));

        await Assert.That(result.IsValid).IsFalse();
        await Assert.That(result.Errors).Contains(error => error.Contains("Only Markdown templates", StringComparison.OrdinalIgnoreCase));
    }

    private static string V(params string[] parts) => Path.Combine([Root, .. parts]);

    private static JsonElement ParseJson(string json)
    {
        using var document = JsonDocument.Parse(json);
        return document.RootElement.Clone();
    }
}
