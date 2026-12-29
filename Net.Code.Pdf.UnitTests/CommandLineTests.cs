using System.CommandLine;
using Net.Code.Pdf.Commands;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Writer;

namespace Net.Code.Pdf.UnitTests;

/// <summary>
/// Runs the CLI commands in-process and checks their exit codes and their stdout/stderr messages. The commands
/// write to <see cref="Console"/>, which is process-wide, so these tests don't run in parallel with anything else.
/// </summary>
[NotInParallel]
public sealed class CommandLineTests
{
    private const string InvalidTemplate = """
        ---
        documentTitle: "Invalid"
        ---

        :::paragraph left=abc
        Bad paragraph
        :::
        """;

    // ---- merge ----

    [Test]
    public async Task Merge_ValidInputs_ReturnsZeroAndWritesOutput()
    {
        using var scope = new TempDirectory();
        var first = CreatePdf(scope, "first.pdf", 2);
        var second = CreatePdf(scope, "second.pdf", 1);
        var output = Path.Combine(scope.Path, "merged.pdf");

        var run = ConsoleCapture.Run(() => new PdfCommands().Merge([first, second], output));

        await Assert.That(run.ExitCode).IsEqualTo(0);
        await Assert.That(run.Error).IsEmpty();
        await Assert.That(run.Output).Contains($"Merged 2 files into '{output}'.");
        await Assert.That(PageCount(output)).IsEqualTo(3);
    }

    [Test]
    public async Task Merge_OutputWithoutExtension_AddsPdfExtension()
    {
        using var scope = new TempDirectory();
        var first = CreatePdf(scope, "first.pdf", 1);
        var second = CreatePdf(scope, "second.pdf", 1);

        var run = ConsoleCapture.Run(
            () => new PdfCommands().Merge([first, second], Path.Combine(scope.Path, "merged")));

        await Assert.That(run.ExitCode).IsEqualTo(0);
        await Assert.That(PageCount(Path.Combine(scope.Path, "merged.pdf"))).IsEqualTo(2);
    }

    [Test]
    public async Task Merge_SingleInput_ReturnsOneWithMessageOnStderr()
    {
        using var scope = new TempDirectory();
        var first = CreatePdf(scope, "first.pdf", 1);
        var output = Path.Combine(scope.Path, "merged.pdf");

        var run = ConsoleCapture.Run(() => new PdfCommands().Merge([first], output));

        await Assert.That(run.ExitCode).IsEqualTo(1);
        await Assert.That(run.Error).Contains("Merge requires at least two input files.");
        await Assert.That(run.Output).IsEmpty();
        await Assert.That(File.Exists(output)).IsFalse();
    }

    [Test]
    public async Task Merge_MissingInput_ReturnsOneWithMessageOnStderr()
    {
        using var scope = new TempDirectory();
        var first = CreatePdf(scope, "first.pdf", 1);
        var missing = Path.Combine(scope.Path, "missing.pdf");
        var output = Path.Combine(scope.Path, "merged.pdf");

        var run = ConsoleCapture.Run(() => new PdfCommands().Merge([first, missing], output));

        await Assert.That(run.ExitCode).IsEqualTo(1);
        await Assert.That(run.Error).Contains($"Input file was not found: '{missing}'.");
        await Assert.That(File.Exists(output)).IsFalse();
    }

    [Test]
    public async Task Merge_CorruptInput_ReturnsOneAndWritesNothing()
    {
        using var scope = new TempDirectory();
        var first = CreatePdf(scope, "first.pdf", 1);
        var corrupt = Path.Combine(scope.Path, "corrupt.pdf");
        File.WriteAllText(corrupt, "this is not a PDF");
        var output = Path.Combine(scope.Path, "merged.pdf");

        var run = ConsoleCapture.Run(() => new PdfCommands().Merge([first, corrupt], output));

        await Assert.That(run.ExitCode).IsEqualTo(1);
        await Assert.That(run.Error.Trim()).IsNotEmpty();
        await Assert.That(File.Exists(output)).IsFalse();
    }

