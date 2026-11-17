using System.Text.Json;
using Net.Code.Pdf.Templating.Abstractions;
using Net.Code.Pdf.Templating.Services;
using UglyToad.PdfPig;

namespace Net.Code.Pdf.UnitTests;

/// <summary>
/// Renders the shipped examples through the real MigraDoc/PDFsharp pipeline and reads the PDFs back, so a
/// dependency or renderer regression fails the build (the other templating tests use a stub renderer).
/// </summary>
public class TemplateRenderingIntegrationTests
{
    [Fact]
    public void Render_InvoiceExample_ProducesReadablePdf()
    {
        using var scope = new TempDirectory();
        var templatePath = ExamplePath("invoices", "templates", "invoice.md");
        var output = Path.Combine(scope.Path, "invoice.pdf");

        var result = new TemplateRenderService().Render(new RenderOptions(
            TemplateContent: File.ReadAllText(templatePath),
            TemplateName: templatePath,
            Records: LoadJson(ExamplePath("invoices", "data", "invoices.single.json")),
            OutputPath: output));

        Assert.Equal([output], result.WrittenFiles);
        using var pdf = PdfDocument.Open(output);
        // MigraDoc positions every word separately, so page.Text has no spaces; join the extracted words instead.
        var text = string.Join(" ", pdf.GetPages().SelectMany(page => page.GetWords()).Select(word => word.Text));
        Assert.Contains("INV-2026-001", text);
        Assert.Contains("Starter Kit", text);
        Assert.Contains("Contoso Ltd - BE0123.456.789", text);
    }

    [Fact]
    public void Render_FiscalCertificateExample_ProducesTwoPagesWithTable()
    {
        using var scope = new TempDirectory();
        var templatePath = ExamplePath("fiscal-certifications", "templates", "fiscal-certificate.md");
        var output = Path.Combine(scope.Path, "certificate.pdf");

        new TemplateRenderService().Render(new RenderOptions(
            TemplateContent: File.ReadAllText(templatePath),
            TemplateName: templatePath,
            Records: LoadJson(ExamplePath("fiscal-certifications", "data", "certificates.single.json")),
            OutputPath: output));

        using var pdf = PdfDocument.Open(output);
        Assert.Equal(2, pdf.NumberOfPages);
        Assert.NotEmpty(pdf.GetPage(1).GetImages());
    }

    private static JsonElement LoadJson(string path)
    {
        using var document = JsonDocument.Parse(File.ReadAllText(path));
        return document.RootElement.Clone();
    }

    private static string ExamplePath(params string[] parts)
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "Net.Code.Pdf.slnx")))
        {
            directory = directory.Parent;
        }

        if (directory is null)
        {
            throw new InvalidOperationException("Repository root (Net.Code.Pdf.slnx) not found.");
        }

        return Path.Combine([directory.FullName, "example", .. parts]);
    }
}
