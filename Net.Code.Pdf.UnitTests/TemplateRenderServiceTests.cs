using System.Text;
using System.Text.Json;
using Net.Code.Pdf.Templating.Abstractions;
using Net.Code.Pdf.Templating.IO;
using Net.Code.Pdf.Templating.Models;
using Net.Code.Pdf.Templating.Rendering;
using Net.Code.Pdf.Templating.Services;

namespace Net.Code.Pdf.UnitTests;

public class TemplateRenderServiceTests
{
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

        :::image path="logo.bmp" width=2.8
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

        :::image path="logo.bmp" width=2.0 italic=true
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
        var fileSystem = new InMemoryTemplateFileSystem(@"C:\virtual");
        var service = new TemplateRenderService(renderer, fileSystem);

        var outputPath = @"C:\virtual\out\invoice.pdf";
        var result = service.Render(
            new RenderOptions(
                TemplateContent: InvoiceMarkdownTemplate,
                TemplateName: @"C:\virtual\templates\invoice.md",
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
                OutputPath: outputPath));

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
        var fileSystem = new InMemoryTemplateFileSystem(@"C:\virtual");
        var service = new TemplateRenderService(renderer, fileSystem);

        var result = service.Render(
            new RenderOptions(
                TemplateContent: InvoiceMarkdownTemplate,
                TemplateName: @"C:\virtual\templates\invoice.md",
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
                OutputPath: @"C:\virtual\out",
                NamePattern: "{invoiceNo}.pdf"));

