using System.Text.Json;
using Net.Code.Pdf.Templating.Abstractions;
using Net.Code.Pdf.Templating.Services;
using UglyToad.PdfPig;

namespace Net.Code.Pdf.UnitTests;

/// <summary>
/// Renders the shipped examples through the real layout engine and PdfPig writer and reads the PDFs back, so a
/// dependency or renderer regression fails the build (the other templating tests use a stub renderer). CI runs
/// these on Linux: the examples render without any operating-system font.
/// </summary>
public class TemplateRenderingIntegrationTests
{
    [Fact]
    public void Render_InvoiceExample_ProducesReadablePdf()
    {
        using var scope = new TempDirectory();
        var output = Path.Combine(scope.Path, "invoice.pdf");

        var result = RenderInvoice(output);

        Assert.Equal([output], result.WrittenFiles);
        using var pdf = PdfDocument.Open(output);
        var text = pdf.GetPage(1).Text;
        Assert.Contains("Invoice INV-2026-001", text);
        Assert.Contains("Starter Kit", text);
        Assert.Contains("Contoso Ltd - BE0123.456.789", text);
        Assert.Contains("1 / 1", text);
    }

    [Fact]
    public void Render_InvoiceExample_TextReadsBackWithSpaces()
    {
        using var scope = new TempDirectory();
        var output = Path.Combine(scope.Path, "invoice.pdf");

        RenderInvoice(output);

        using var pdf = PdfDocument.Open(output);
        Assert.Contains("Thank you for your trust.", pdf.GetPage(1).Text);
    }

    [Fact]
    public void Render_InvoiceExampleTwice_GivesByteIdenticalFiles()
    {
        using var scope = new TempDirectory();
        var first = Path.Combine(scope.Path, "first.pdf");
        var second = Path.Combine(scope.Path, "second.pdf");

        RenderInvoice(first);
        RenderInvoice(second);

        Assert.Equal(File.ReadAllBytes(first), File.ReadAllBytes(second));
    }

    [Fact]
    public void Render_FiscalCertificateExample_ProducesTwoPagesWithTableAndEmbeddedFont()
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
        Assert.Contains("in naam van de kinderen in Ethiopië.", pdf.GetPage(1).Text);
        Assert.Contains("Bedrag (EUR)", pdf.GetPage(2).Text);
        Assert.Contains("2 / 2", pdf.GetPage(2).Text);
        Assert.All(pdf.GetPage(1).Letters, letter => Assert.Contains("Lato", letter.FontName, StringComparison.Ordinal));
        Assert.True(File.ReadAllBytes(output).AsSpan().IndexOf("/FontFile2"u8) >= 0, "The TrueType font is not embedded.");
    }

    private static RenderResult RenderInvoice(string output)
    {
        var templatePath = ExamplePath("invoices", "templates", "invoice.md");
        return new TemplateRenderService().Render(new RenderOptions(
            TemplateContent: File.ReadAllText(templatePath),
            TemplateName: templatePath,
            Records: LoadJson(ExamplePath("invoices", "data", "invoices.single.json")),
            OutputPath: output));
    }

    private static JsonElement LoadJson(string path)
    {
        using var document = JsonDocument.Parse(File.ReadAllText(path));
        return document.RootElement.Clone();
    }

    internal static string ExamplePath(params string[] parts)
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