    [Test]
    public async Task Merge_ExistingOutputWithoutForce_ReturnsOneAndKeepsOutput()
    {
        using var scope = new TempDirectory();
        var first = CreatePdf(scope, "first.pdf", 1);
        var second = CreatePdf(scope, "second.pdf", 1);
        var output = CreatePdf(scope, "merged.pdf", 5);
        var original = File.ReadAllBytes(output);

        var run = ConsoleCapture.Run(() => new PdfCommands().Merge([first, second], output));

        await Assert.That(run.ExitCode).IsEqualTo(1);
        await Assert.That(run.Error).Contains($"Output file already exists: '{output}'. Use --force to overwrite.");
        await Assert.That(File.ReadAllBytes(output)).IsEquivalentTo(original, CollectionOrdering.Matching);
    }

    [Test]
    public async Task Merge_ExistingOutputWithForce_ReturnsZeroAndOverwrites()
    {
        using var scope = new TempDirectory();
        var first = CreatePdf(scope, "first.pdf", 1);
        var second = CreatePdf(scope, "second.pdf", 1);
        var output = CreatePdf(scope, "merged.pdf", 5);

        var run = ConsoleCapture.Run(() => new PdfCommands().Merge([first, second], output, force: true));

        await Assert.That(run.ExitCode).IsEqualTo(0);
        await Assert.That(run.Error).IsEmpty();
        await Assert.That(PageCount(output)).IsEqualTo(2);
    }

    [Test]
    public async Task Merge_OutputIsAnInput_ReturnsOneEvenWithForce()
    {
        using var scope = new TempDirectory();
        var first = CreatePdf(scope, "first.pdf", 1);
        var second = CreatePdf(scope, "second.pdf", 1);

        var run = ConsoleCapture.Run(() => new PdfCommands().Merge([first, second], first, force: true));

        await Assert.That(run.ExitCode).IsEqualTo(1);
        await Assert.That(run.Error).Contains($"Output path cannot overwrite an input file: '{first}'.");
        await Assert.That(PageCount(first)).IsEqualTo(1);
    }

    // ---- split ----

    [Test]
    public async Task Split_ValidRanges_ReturnsZeroAndListsOutputs()
    {
        using var scope = new TempDirectory();
        var input = CreatePdf(scope, "input.pdf", 5);
        var expected = new[]
        {
            Path.Combine(scope.Path, "part.a.pdf"),
            Path.Combine(scope.Path, "part.b.pdf"),
        };

        var run = ConsoleCapture.Run(() => new PdfCommands().Split(
            input,
            "1-2,3-",
            output: Path.Combine(scope.Path, "part.pdf"),
            suffixes: "a,b"));

        await Assert.That(run.ExitCode).IsEqualTo(0);
        await Assert.That(run.Error).IsEmpty();
        await Assert.That(run.Output).Contains("Created 2 files:");
        foreach (var path in expected)
        {
            await Assert.That(run.Output).Contains(path);
        }
        await Assert.That(PageCount(expected[0])).IsEqualTo(2);
        await Assert.That(PageCount(expected[1])).IsEqualTo(3);
    }

    [Test]
    [Arguments("a", "Suffix count (1) must match range count (2)")]
    [Arguments("a,b,c", "Suffix count (3) must match range count (2)")]
    [Arguments("a,A", "Duplicate suffix 'A' is not allowed")]
    [Arguments("a,,b", "Suffix list contains an empty value")]
    [Arguments("a,...", "Suffix '...' is empty without its trailing dots and spaces")]
    public async Task Split_InvalidSuffixes_ReturnsOneWithMessageOnStderrAndWritesNothing(string suffixes, string message)
    {
        using var scope = new TempDirectory();
        var input = CreatePdf(scope, "input.pdf", 3);

        var run = ConsoleCapture.Run(() => new PdfCommands().Split(
            input,
            "1,2-",
            output: Path.Combine(scope.Path, "part.pdf"),
            suffixes: suffixes));

        await Assert.That(run.ExitCode).IsEqualTo(1);
        await Assert.That(run.Error).Contains(message, StringComparison.Ordinal);
        await Assert.That(run.Output).IsEmpty();
        await Assert.That(Directory.GetFiles(scope.Path)).IsEquivalentTo([input], CollectionOrdering.Matching);
    }

