using System.Text.Json;
using Net.Code.Pdf.Templating;
using Net.Code.Pdf.Templating.Abstractions;
using Net.Code.Pdf.Templating.Assets;
using Net.Code.Pdf.Templating.Services;
using UglyToad.PdfPig;

namespace Net.Code.Pdf.UnitTests;

/// <summary>
/// Renders the shipped examples through the real layout engine and the library's PDF writer and reads the PDFs back
/// with PdfPig, so a renderer regression fails the build (some templating tests use a stub renderer). CI runs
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
        Assert.Contains("Factuur INV-2026-001", text);
        Assert.Contains("Starterskit", text);
        Assert.Contains("Contoso Ltd - BE0123.456.789", text);
        Assert.Contains("Pagina 1 van 1", text);
    }

    [Fact]
    public void Render_InvoiceExample_TextReadsBackWithSpaces()
    {
        using var scope = new TempDirectory();
        var output = Path.Combine(scope.Path, "invoice.pdf");

        RenderInvoice(output);

        using var pdf = PdfDocument.Open(output);
        Assert.Contains("Bedankt voor uw vertrouwen.", pdf.GetPage(1).Text);
    }

    [Fact]
    public void Render_InvoiceExample_FormatsValuesInDutchAndShowsTheTotals()
    {
        using var scope = new TempDirectory();
        var output = Path.Combine(scope.Path, "invoice.pdf");

        RenderInvoice(output);

        using var pdf = PdfDocument.Open(output);
        var text = string.Join(' ', pdf.GetPage(1).GetWords().Select(word => word.Text)).Replace('\u00A0', ' ');
        Assert.Contains("Factuurdatum: 10 februari 2026", text);
        Assert.Contains("Starterskit 2 € 49,99 21% € 99,98", text);
        Assert.Contains("Subtotaal € 118,98 Btw € 24,99 Totaal € 143,97", text);
        Assert.Contains("Uw referentie: PO-782", text);
        Assert.Equal("Factuur INV-2026-001", pdf.Information.Title);
    }

    [Fact]
    public void Render_InvoiceExample_WithTheLibraryApi_MatchesTheCli()
    {
        using var scope = new TempDirectory();
        var output = Path.Combine(scope.Path, "invoice.pdf");
        RenderInvoice(output);

        var template = DocumentTemplate.Load(
            ExamplePath("invoices", "templates", "invoice.md"),
            new TemplateOptions
            {
                Assets = new DirectoryAssetProvider(ExamplePath("invoices"), ExamplePath("invoices", "templates"))
            });
        var record = LoadJson(ExamplePath("invoices", "data", "invoices.single.json"))[0];

        Assert.Equal(File.ReadAllBytes(output), template.Render(record));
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

    [Theory]
    [InlineData("lato", "Lato")]
    [InlineData("helvetica", "Helvetica")]
    [InlineData("times", "Times")]
    [InlineData("courier", "Courier")]
    public void Render_TypographyExample_FlowsOverPagesWithoutAHeadingAtThePageBottom(string template, string font)
    {
        using var scope = new TempDirectory();
        var templatePath = ExamplePath("typography", "templates", $"typography-{template}.md");
        var content = File.ReadAllText(templatePath);
        var output = Path.Combine(scope.Path, "typography.pdf");

        new TemplateRenderService().Render(new RenderOptions(
            TemplateContent: content,
            TemplateName: templatePath,
            Records: LoadJson(ExamplePath("typography", "data", "sample.json")),
            OutputPath: output), TestContext.Current.CancellationToken);

        var headings = content.Split('\n')
            .Where(line => line.StartsWith('#'))
            .Select(line => line.TrimStart('#').Trim())
            .ToHashSet(StringComparer.Ordinal);
        using var pdf = PdfDocument.Open(output);
        Assert.True(pdf.NumberOfPages >= 2, "The sample should flow over more than one page.");
        foreach (var page in pdf.GetPages())
        {
            Assert.All(page.Letters.Where(letter => !string.IsNullOrWhiteSpace(letter.Value)),
                letter => Assert.Contains(font, letter.FontName, StringComparison.Ordinal));
            // Lines top to bottom: the header first, the footer and page number line last.
            var lines = page.GetWords()
                .GroupBy(word => Math.Round(word.BoundingBox.Bottom))
                .OrderByDescending(line => line.Key)
                .Select(line => string.Join(" ", line.OrderBy(word => word.BoundingBox.Left).Select(word => word.Text)))
                .ToList();
            var lastBodyLine = lines[^3];
            Assert.DoesNotContain(lastBodyLine, headings);
        }
    }

    [Fact]
    public void Render_MarkdownExample_SetsCodeInTheMonospaceFont_AndLinksEveryLink()
    {
        using var scope = new TempDirectory();
        var templatePath = ExamplePath("markdown", "templates", "release-note.md");
        var output = Path.Combine(scope.Path, "release-note.pdf");

        new TemplateRenderService().Render(new RenderOptions(
            TemplateContent: File.ReadAllText(templatePath),
            TemplateName: templatePath,
            Records: LoadJson(ExamplePath("markdown", "data", "release.json")),
            OutputPath: output,
            Conformance: PdfConformance.PdfA2B), TestContext.Current.CancellationToken);

        using var pdf = PdfDocument.Open(output);
        var page = Assert.Single(pdf.GetPages());
        var words = page.GetWords().ToArray();
        string FontOf(string text) => words.First(word => word.Text == text).Letters[0].FontName ?? string.Empty;
        Assert.Contains("JetBrainsMono", FontOf("sync.retry,"), StringComparison.Ordinal);
        Assert.Contains("JetBrainsMono", FontOf("--verbose"), StringComparison.Ordinal);
        Assert.Contains("Lato-Bold", FontOf("Upgrade"), StringComparison.Ordinal);
        Assert.Contains("Lato-Italic", FontOf("Offline"), StringComparison.Ordinal);
        Assert.Contains("•", page.Text, StringComparison.Ordinal);
        Assert.Contains("–", page.Text, StringComparison.Ordinal);

        var links = page.GetAnnotations()
            .Select(annotation => (annotation.Action as UglyToad.PdfPig.Actions.UriAction)?.Uri)
            .OfType<string>()
            .ToArray();
        Assert.Equal(
            [
                "https://example.com/releases/2.4.0", "https://example.com/issues/412", "https://example.com/issues/398",
                "https://example.com/issues/405", "https://example.com/issues/421", "mailto:support@example.com",
                "https://example.com/docs/sync",
            ],
            links);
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
