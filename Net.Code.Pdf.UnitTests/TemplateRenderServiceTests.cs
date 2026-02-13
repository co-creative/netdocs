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
    private const string DocumentTemplate = """
        {
          "documentTitle": "Invoice {{ record.invoiceNo }}",
          "theme": {
            "fontName": "Arial",
            "fontSize": 10,
            "accentColor": "#11558F",
            "footerText": "Contoso Ltd"
          },
          "blocks": [
            { "type": "Heading", "text": "Invoice {{ record.invoiceNo }}", "level": 1 },
            {
              "type": "KeyValues",
              "items": [
                { "key": "Issue Date", "value": "{{ record.issueDate }}" },
                { "key": "Due Date", "value": "{{ record.dueDate }}" },
                { "key": "Customer", "value": "{{ record.customer.name }}" }
              ]
            },
            { "type": "Divider" },
            {
              "type": "Table",
              "columns": [
                { "header": "Description", "align": "Left", "widthCm": 8.5 },
                { "header": "Qty", "align": "Right", "widthCm": 2.0 },
                { "header": "Unit", "align": "Right", "widthCm": 3.0 },
                { "header": "Tax %", "align": "Right", "widthCm": 2.0 }
              ],
              "rows": [
                {{ for item in record.items }}
                ["{{ item.description }}", "{{ item.quantity }}", "{{ item.unitPrice }}", "{{ item.taxRate }}"]{{ if !for.last }},{{ end }}
                {{ end }}
              ],
              "zebra": true
            },
            { "type": "Spacer", "spacingCm": 0.4 },
            { "type": "Paragraph", "text": "{{ record.notes }}" }
          ]
        }
        """;

    private const string DocumentTemplateWithImage = """
        {
          "documentTitle": "Invoice {{ record.invoiceNo }}",
          "blocks": [
            { "type": "Image", "imagePath": "logo.bmp", "widthCm": 2.8 },
            { "type": "Heading", "text": "Invoice {{ record.invoiceNo }}", "level": 1 },
            {
              "type": "Table",
              "columns": [
                { "header": "Description", "align": "Left", "widthCm": 10.0 },
                { "header": "Amount", "align": "Right", "widthCm": 5.0 }
              ],
              "rows": [
                {{ for item in record.items }}
                ["{{ item.description }}", "{{ item.unitPrice }}"]{{ if !for.last }},{{ end }}
                {{ end }}
              ]
            }
          ]
        }
        """;

    private const string PositionedParagraphWithoutWidthTemplate = """
        {
          "blocks": [
            {
              "type": "Paragraph",
              "text": "Positioned paragraph",
              "leftCm": 2.0,
              "topCm": 3.0
            }
          ]
        }
        """;

    private const string PositionedParagraphWithMissingTopTemplate = """
        {
          "blocks": [
            {
              "type": "Paragraph",
              "text": "Positioned paragraph",
              "leftCm": 2.0,
              "widthCm": 8.0
            }
          ]
        }
        """;

    private const string ParagraphWithInvalidFontSizeTemplate = """
        {
          "blocks": [
            {
              "type": "Paragraph",
              "text": "Invalid font size",
              "fontSize": 0
            }
          ]
        }
        """;

    private const string ParagraphWithJustifyAlignmentTemplate = """
        {
          "blocks": [
            {
              "type": "Paragraph",
              "text": "Justified text",
              "alignment": "Justify"
            }
          ]
        }
        """;

    private const string ParagraphWithItalicTemplate = """
        {
          "blocks": [
            {
              "type": "Paragraph",
              "text": "Italic text",
              "italic": true
            }
          ]
        }
        """;

    private const string ImageWithItalicTemplate = """
        {
          "blocks": [
            {
              "type": "Image",
              "imagePath": "logo.bmp",
              "widthCm": 2.0,
              "italic": true
            }
          ]
        }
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
                TemplateContent: DocumentTemplate,
                TemplateName: "inline-template",
                Records: ParseJson("""
                    [
                      {
                        "invoiceNo": "INV-001",
                        "issueDate": "2026-02-10",
                        "dueDate": "2026-03-10",
                        "customer": { "name": "Acme Corp" },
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
                TemplateContent: DocumentTemplate,
                TemplateName: "inline-template",
                Records: ParseJson("""
                    [
                      {
                        "invoiceNo": "INV-1001",
                        "issueDate": "2026-02-01",
                        "dueDate": "2026-03-01",
                        "customer": { "name": "Acme" },
                        "items": [{ "description": "A", "quantity": 1, "unitPrice": 10.0, "taxRate": 21 }],
                        "notes": "Row 1"
                      },
                      {
                        "invoiceNo": "INV-1002",
                        "issueDate": "2026-02-02",
                        "dueDate": "2026-03-02",
                        "customer": { "name": "Globex" },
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
    public void Render_MultipleRecords_WithoutNamePattern_Throws()
    {
        var service = new TemplateRenderService(new StubRenderer(), new InMemoryTemplateFileSystem(@"C:\virtual"));

        var exception = Assert.Throws<ArgumentException>(
            () => service.Render(
                new RenderOptions(
                    TemplateContent: DocumentTemplate,
                    TemplateName: "inline-template",
                    Records: ParseJson("""
                        [
                          { "invoiceNo": "INV-001", "issueDate": "2026-02-01", "dueDate": "2026-03-01", "customer": { "name": "A" }, "items": [{ "description": "X", "quantity": 1, "unitPrice": 1, "taxRate": 21 }], "notes": "N1" },
                          { "invoiceNo": "INV-002", "issueDate": "2026-02-01", "dueDate": "2026-03-01", "customer": { "name": "B" }, "items": [{ "description": "Y", "quantity": 1, "unitPrice": 1, "taxRate": 21 }], "notes": "N2" }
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
                TemplateContent: "{{ if }}",
                TemplateName: "broken-template",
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
                TemplateContent: DocumentTemplate,
                TemplateName: "inline-template",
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
        var templatePath = @"C:\virtual\templates\document.sbn";

        var result = service.Render(
            new RenderOptions(
                TemplateContent: DocumentTemplateWithImage,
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
                TemplateContent: DocumentTemplateWithImage,
                TemplateName: @"C:\virtual\templates\document.sbn",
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
        var invalidTemplate = """
            {
              "theme": { "accentColor": "not-a-color" },
              "blocks": [
                {
                  "type": "Table",
                  "columns": [
                    { "header": "", "align": "Sideways" }
                  ],
                  "rows": [
                    ["a", "b"]
                  ]
                }
              ]
            }
            """;

        var service = new TemplateRenderService(new StubRenderer(), new InMemoryTemplateFileSystem(@"C:\virtual"));
        var result = service.Validate(
            new TemplateValidationOptions(
                TemplateContent: invalidTemplate,
                TemplateName: "inline-invalid-template",
                Records: ParseJson("[{\"id\":\"1\"}]")));

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, error => error.Contains("theme.accentColor", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(result.Errors, error => error.Contains("header", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(result.Errors, error => error.Contains("align", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(result.Errors, error => error.Contains("rows", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Validate_PositionedParagraphWithoutWidth_ReturnsFailure()
    {
        var service = new TemplateRenderService(new StubRenderer(), new InMemoryTemplateFileSystem(@"C:\virtual"));
        var result = service.Validate(
            new TemplateValidationOptions(
                TemplateContent: PositionedParagraphWithoutWidthTemplate,
                TemplateName: "inline-positioned-template",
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
                TemplateName: "inline-positioned-template",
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
                TemplateName: "inline-font-template",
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
                TemplateName: "inline-justify-template",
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
                TemplateName: "inline-italic-template",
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
                TemplateName: "inline-italic-image-template",
                Records: ParseJson("[{\"id\":1}]")));

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, error => error.Contains("italic", StringComparison.OrdinalIgnoreCase));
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