    [Test]
    public async Task Split_InvalidRanges_ReturnsOneWithMessageOnStderr()
    {
        using var scope = new TempDirectory();
        var input = CreatePdf(scope, "input.pdf", 2);

        var run = ConsoleCapture.Run(() => new PdfCommands().Split(input, "abc"));

        await Assert.That(run.ExitCode).IsEqualTo(1);
        await Assert.That(run.Error.Trim()).IsNotEmpty();
        await Assert.That(run.Output).IsEmpty();
        await Assert.That(Directory.GetFiles(scope.Path)).IsEquivalentTo([input], CollectionOrdering.Matching);
    }

    [Test]
    public async Task Split_RangeBeyondDocument_ReturnsOneWithMessageOnStderr()
    {
        using var scope = new TempDirectory();
        var input = CreatePdf(scope, "input.pdf", 2);

        var run = ConsoleCapture.Run(() => new PdfCommands().Split(input, "1-3"));

        await Assert.That(run.ExitCode).IsEqualTo(1);
        await Assert.That(run.Error).Contains("outside the document page count (2)");
    }

    [Test]
    public async Task Split_MissingInput_ReturnsOneWithMessageOnStderr()
    {
        using var scope = new TempDirectory();
        var missing = Path.Combine(scope.Path, "missing.pdf");

        var run = ConsoleCapture.Run(() => new PdfCommands().Split(missing, "1-"));

        await Assert.That(run.ExitCode).IsEqualTo(1);
        await Assert.That(run.Error).Contains($"Input file was not found: '{missing}'.");
    }

    [Test]
    public async Task Split_ExistingOutputWithoutForce_ReturnsOneAndKeepsOutput()
    {
        using var scope = new TempDirectory();
        var input = CreatePdf(scope, "input.pdf", 3);
        var existing = CreatePdf(scope, "part.1.pdf", 5);
        var original = File.ReadAllBytes(existing);

        // Without --suffixes the outputs are numbered: part.pdf gives part.1.pdf for the first range.
        var run = ConsoleCapture.Run(
            () => new PdfCommands().Split(input, "1-2", output: Path.Combine(scope.Path, "part.pdf")));

        await Assert.That(run.ExitCode).IsEqualTo(1);
        await Assert.That(run.Error).Contains($"Output file already exists: '{existing}'. Use --force to overwrite.");
        await Assert.That(File.ReadAllBytes(existing)).IsEquivalentTo(original, CollectionOrdering.Matching);
    }

    [Test]
    public async Task Split_ExistingOutputWithForce_ReturnsZeroAndOverwrites()
    {
        using var scope = new TempDirectory();
        var input = CreatePdf(scope, "input.pdf", 3);
        var existing = CreatePdf(scope, "part.1.pdf", 5);

        var run = ConsoleCapture.Run(
            () => new PdfCommands().Split(input, "1-2", output: Path.Combine(scope.Path, "part.pdf"), force: true));

        await Assert.That(run.ExitCode).IsEqualTo(0);
        await Assert.That(run.Error).IsEmpty();
        await Assert.That(PageCount(existing)).IsEqualTo(2);
    }

    // ---- template render ----

