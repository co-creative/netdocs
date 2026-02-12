using System.Text.Json;
using Net.Code.Pdf.Templating.Abstractions;
using Net.Code.Pdf.Templating.Services;
using UglyToad.PdfPig;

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
          "theme": {
            "fontName": "Arial",
            "fontSize": 10,
            "accentColor": "#11558F",
            "footerText": "Contoso Ltd"
          },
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

    [Fact]
    public void Render_SingleRecord_WritesOnePdf()
    {
        using var scope = new TempDirectory();

        var service = new TemplateRenderService();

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
                OutputPath: Path.Combine(scope.Path, "invoice.pdf")));

        Assert.Single(result.WrittenFiles);
        Assert.True(File.Exists(result.WrittenFiles[0]));

        using var document = PdfDocument.Open(result.WrittenFiles[0]);
        Assert.Equal(1, document.NumberOfPages);
    }

    [Fact]
    public void Render_MultipleRecords_WritesOnePdfPerEntry()
    {
        using var scope = new TempDirectory();

        var service = new TemplateRenderService();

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
                OutputPath: Path.Combine(scope.Path, "out"),
                NamePattern: "{invoiceNo}.pdf"));

        Assert.Equal(2, result.WrittenFiles.Count);
        Assert.Contains(Path.Combine(scope.Path, "out", "INV-1001.pdf"), result.WrittenFiles);
        Assert.Contains(Path.Combine(scope.Path, "out", "INV-1002.pdf"), result.WrittenFiles);
        Assert.All(result.WrittenFiles, file => Assert.True(File.Exists(file)));
    }

    [Fact]
    public void Render_MultipleRecords_WithoutNamePattern_Throws()
    {
        using var scope = new TempDirectory();

        var service = new TemplateRenderService();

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
                    OutputPath: Path.Combine(scope.Path, "output"))));

        Assert.Contains("Name pattern", exception.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Validate_InvalidTemplate_ReturnsFailure()
    {
        var service = new TemplateRenderService();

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
        var service = new TemplateRenderService();

        var result = service.Validate(
            new TemplateValidationOptions(
                TemplateContent: DocumentTemplate,
                TemplateName: "inline-template",
                Records: ParseJson("{\"invoiceNo\":\"INV-001\"}")));

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, error => error.Contains("JSON array", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Render_TemplateWithImage_WritesPdf()
    {
        using var scope = new TempDirectory();

        var templatePath = Path.Combine(scope.Path, "document.sbn");
        File.WriteAllText(templatePath, DocumentTemplateWithImage);
        CreateTinyBmp(Path.Combine(scope.Path, "logo.bmp"));

        var service = new TemplateRenderService();

        var result = service.Render(
            new RenderOptions(
                TemplateContent: File.ReadAllText(templatePath),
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
                OutputPath: Path.Combine(scope.Path, "document-with-image.pdf")));

        Assert.Single(result.WrittenFiles);
        Assert.True(File.Exists(result.WrittenFiles[0]));

        using var document = PdfDocument.Open(result.WrittenFiles[0]);
        Assert.Equal(1, document.NumberOfPages);
    }

    [Fact]
    public void Validate_TemplateWithMissingImage_ReturnsFailure()
    {
        using var scope = new TempDirectory();

        var templatePath = Path.Combine(scope.Path, "document.sbn");
        File.WriteAllText(templatePath, DocumentTemplateWithImage);

        var service = new TemplateRenderService();

        var result = service.Validate(
            new TemplateValidationOptions(
                TemplateContent: File.ReadAllText(templatePath),
                TemplateName: templatePath,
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

        var service = new TemplateRenderService();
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

    private static JsonElement ParseJson(string json)
    {
        using var document = JsonDocument.Parse(json);
        return document.RootElement.Clone();
    }

    private static void CreateTinyBmp(string path)
    {
        var bytes = new byte[]
        {
            0x42, 0x4D, 0x3A, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x36, 0x00, 0x00, 0x00,
            0x28, 0x00, 0x00, 0x00, 0x01, 0x00, 0x00, 0x00, 0x01, 0x00, 0x00, 0x00, 0x01, 0x00,
            0x18, 0x00, 0x00, 0x00, 0x00, 0x00, 0x04, 0x00, 0x00, 0x00, 0x13, 0x0B, 0x00, 0x00,
            0x13, 0x0B, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00,
            0x00, 0x00, 0xFF, 0x00
        };
        File.WriteAllBytes(path, bytes);
    }
}
