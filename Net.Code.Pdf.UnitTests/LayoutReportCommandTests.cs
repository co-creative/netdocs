using System.Text.Json;
using Net.Code.Pdf.Commands;

namespace Net.Code.Pdf.UnitTests;

/// <summary><c>template render --report</c> and <c>template layout</c> (openspec layout-report, the CLI).</summary>
public sealed class LayoutReportCommandTests
{
    private static string InvoiceTemplate => TemplateRenderingIntegrationTests.ExamplePath("invoices", "templates", "invoice.md");

    private static string InvoiceData(string fileName) => TemplateRenderingIntegrationTests.ExamplePath("invoices", "data", fileName);

    [Fact]
    public void Render_WithReport_WritesThePdfAndItsReport()
    {
        using var scope = new TempDirectory();
        var output = Path.Combine(scope.Path, "invoice.pdf");
        var report = Path.Combine(scope.Path, "invoice.layout.json");

        var run = ConsoleCapture.Run(() => new TemplateCommands().Render(
            InvoiceTemplate, InvoiceData("invoices.single.json"), output, report: report));

        Assert.Equal(0, run.ExitCode);
        Assert.Empty(run.Error);
        Assert.Contains("Created 2 file(s):", run.Output);
        Assert.True(File.Exists(output));
        using var json = JsonDocument.Parse(File.ReadAllText(report));
        Assert.Equal(1, json.RootElement.GetProperty("reportVersion").GetInt32());
        Assert.Equal("invoice.md", json.RootElement.GetProperty("template").GetString());
    }

    [Fact]
    public void Render_ReportDoesntChangeThePdf()
    {
        using var scope = new TempDirectory();
        var plain = Path.Combine(scope.Path, "plain.pdf");
        var withReport = Path.Combine(scope.Path, "with-report.pdf");

        ConsoleCapture.Run(() => new TemplateCommands().Render(InvoiceTemplate, InvoiceData("invoices.single.json"), plain));
        ConsoleCapture.Run(() => new TemplateCommands().Render(
            InvoiceTemplate, InvoiceData("invoices.single.json"), withReport, report: Path.Combine(scope.Path, "r.json")));

        Assert.Equal(File.ReadAllBytes(plain), File.ReadAllBytes(withReport));
    }

    [Fact]
    public void Render_ExistingReportWithoutForce_WritesNothingAndReturnsOne()
    {
        using var scope = new TempDirectory();
        var output = Path.Combine(scope.Path, "invoice.pdf");
        var report = Path.Combine(scope.Path, "invoice.layout.json");
        File.WriteAllText(report, "old");

        var run = ConsoleCapture.Run(() => new TemplateCommands().Render(
            InvoiceTemplate, InvoiceData("invoices.single.json"), output, report: report));

        Assert.Equal(1, run.ExitCode);
        Assert.Contains("already exists", run.Error, StringComparison.Ordinal);
        Assert.False(File.Exists(output));
        Assert.Equal("old", File.ReadAllText(report));
    }

    [Fact]
    public void Render_ExistingReportWithForce_ReplacesIt()
    {
        using var scope = new TempDirectory();
        var output = Path.Combine(scope.Path, "invoice.pdf");
        var report = Path.Combine(scope.Path, "invoice.layout.json");
        File.WriteAllText(report, "old");

        var run = ConsoleCapture.Run(() => new TemplateCommands().Render(
            InvoiceTemplate, InvoiceData("invoices.single.json"), output, force: true, report: report));

        Assert.Equal(0, run.ExitCode);
        Assert.StartsWith("{", File.ReadAllText(report), StringComparison.Ordinal);
    }

    [Fact]
    public void Render_BatchWithReportDirectory_WritesOneReportPerPdf()
    {
        using var scope = new TempDirectory();
        var outputDirectory = Path.Combine(scope.Path, "out");
        var reportDirectory = Path.Combine(scope.Path, "reports");

        var run = ConsoleCapture.Run(() => new TemplateCommands().Render(
            InvoiceTemplate, InvoiceData("invoices.batch.json"), outputDirectory, name: "{invoiceNo}.pdf", report: reportDirectory));

        Assert.Equal(0, run.ExitCode);
        var pdfs = Directory.GetFiles(outputDirectory, "*.pdf").Select(Path.GetFileNameWithoutExtension).Order().ToArray();
        var reports = Directory.GetFiles(reportDirectory).Select(Path.GetFileName).Order().ToArray();
        Assert.Equal(pdfs.Select(name => name + ".layout.json"), reports);
    }

    [Fact]
    public void Render_FailingRecord_WritesNoReport()
    {
        using var scope = new TempDirectory();
        var data = Path.Combine(scope.Path, "data.json");
        File.WriteAllText(data, "[{}]");
        var report = Path.Combine(scope.Path, "r.json");

        var run = ConsoleCapture.Run(() => new TemplateCommands().Render(
            InvoiceTemplate, data, Path.Combine(scope.Path, "o.pdf"), report: report));

        Assert.Equal(1, run.ExitCode);
        Assert.NotEmpty(run.Error);
        Assert.False(File.Exists(report));
    }

    [Fact]
    public void Layout_PrintsTheReportOfTheChosenRecord_AndWritesNoFile()
    {
        using var scope = new TempDirectory();

        var first = ConsoleCapture.Run(() => new TemplateCommands().Layout(InvoiceTemplate, InvoiceData("invoices.batch.json")));
        var second = ConsoleCapture.Run(() => new TemplateCommands().Layout(InvoiceTemplate, InvoiceData("invoices.batch.json"), index: 1));

        Assert.Equal(0, first.ExitCode);
        Assert.Empty(first.Error);
        using var json = JsonDocument.Parse(second.Output);
        Assert.Equal(1, json.RootElement.GetProperty("reportVersion").GetInt32());
        Assert.Contains("INV-2026-001", first.Output, StringComparison.Ordinal);
        Assert.Contains("INV-2026-002", second.Output, StringComparison.Ordinal);
        Assert.Empty(Directory.EnumerateFileSystemEntries(scope.Path));
    }

    [Fact]
    public void Layout_IndexOutsideTheData_ReturnsOneWithTheMessage()
    {
        var run = ConsoleCapture.Run(() => new TemplateCommands().Layout(InvoiceTemplate, InvoiceData("invoices.batch.json"), index: 5));

        Assert.Equal(1, run.ExitCode);
        Assert.Empty(run.Output);
        Assert.Contains("--index 5", run.Error, StringComparison.Ordinal);
    }

    [Fact]
    public void Layout_RecordThatDoesntBind_ReturnsOne()
    {
        using var scope = new TempDirectory();
        var data = Path.Combine(scope.Path, "data.json");
        File.WriteAllText(data, "[{}]");

        var run = ConsoleCapture.Run(() => new TemplateCommands().Layout(InvoiceTemplate, data));

        Assert.Equal(1, run.ExitCode);
        Assert.NotEmpty(run.Error);
    }
}