    [Test]
    public async Task Render_SingleRecord_ReturnsZeroAndWritesPdf()
    {
        using var scope = new TempDirectory();
        var output = Path.Combine(scope.Path, "invoice.pdf");

        var run = ConsoleCapture.Run(() => new TemplateCommands().Render(
            InvoiceTemplate, InvoiceData("invoices.single.json"), output));

        await Assert.That(run.ExitCode).IsEqualTo(0);
        await Assert.That(run.Error).IsEmpty();
        await Assert.That(run.Output).Contains("Created 1 file(s):");
        await Assert.That(run.Output).Contains(output);
        await Assert.That(PageCount(output)).IsEqualTo(1);
    }

    [Test]
    public async Task Render_BatchWithNamePattern_ReturnsZeroAndWritesOneFilePerRecord()
    {
        using var scope = new TempDirectory();
        var outputDirectory = Path.Combine(scope.Path, "out");

        var run = ConsoleCapture.Run(() => new TemplateCommands().Render(
            InvoiceTemplate, InvoiceData("invoices.batch.json"), outputDirectory, name: "{invoiceNo}.pdf"));

        await Assert.That(run.ExitCode).IsEqualTo(0);
        await Assert.That(run.Error).IsEmpty();
        var files = Directory.GetFiles(outputDirectory, "*.pdf");
        await Assert.That(files.Length > 1).IsTrue();
        await Assert.That(run.Output).Contains($"Created {files.Length} file(s):");
    }

    [Test]
    [Arguments(false, 2)]
    [Arguments(true, 3)]
    public async Task Render_Merged_WritesOneFileForAllRecords(bool doubleSided, int pages)
    {
        using var scope = new TempDirectory();
        var output = Path.Combine(scope.Path, "print.pdf");

        var run = ConsoleCapture.Run(() => new TemplateCommands().Render(
            InvoiceTemplate, InvoiceData("invoices.batch.json"), output, merged: true, doubleSided: doubleSided, check: true));

        await Assert.That(run.Error).IsEmpty();
        await Assert.That(run.ExitCode).IsEqualTo(0);
        await Assert.That(run.Output).Contains("Created 1 file(s):");
        await Assert.That(PageCount(output)).IsEqualTo(pages);
        await Assert.That(Directory.GetFiles(scope.Path).Length).IsEqualTo(1);

        // An existing file is kept without --force.
        var again = ConsoleCapture.Run(() => new TemplateCommands().Render(InvoiceTemplate, InvoiceData("invoices.batch.json"), output, merged: true));
        await Assert.That(again.ExitCode).IsEqualTo(1);
        await Assert.That(PageCount(output)).IsEqualTo(pages);
    }

    [Test]
    [Arguments("--name", "{invoiceNo}.pdf")]
    [Arguments("--report", "reports")]
    [Arguments("--conformance", "pdfa-3b")]
    [Arguments("--accessibility", "pdfua-1")]
    [Arguments("--tagged", null)]
    [Arguments("--double-sided", null)]
    public async Task Render_Merged_RefusesOptionsForSeparateFiles(string option, string? value)
    {
        using var scope = new TempDirectory();
        var output = Path.Combine(scope.Path, "print.pdf");
        string[] arguments =
        [
            "template", "render", "--template", InvoiceTemplate, "--data", InvoiceData("invoices.batch.json"), "--output", output,
            .. option == "--double-sided" ? Array.Empty<string>() : ["--merged"],
            option, .. value is null ? Array.Empty<string>() : [value],
        ];

        var run = ConsoleCapture.Run(() => NetPdfCommandLine.Run(arguments));

        await Assert.That(run.ExitCode).IsEqualTo(1);
        await Assert.That(run.Error).Contains(option);
        await Assert.That(run.Error).Contains("--merged");
        await Assert.That(File.Exists(output)).IsFalse();
    }

    [Test]
    public async Task Render_DataFromStdin_ReturnsZeroAndWritesPdf()
    {
        using var scope = new TempDirectory();
        var output = Path.Combine(scope.Path, "invoice.pdf");
        var json = File.ReadAllText(InvoiceData("invoices.single.json"));

        var run = ConsoleCapture.Run(
            () => new TemplateCommands().Render(InvoiceTemplate, "-", output),
            input: json);

        await Assert.That(run.ExitCode).IsEqualTo(0);
        await Assert.That(run.Error).IsEmpty();
        await Assert.That(File.Exists(output)).IsTrue();
    }