        Assert.Equal(2, result.WrittenFiles.Count);
        Assert.Contains(fileSystem.NormalizePath(@"C:\virtual\out\INV-1001.pdf"), result.WrittenFiles);
        Assert.Contains(fileSystem.NormalizePath(@"C:\virtual\out\INV-1002.pdf"), result.WrittenFiles);
        Assert.Equal(2, renderer.RenderCalls.Count);
        Assert.All(result.WrittenFiles, file => Assert.True(fileSystem.FileExists(file)));
    }

    [Fact]
    public void Render_MultipleRecords_InvalidLaterRecord_WritesNoFiles()
    {
        var renderer = new StubRenderer();
        var fileSystem = new InMemoryTemplateFileSystem(@"C:\virtual");
        var service = new TemplateRenderService(renderer, fileSystem);

        var exception = Assert.Throws<InvalidOperationException>(() => service.Render(
            new RenderOptions(
                TemplateContent: InvoiceMarkdownTemplate,
                TemplateName: @"C:\virtual\templates\invoice.md",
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
                OutputPath: @"C:\virtual\out",
                NamePattern: "{invoiceNo}.pdf")));

        Assert.Contains("record 2", exception.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Empty(renderer.RenderCalls);
        Assert.False(fileSystem.FileExists(@"C:\virtual\out\INV-1001.pdf"));
    }

    [Fact]
    public void Render_RendererFails_LeavesNoPartialFile()
    {
        var fileSystem = new InMemoryTemplateFileSystem(@"C:\virtual");
        var service = new TemplateRenderService(new ThrowingRenderer(), fileSystem);

        Assert.Throws<InvalidOperationException>(() => service.Render(
            new RenderOptions(
                TemplateContent: InvoiceMarkdownTemplate,
                TemplateName: @"C:\virtual\templates\invoice.md",
                Records: ParseJson("""
                    [
                      {
                        "invoiceNo": "INV-1001",
                        "items": [{ "description": "A", "quantity": 1, "unitPrice": 10.0, "taxRate": 21 }],
                        "notes": "Row 1"
                      }
                    ]
                    """),
                OutputPath: @"C:\virtual\out\invoice.pdf")));

        Assert.False(fileSystem.FileExists(@"C:\virtual\out\invoice.pdf"));
    }

    [Fact]
    public void Render_MultipleRecords_WithoutNamePattern_Throws()
    {
        var service = new TemplateRenderService(new StubRenderer(), new InMemoryTemplateFileSystem(@"C:\virtual"));

        var exception = Assert.Throws<ArgumentException>(
            () => service.Render(
                new RenderOptions(
                    TemplateContent: InvoiceMarkdownTemplate,
                    TemplateName: @"C:\virtual\templates\invoice.md",
                    Records: ParseJson("""
                        [
                          { "invoiceNo": "INV-001", "items": [{ "description": "X", "quantity": 1, "unitPrice": 1, "taxRate": 21 }], "notes": "N1" },
                          { "invoiceNo": "INV-002", "items": [{ "description": "Y", "quantity": 1, "unitPrice": 1, "taxRate": 21 }], "notes": "N2" }
                        ]
                        """),
                    OutputPath: @"C:\virtual\output")));

        Assert.Contains("Name pattern", exception.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Validate_InvalidTemplate_ReturnsFailure()
    {
        var service = new TemplateRenderService(new StubRenderer(), new InMemoryTemplateFileSystem(@"C:\virtual"));

        var result = service.Validate(
            new TemplateValidationOptions(
                TemplateContent: ":::if condition=\"x\"",
                TemplateName: @"C:\virtual\templates\broken.md",
                Records: ParseJson("[{\"id\":1}]")));

        Assert.False(result.IsValid);
        Assert.NotEmpty(result.Errors);
    }

    [Fact]
    public void Validate_NonArrayPayload_ReturnsFailure()
    {
        var service = new TemplateRenderService(new StubRenderer(), new InMemoryTemplateFileSystem(@"C:\virtual"));

        var result = service.Validate(
            new TemplateValidationOptions(
                TemplateContent: InvoiceMarkdownTemplate,
                TemplateName: @"C:\virtual\templates\invoice.md",
                Records: ParseJson("{\"invoiceNo\":\"INV-001\"}")));

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, error => error.Contains("JSON array", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Render_TemplateWithImage_WritesPdfWithoutDiskIo()
    {
        var renderer = new StubRenderer();
        var fileSystem = new InMemoryTemplateFileSystem(@"C:\virtual");
        fileSystem.SeedFile(@"C:\virtual\templates\logo.bmp");

        var service = new TemplateRenderService(renderer, fileSystem);
        var templatePath = @"C:\virtual\templates\document.md";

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
                OutputPath: @"C:\virtual\out\document-with-image.pdf"));

        Assert.Single(result.WrittenFiles);
        Assert.Single(renderer.RenderCalls);
        Assert.Equal(fileSystem.NormalizePath(@"C:\virtual\templates"), renderer.RenderCalls[0].AssetBaseDirectory);
        Assert.True(fileSystem.FileExists(result.WrittenFiles[0]));
    }

    [Fact]
    public void Validate_TemplateWithMissingImage_ReturnsFailure()
    {
        var service = new TemplateRenderService(new StubRenderer(), new InMemoryTemplateFileSystem(@"C:\virtual"));

        var result = service.Validate(
            new TemplateValidationOptions(
                TemplateContent: InvoiceMarkdownTemplateWithImage,
                TemplateName: @"C:\virtual\templates\document.md",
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
        var service = new TemplateRenderService(new StubRenderer(), new InMemoryTemplateFileSystem(@"C:\virtual"));
        var result = service.Validate(
            new TemplateValidationOptions(
                TemplateContent: MarkdownTemplateWithInvalidDocumentSpec,
                TemplateName: @"C:\virtual\templates\invalid.md",
                Records: ParseJson("[{\"items\":[{\"value\":\"1\"}]}]")));

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, error => error.Contains("theme.accentColor", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(result.Errors, error => error.Contains("align", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Validate_PositionedParagraphWithoutWidth_ReturnsFailure()
    {
        var service = new TemplateRenderService(new StubRenderer(), new InMemoryTemplateFileSystem(@"C:\virtual"));
        var result = service.Validate(
            new TemplateValidationOptions(
                TemplateContent: PositionedParagraphWithoutWidthTemplate,
                TemplateName: @"C:\virtual\templates\positioned.md",
                Records: ParseJson("[{\"id\":1}]")));

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, error => error.Contains("widthCm", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Validate_PositionedParagraphWithMissingTop_ReturnsFailure()
    {
        var service = new TemplateRenderService(new StubRenderer(), new InMemoryTemplateFileSystem(@"C:\virtual"));
        var result = service.Validate(
            new TemplateValidationOptions(
                TemplateContent: PositionedParagraphWithMissingTopTemplate,
                TemplateName: @"C:\virtual\templates\positioned.md",
                Records: ParseJson("[{\"id\":1}]")));

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, error => error.Contains("leftCm", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(result.Errors, error => error.Contains("topCm", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Validate_ParagraphWithInvalidFontSize_ReturnsFailure()
    {
        var service = new TemplateRenderService(new StubRenderer(), new InMemoryTemplateFileSystem(@"C:\virtual"));
        var result = service.Validate(
            new TemplateValidationOptions(
                TemplateContent: ParagraphWithInvalidFontSizeTemplate,
                TemplateName: @"C:\virtual\templates\font.md",
                Records: ParseJson("[{\"id\":1}]")));

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, error => error.Contains("fontSize", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Validate_ParagraphWithJustifyAlignment_IsValid()
    {
        var service = new TemplateRenderService(new StubRenderer(), new InMemoryTemplateFileSystem(@"C:\virtual"));
        var result = service.Validate(
            new TemplateValidationOptions(
                TemplateContent: ParagraphWithJustifyAlignmentTemplate,
                TemplateName: @"C:\virtual\templates\justify.md",
                Records: ParseJson("[{\"id\":1}]")));

        Assert.True(result.IsValid);
    }

    [Fact]
    public void Validate_ParagraphWithItalic_IsValid()
    {
        var service = new TemplateRenderService(new StubRenderer(), new InMemoryTemplateFileSystem(@"C:\virtual"));
        var result = service.Validate(
            new TemplateValidationOptions(
                TemplateContent: ParagraphWithItalicTemplate,
                TemplateName: @"C:\virtual\templates\italic.md",
                Records: ParseJson("[{\"id\":1}]")));

        Assert.True(result.IsValid);
    }

    [Fact]
    public void Validate_ImageWithItalic_ReturnsFailure()
    {
        var service = new TemplateRenderService(new StubRenderer(), new InMemoryTemplateFileSystem(@"C:\virtual"));
        var result = service.Validate(
            new TemplateValidationOptions(
                TemplateContent: ImageWithItalicTemplate,
                TemplateName: @"C:\virtual\templates\image.md",
                Records: ParseJson("[{\"id\":1}]")));

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, error => error.Contains("does not support attribute 'italic'", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Render_MarkdownTemplate_WritesPdfWithoutDiskIo()
    {
        var renderer = new StubRenderer();
        var fileSystem = new InMemoryTemplateFileSystem(@"C:\virtual");
        var service = new TemplateRenderService(renderer, fileSystem);

        var result = service.Render(
            new RenderOptions(
                TemplateContent: MarkdownTemplate,
                TemplateName: @"C:\virtual\templates\invoice.md",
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
                OutputPath: @"C:\virtual\out\invoice.md.pdf"));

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
        var service = new TemplateRenderService(new StubRenderer(), new InMemoryTemplateFileSystem(@"C:\virtual"));

        var result = service.Validate(
            new TemplateValidationOptions(
                TemplateContent: MarkdownTemplateWithInvalidDirective,
                TemplateName: @"C:\virtual\templates\invalid-template.md"));

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, error => error.Contains("left/leftCm", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Validate_MarkdownTemplateWithMissingRowsSource_ReturnsFailure()
    {
        var service = new TemplateRenderService(new StubRenderer(), new InMemoryTemplateFileSystem(@"C:\virtual"));

        var result = service.Validate(
            new TemplateValidationOptions(
                TemplateContent: MarkdownTemplateWithMissingRowsSource,
                TemplateName: @"C:\virtual\templates\rows-source.md",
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
        var service = new TemplateRenderService(new StubRenderer(), new InMemoryTemplateFileSystem(@"C:\virtual"));

        var result = service.Validate(
            new TemplateValidationOptions(
                TemplateContent: "{ \"blocks\": [] }",
                TemplateName: @"C:\virtual\templates\legacy.sbn",
                Records: ParseJson("[{\"id\":1}]")));

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, error => error.Contains("Only Markdown templates", StringComparison.OrdinalIgnoreCase));
    }

    private static JsonElement ParseJson(string json)
    {
        using var document = JsonDocument.Parse(json);
        return document.RootElement.Clone();
    }

    private sealed class StubRenderer : IDocumentTemplateRenderer
    {
        public List<RenderCall> RenderCalls { get; } = [];

        public void Render(DocumentTemplateSpec spec, Stream output, string? assetBaseDirectory = null)
        {
            RenderCalls.Add(new RenderCall(spec, assetBaseDirectory));
            var bytes = Encoding.ASCII.GetBytes("%PDF-STUB");
            output.Write(bytes, 0, bytes.Length);
        }
    }

    private sealed class ThrowingRenderer : IDocumentTemplateRenderer
    {
        public void Render(DocumentTemplateSpec spec, Stream output, string? assetBaseDirectory = null)
        {
            output.Write(Encoding.ASCII.GetBytes("%PDF-PARTIAL"));
            throw new InvalidOperationException("Renderer failed.");
        }
    }

    private sealed record RenderCall(DocumentTemplateSpec Spec, string? AssetBaseDirectory);

    private sealed class InMemoryTemplateFileSystem : ITemplateFileSystem
    {
        private readonly Dictionary<string, byte[]> _files = new(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _directories = new(StringComparer.OrdinalIgnoreCase);

        public InMemoryTemplateFileSystem(string currentDirectory)
        {
            CurrentDirectory = NormalizePath(currentDirectory);
            CreateDirectory(CurrentDirectory);
        }

        public string CurrentDirectory { get; }

        public string GetFullPath(string path) => NormalizePath(path);

        public string? GetDirectoryName(string path) => Path.GetDirectoryName(path);

        public bool FileExists(string path) => _files.ContainsKey(NormalizePath(path));

        public bool DirectoryExists(string path) => _directories.Contains(NormalizePath(path));

        public void CreateDirectory(string path)
        {
            var normalized = NormalizePath(path);
            var current = normalized;

            while (!string.IsNullOrWhiteSpace(current) && _directories.Add(current))
            {
                current = Path.GetDirectoryName(current) ?? string.Empty;
            }
        }

        public Stream OpenWrite(string path)
        {
            var normalized = NormalizePath(path);
            var directory = Path.GetDirectoryName(normalized);

            if (!string.IsNullOrWhiteSpace(directory))
            {
                CreateDirectory(directory);
            }

            return new CapturingMemoryStream(bytes => _files[normalized] = bytes);
        }

        public void DeleteFile(string path) => _files.Remove(NormalizePath(path));

        public byte[] ReadFile(string path) => _files[NormalizePath(path)];

        public void SeedFile(string path, byte[]? bytes = null)
        {
            var normalized = NormalizePath(path);
            var directory = Path.GetDirectoryName(normalized);

            if (!string.IsNullOrWhiteSpace(directory))
            {
                CreateDirectory(directory);
            }

            _files[normalized] = bytes ?? [];
        }

        public string NormalizePath(string path)
        {
            if (Path.IsPathRooted(path))
            {
                return Path.GetFullPath(path);
            }

            return Path.GetFullPath(path, CurrentDirectory);
        }

        private sealed class CapturingMemoryStream(Action<byte[]> onDispose) : MemoryStream
        {
            protected override void Dispose(bool disposing)
            {
                if (disposing)
                {
                    onDispose(ToArray());
                }

                base.Dispose(disposing);
            }
        }
    }
}
