using System.Text.Json;
using Net.Code.Pdf.Commands;

namespace Net.Code.Pdf.UnitTests;

/// <summary><c>template render --report</c> and <c>template layout</c> (openspec layout-report, the CLI).</summary>
[NotInParallel]
public sealed class LayoutReportCommandTests
{
    private static string InvoiceTemplate => TemplateRenderingIntegrationTests.ExamplePath("invoices", "templates", "invoice.md");

    private static string InvoiceData(string fileName) => TemplateRenderingIntegrationTests.ExamplePath("invoices", "data", fileName);

    [Test]
    public async Task Render_WithReport_WritesThePdfAndItsReport()
    {
        using var scope = new TempDirectory();
        var output = Path.Combine(scope.Path, "invoice.pdf");
        var report = Path.Combine(scope.Path, "invoice.layout.json");

        var run = ConsoleCapture.Run(() => new TemplateCommands().Render(
            InvoiceTemplate, InvoiceData("invoices.single.json"), output, report: report));

        await Assert.That(run.ExitCode).IsEqualTo(0);
        await Assert.That(run.Error).IsEmpty();
        await Assert.That(run.Output).Contains("Created 2 file(s):");
        await Assert.That(File.Exists(output)).IsTrue();
        using var json = JsonDocument.Parse(File.ReadAllText(report));
        await Assert.That(json.RootElement.GetProperty("reportVersion").GetInt32()).IsEqualTo(1);
        await Assert.That(json.RootElement.GetProperty("template").GetString()).IsEqualTo("invoice.md");
    }

    [Test]
    public async Task Render_ReportDoesntChangeThePdf()
    {
        using var scope = new TempDirectory();
        var plain = Path.Combine(scope.Path, "plain.pdf");
        var withReport = Path.Combine(scope.Path, "with-report.pdf");

        ConsoleCapture.Run(() => new TemplateCommands().Render(InvoiceTemplate, InvoiceData("invoices.single.json"), plain));
        ConsoleCapture.Run(() => new TemplateCommands().Render(
            InvoiceTemplate, InvoiceData("invoices.single.json"), withReport, report: Path.Combine(scope.Path, "r.json")));

        await Assert.That(File.ReadAllBytes(withReport)).IsEquivalentTo(File.ReadAllBytes(plain), CollectionOrdering.Matching);
    }

    [Test]
    public async Task Render_ExistingReportWithoutForce_WritesNothingAndReturnsOne()
    {
        using var scope = new TempDirectory();
        var output = Path.Combine(scope.Path, "invoice.pdf");
        var report = Path.Combine(scope.Path, "invoice.layout.json");
        File.WriteAllText(report, "old");

        var run = ConsoleCapture.Run(() => new TemplateCommands().Render(
            InvoiceTemplate, InvoiceData("invoices.single.json"), output, report: report));

        await Assert.That(run.ExitCode).IsEqualTo(1);
        await Assert.That(run.Error).Contains("already exists", StringComparison.Ordinal);
        await Assert.That(File.Exists(output)).IsFalse();
        await Assert.That(File.ReadAllText(report)).IsEqualTo("old");
    }

    [Test]
    public async Task Render_ExistingReportWithForce_ReplacesIt()
    {
        using var scope = new TempDirectory();
        var output = Path.Combine(scope.Path, "invoice.pdf");
        var report = Path.Combine(scope.Path, "invoice.layout.json");
        File.WriteAllText(report, "old");

        var run = ConsoleCapture.Run(() => new TemplateCommands().Render(
            InvoiceTemplate, InvoiceData("invoices.single.json"), output, force: true, report: report));

        await Assert.That(run.ExitCode).IsEqualTo(0);
        await Assert.That(File.ReadAllText(report)).StartsWith("{", StringComparison.Ordinal);
    }

    [Test]
    public async Task Render_BatchWithReportDirectory_WritesOneReportPerPdf()
    {
        using var scope = new TempDirectory();
        var outputDirectory = Path.Combine(scope.Path, "out");
        var reportDirectory = Path.Combine(scope.Path, "reports");

        var run = ConsoleCapture.Run(() => new TemplateCommands().Render(
            InvoiceTemplate, InvoiceData("invoices.batch.json"), outputDirectory, name: "{invoiceNo}.pdf", report: reportDirectory));

        await Assert.That(run.ExitCode).IsEqualTo(0);
        var pdfs = Directory.GetFiles(outputDirectory, "*.pdf").Select(Path.GetFileNameWithoutExtension).Order().ToArray();
        var reports = Directory.GetFiles(reportDirectory).Select(path => Path.GetFileName(path)).Order().ToArray();
        await Assert.That(reports).IsEquivalentTo(pdfs.Select(name => name + ".layout.json"), CollectionOrdering.Matching);
    }

    [Test]
    public async Task Render_FailingRecord_WritesNoReport()
    {
        using var scope = new TempDirectory();
        var data = Path.Combine(scope.Path, "data.json");
        File.WriteAllText(data, "[{}]");
        var report = Path.Combine(scope.Path, "r.json");

        var run = ConsoleCapture.Run(() => new TemplateCommands().Render(
            InvoiceTemplate, data, Path.Combine(scope.Path, "o.pdf"), report: report));

        await Assert.That(run.ExitCode).IsEqualTo(1);
        await Assert.That(run.Error).IsNotEmpty();
        await Assert.That(File.Exists(report)).IsFalse();
    }

    [Test]
    public async Task Layout_PrintsTheReportOfTheChosenRecord_AndWritesNoFile()
    {
        using var scope = new TempDirectory();

        var first = ConsoleCapture.Run(() => new TemplateCommands().Layout(InvoiceTemplate, InvoiceData("invoices.batch.json")));
        var second = ConsoleCapture.Run(() => new TemplateCommands().Layout(InvoiceTemplate, InvoiceData("invoices.batch.json"), record: 2));

        await Assert.That(first.ExitCode).IsEqualTo(0);
        await Assert.That(first.Error).IsEmpty();
        using var json = JsonDocument.Parse(second.Output);
        await Assert.That(json.RootElement.GetProperty("reportVersion").GetInt32()).IsEqualTo(1);
        await Assert.That(first.Output).Contains("INV-2026-001", StringComparison.Ordinal);
        await Assert.That(second.Output).Contains("INV-2026-002", StringComparison.Ordinal);
        await Assert.That(Directory.EnumerateFileSystemEntries(scope.Path)).IsEmpty();
    }

    [Test]
    public async Task Layout_IndexOutsideTheData_ReturnsOneWithTheMessage()
    {
        var run = ConsoleCapture.Run(() => new TemplateCommands().Layout(InvoiceTemplate, InvoiceData("invoices.batch.json"), record: 5));

        await Assert.That(run.ExitCode).IsEqualTo(1);
        await Assert.That(run.Output).IsEmpty();
        await Assert.That(run.Error).Contains("--record 5", StringComparison.Ordinal);
    }

    [Test]
    public async Task Layout_RecordThatDoesntBind_ReturnsOne()
    {
        using var scope = new TempDirectory();
        var data = Path.Combine(scope.Path, "data.json");
        File.WriteAllText(data, "[{}]");

        var run = ConsoleCapture.Run(() => new TemplateCommands().Layout(InvoiceTemplate, data));

        await Assert.That(run.ExitCode).IsEqualTo(1);
        await Assert.That(run.Error).IsNotEmpty();
    }
}