    [Test]
    public async Task Render_MissingTemplate_ReturnsOneWithMessageOnStderr()
    {
        using var scope = new TempDirectory();
        var missing = Path.Combine(scope.Path, "missing.md");
        var output = Path.Combine(scope.Path, "invoice.pdf");

        var run = ConsoleCapture.Run(() => new TemplateCommands().Render(
            missing, InvoiceData("invoices.single.json"), output));

        await Assert.That(run.ExitCode).IsEqualTo(1);
        await Assert.That(run.Error).Contains($"Input file was not found: '{missing}'.");
        await Assert.That(run.Output).IsEmpty();
        await Assert.That(File.Exists(output)).IsFalse();
    }

    [Test]
    public async Task Render_InvalidJson_ReturnsOneWithMessageOnStderr()
    {
        using var scope = new TempDirectory();
        var data = Path.Combine(scope.Path, "data.json");
        File.WriteAllText(data, "{ not json");
        var output = Path.Combine(scope.Path, "invoice.pdf");

        var run = ConsoleCapture.Run(() => new TemplateCommands().Render(InvoiceTemplate, data, output));

        await Assert.That(run.ExitCode).IsEqualTo(1);
        await Assert.That(run.Error).Contains("Invalid JSON payload:");
        await Assert.That(File.Exists(output)).IsFalse();
    }

    [Test]
    public async Task Render_NonArrayPayload_ReturnsOneWithMessageOnStderr()
    {
        using var scope = new TempDirectory();
        var data = Path.Combine(scope.Path, "data.json");
        File.WriteAllText(data, """{ "invoiceNo": "X" }""");
        var output = Path.Combine(scope.Path, "invoice.pdf");

        var run = ConsoleCapture.Run(() => new TemplateCommands().Render(InvoiceTemplate, data, output));

        await Assert.That(run.ExitCode).IsEqualTo(1);
        await Assert.That(run.Error).Contains("Data payload root must be a JSON array, not Object");
        await Assert.That(File.Exists(output)).IsFalse();
    }

    [Test]
    public async Task Render_ExistingOutputWithoutForce_ReturnsOneAndKeepsOutput()
    {
        using var scope = new TempDirectory();
        var output = Path.Combine(scope.Path, "invoice.pdf");
        File.WriteAllText(output, "existing");

        var run = ConsoleCapture.Run(() => new TemplateCommands().Render(
            InvoiceTemplate, InvoiceData("invoices.single.json"), output));

        await Assert.That(run.ExitCode).IsEqualTo(1);
        await Assert.That(run.Error).Contains($"Output file already exists: '{output}'. Use --force to overwrite.");
        await Assert.That(File.ReadAllText(output)).IsEqualTo("existing");
    }

    [Test]
    public async Task Render_ExistingOutputWithForce_ReturnsZeroAndOverwrites()
    {
        using var scope = new TempDirectory();
        var output = Path.Combine(scope.Path, "invoice.pdf");
        File.WriteAllText(output, "existing");

        var run = ConsoleCapture.Run(() => new TemplateCommands().Render(
            InvoiceTemplate, InvoiceData("invoices.single.json"), output, force: true));

        await Assert.That(run.ExitCode).IsEqualTo(0);
        await Assert.That(run.Error).IsEmpty();
        await Assert.That(PageCount(output)).IsEqualTo(1);
    }

    // ---- template validate ----

    [Test]
    public async Task Validate_ValidTemplate_ReturnsZero()
    {
        var run = ConsoleCapture.Run(() => new TemplateCommands().Validate(InvoiceTemplate));

        await Assert.That(run.ExitCode).IsEqualTo(0);
        await Assert.That(run.Error).IsEmpty();
        await Assert.That(run.Output).Contains("Template is valid.");
    }

    [Test]
    public async Task Validate_ValidTemplateWithData_ReturnsZero()
    {
        var run = ConsoleCapture.Run(
            () => new TemplateCommands().Validate(InvoiceTemplate, InvoiceData("invoices.batch.json")));

        await Assert.That(run.ExitCode).IsEqualTo(0);
        await Assert.That(run.Error).IsEmpty();
        await Assert.That(run.Output).Contains("Template is valid.");
    }

    [Test]
    public async Task Validate_InvalidTemplate_ReturnsOneWithErrorsOnStderr()
    {
        using var scope = new TempDirectory();
        var template = Path.Combine(scope.Path, "invalid.md");
        File.WriteAllText(template, InvalidTemplate);

        var run = ConsoleCapture.Run(() => new TemplateCommands().Validate(template));

        await Assert.That(run.ExitCode).IsEqualTo(1);
        await Assert.That(run.Error).Contains("Template validation failed:");
        await Assert.That(run.Error).Contains("- ");
        await Assert.That(run.Output).IsEmpty();
    }

    [Test]
    public async Task Validate_NonMarkdownTemplate_ReturnsOneWithErrorsOnStderr()
    {
        using var scope = new TempDirectory();
        var template = Path.Combine(scope.Path, "invoice.sbn");
        File.WriteAllText(template, "{{ invoiceNo }}");

        var run = ConsoleCapture.Run(() => new TemplateCommands().Validate(template));

        await Assert.That(run.ExitCode).IsEqualTo(1);
        await Assert.That(run.Error).Contains("Template validation failed:");
    }

    [Test]
    public async Task Validate_MissingTemplate_ReturnsOneWithMessageOnStderr()
    {
        using var scope = new TempDirectory();
        var missing = Path.Combine(scope.Path, "missing.md");

        var run = ConsoleCapture.Run(() => new TemplateCommands().Validate(missing));

        await Assert.That(run.ExitCode).IsEqualTo(1);
        await Assert.That(run.Error).Contains($"Input file was not found: '{missing}'.");
    }

    [Test]
    public async Task Validate_DataNotMatchingTemplate_ReturnsOneWithErrorsOnStderr()
    {
        using var scope = new TempDirectory();
        var data = Path.Combine(scope.Path, "data.json");
        File.WriteAllText(data, "[ 1, 2 ]");

        var run = ConsoleCapture.Run(() => new TemplateCommands().Validate(InvoiceTemplate, data));

        await Assert.That(run.ExitCode).IsEqualTo(1);
        await Assert.That(run.Error).Contains("Template validation failed:");
        await Assert.That(run.Error).Contains("Each record in the data payload array must be a JSON object; record 1 is Number");
    }

    // ---- template render --conformance ----

    [Test]
    public async Task Render_WithConformancePdfA3b_EveryOutputDeclaresPdfA3b()
    {
        using var scope = new TempDirectory();
        var outputDirectory = Path.Combine(scope.Path, "out");

        var run = ConsoleCapture.Run(() => new TemplateCommands().Render(
            InvoiceTemplate,
            InvoiceData("invoices.batch.json"),
            outputDirectory,
            name: "{invoiceNo}.pdf",
            conformance: "pdfa-3b"));

        await Assert.That(run.ExitCode).IsEqualTo(0);
        await Assert.That(run.Error).IsEmpty();
        var files = Directory.GetFiles(outputDirectory, "*.pdf");
        await Assert.That(files.Length > 1).IsTrue();
        foreach (var file in files)
        {
            using var pdf = new PdfArchiveReader(File.ReadAllBytes(file));
            await Assert.That(pdf.PdfAIdentification).IsEqualTo("3B");
            Assert.NotNull(pdf.OutputIntent);
        }
    }

    [Test]
    public async Task Render_WithConformancePdfA2b_DeclaresPdfA2b()
    {
        using var scope = new TempDirectory();
        var output = Path.Combine(scope.Path, "invoice.pdf");

        var run = ConsoleCapture.Run(() => new TemplateCommands().Render(
            InvoiceTemplate, InvoiceData("invoices.single.json"), output, conformance: "PDFA-2B"));

        await Assert.That(run.ExitCode).IsEqualTo(0);
        using var pdf = new PdfArchiveReader(File.ReadAllBytes(output));
        await Assert.That(pdf.PdfAIdentification).IsEqualTo("2B");
    }

    [Test]
    public async Task Render_WithConformanceAndAStandardFont_ReturnsOneAndWritesNothing()
    {
        using var scope = new TempDirectory();
        var template = Path.Combine(scope.Path, "plain.md");
        File.WriteAllText(template, "# Plain {{ number }}");
        var data = Path.Combine(scope.Path, "data.json");
        File.WriteAllText(data, """[{ "number": "1" }]""");
        var output = Path.Combine(scope.Path, "plain.pdf");

        var run = ConsoleCapture.Run(() => new TemplateCommands().Render(template, data, output, conformance: "pdfa-2b"));

        await Assert.That(run.ExitCode).IsEqualTo(1);
        await Assert.That(run.Error).Contains("PDF/A-2b requires every font to be embedded");
        await Assert.That(run.Error).Contains("Helvetica");
        await Assert.That(File.Exists(output)).IsFalse();
    }

    [Test]
    public async Task Render_WithAnUnknownConformance_ReturnsOneWithMessageOnStderr()
    {
        using var scope = new TempDirectory();
        var output = Path.Combine(scope.Path, "invoice.pdf");

        var run = ConsoleCapture.Run(() => new TemplateCommands().Render(
            InvoiceTemplate, InvoiceData("invoices.single.json"), output, conformance: "pdfa-1b"));

        await Assert.That(run.ExitCode).IsEqualTo(1);
        await Assert.That(run.Error).Contains("Unknown conformance level 'pdfa-1b'; use one of none, pdfa-2b, pdfa-3b.");
        await Assert.That(File.Exists(output)).IsFalse();
    }

    [Test]
    public async Task Validate_WithConformanceAndAStandardFont_ReturnsOne()
    {
        using var scope = new TempDirectory();
        var template = Path.Combine(scope.Path, "plain.md");
        File.WriteAllText(template, "# Plain");

        var run = ConsoleCapture.Run(() => new TemplateCommands().Validate(template, conformance: "pdfa-3b"));

        await Assert.That(run.ExitCode).IsEqualTo(1);
        await Assert.That(run.Error).Contains("PDF/A-3b requires every font to be embedded");
        await Assert.That(ConsoleCapture.Run(() => new TemplateCommands().Validate(InvoiceTemplate, conformance: "pdfa-3b")).ExitCode).IsEqualTo(0);
    }

    // ---- cancellation ----

    [Test]
    public async Task Split_Cancelled_ReturnsOneWithCancelledOnStderrAndWritesNothing()
    {
        using var scope = new TempDirectory();
        var input = CreatePdf(scope, "input.pdf", 3);

        var run = ConsoleCapture.Run(() => new PdfCommands().Split(
            input, "1,2-", cancellationToken: new CancellationToken(canceled: true)));

        await Assert.That(run.ExitCode).IsEqualTo(1);
        await Assert.That(run.Error.Trim()).IsEqualTo("Cancelled.");
        await Assert.That(Directory.GetFileSystemEntries(scope.Path)).IsEquivalentTo([input], CollectionOrdering.Matching);
    }

    [Test]
    public async Task Merge_Cancelled_ReturnsOneWithCancelledOnStderrAndWritesNothing()
    {
        using var scope = new TempDirectory();
        var first = CreatePdf(scope, "first.pdf", 1);
        var second = CreatePdf(scope, "second.pdf", 1);

        var run = ConsoleCapture.Run(() => new PdfCommands().Merge(
            [first, second], Path.Combine(scope.Path, "merged.pdf"), cancellationToken: new CancellationToken(canceled: true)));

        await Assert.That(run.ExitCode).IsEqualTo(1);
        await Assert.That(run.Error.Trim()).IsEqualTo("Cancelled.");
        await Assert.That(Directory.GetFileSystemEntries(scope.Path).Length).IsEqualTo(2);
    }

    [Test]
    public async Task Render_Cancelled_ReturnsOneWithCancelledOnStderrAndWritesNothing()
    {
        using var scope = new TempDirectory();

        var run = ConsoleCapture.Run(() => new TemplateCommands().Render(
            InvoiceTemplate,
            InvoiceData("invoices.batch.json"),
            Path.Combine(scope.Path, "out"),
            name: "{invoiceNo}.pdf",
            cancellationToken: new CancellationToken(canceled: true)));

        await Assert.That(run.ExitCode).IsEqualTo(1);
        await Assert.That(run.Error.Trim()).IsEqualTo("Cancelled.");
        await Assert.That(Directory.GetFileSystemEntries(scope.Path)).IsEmpty();
    }

    [Test]
    public async Task RunAsync_Cancelled_PassesTheTokenToTheActionAndReturnsOne()
    {
        using var scope = new TempDirectory();
        var input = CreatePdf(scope, "input.pdf", 3);
        using var output = new StringWriter();
        using var error = new StringWriter();

        var exitCode = await NetPdfCommandLine.RunAsync(
            ["split", input, "--ranges", "1,2-"],
            new InvocationConfiguration { Output = output, Error = error },
            cancellationToken: new CancellationToken(canceled: true));

        await Assert.That(exitCode).IsEqualTo(1);
        await Assert.That(error.ToString().Trim()).IsEqualTo("Cancelled.");
        await Assert.That(Directory.GetFileSystemEntries(scope.Path)).IsEquivalentTo([input], CollectionOrdering.Matching);
    }

    // ---- helpers ----

    private static string InvoiceTemplate => RepositoryPath("example", "invoices", "templates", "invoice.md");

    private static string InvoiceData(string fileName) => RepositoryPath("example", "invoices", "data", fileName);

    private static string RepositoryPath(params string[] parts)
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

        return Path.Combine([directory.FullName, .. parts]);
    }

    private static string CreatePdf(TempDirectory scope, string fileName, int pages)
    {
        var path = Path.Combine(scope.Path, fileName);
        using var builder = new PdfDocumentBuilder();
        for (var i = 0; i < pages; i++)
        {
            builder.AddPage(200, 200);
        }

        File.WriteAllBytes(path, builder.Build());
        return path;
    }

    private static int PageCount(string path)
    {
        using var document = PdfDocument.Open(path);
        return document.NumberOfPages;
    }
}

/// <summary>Runs an action with stdin, stdout and stderr redirected, and restores the console afterwards.</summary>
internal static class ConsoleCapture
{
    public static CommandRun Run(Func<int> command, string input = "")
    {
        var originalOut = Console.Out;
        var originalError = Console.Error;
        var originalIn = Console.In;
        using var output = new StringWriter();
        using var error = new StringWriter();
        using var reader = new StringReader(input);

        // The commands write to Console, so the capture replaces its writers (and restores them below); the tests
        // that use it run alone ([NotInParallel]).
#pragma warning disable TUnit0055
        Console.SetOut(output);
        Console.SetError(error);
        Console.SetIn(reader);
#pragma warning restore TUnit0055
        try
        {
            var exitCode = command();
            return new CommandRun(exitCode, output.ToString(), error.ToString());
        }
        finally
        {
#pragma warning disable TUnit0055
            Console.SetOut(originalOut);
            Console.SetError(originalError);
#pragma warning restore TUnit0055
            Console.SetIn(originalIn);
        }
    }
}

internal sealed record CommandRun(int ExitCode, string Output, string Error);
