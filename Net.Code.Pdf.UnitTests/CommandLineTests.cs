using System.CommandLine;
using Net.Code.Pdf.Commands;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Writer;

namespace Net.Code.Pdf.UnitTests;

/// <summary>
/// Runs the CLI commands in-process and checks their exit codes and their stdout/stderr messages. The commands
/// write to <see cref="Console"/>, which is process-wide, so these tests don't run in parallel with anything else.
/// </summary>
[Collection(ConsoleCollection.Name)]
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

    [Fact]
    public void Merge_ValidInputs_ReturnsZeroAndWritesOutput()
    {
        using var scope = new TempDirectory();
        var first = CreatePdf(scope, "first.pdf", 2);
        var second = CreatePdf(scope, "second.pdf", 1);
        var output = Path.Combine(scope.Path, "merged.pdf");

        var run = ConsoleCapture.Run(() => new PdfCommands().Merge([first, second], output));

        Assert.Equal(0, run.ExitCode);
        Assert.Empty(run.Error);
        Assert.Contains($"Merged 2 files into '{output}'.", run.Output);
        Assert.Equal(3, PageCount(output));
    }

    [Fact]
    public void Merge_OutputWithoutExtension_AddsPdfExtension()
    {
        using var scope = new TempDirectory();
        var first = CreatePdf(scope, "first.pdf", 1);
        var second = CreatePdf(scope, "second.pdf", 1);

        var run = ConsoleCapture.Run(
            () => new PdfCommands().Merge([first, second], Path.Combine(scope.Path, "merged")));

        Assert.Equal(0, run.ExitCode);
        Assert.Equal(2, PageCount(Path.Combine(scope.Path, "merged.pdf")));
    }

    [Fact]
    public void Merge_SingleInput_ReturnsOneWithMessageOnStderr()
    {
        using var scope = new TempDirectory();
        var first = CreatePdf(scope, "first.pdf", 1);
        var output = Path.Combine(scope.Path, "merged.pdf");

        var run = ConsoleCapture.Run(() => new PdfCommands().Merge([first], output));

        Assert.Equal(1, run.ExitCode);
        Assert.Contains("Merge requires at least two input files.", run.Error);
        Assert.Empty(run.Output);
        Assert.False(File.Exists(output));
    }

    [Fact]
    public void Merge_MissingInput_ReturnsOneWithMessageOnStderr()
    {
        using var scope = new TempDirectory();
        var first = CreatePdf(scope, "first.pdf", 1);
        var missing = Path.Combine(scope.Path, "missing.pdf");
        var output = Path.Combine(scope.Path, "merged.pdf");

        var run = ConsoleCapture.Run(() => new PdfCommands().Merge([first, missing], output));

        Assert.Equal(1, run.ExitCode);
        Assert.Contains($"Input file was not found: '{missing}'.", run.Error);
        Assert.False(File.Exists(output));
    }

    [Fact]
    public void Merge_CorruptInput_ReturnsOneAndWritesNothing()
    {
        using var scope = new TempDirectory();
        var first = CreatePdf(scope, "first.pdf", 1);
        var corrupt = Path.Combine(scope.Path, "corrupt.pdf");
        File.WriteAllText(corrupt, "this is not a PDF");
        var output = Path.Combine(scope.Path, "merged.pdf");

        var run = ConsoleCapture.Run(() => new PdfCommands().Merge([first, corrupt], output));

        Assert.Equal(1, run.ExitCode);
        Assert.NotEmpty(run.Error.Trim());
        Assert.False(File.Exists(output));
    }

    [Fact]
    public void Merge_ExistingOutputWithoutForce_ReturnsOneAndKeepsOutput()
    {
        using var scope = new TempDirectory();
        var first = CreatePdf(scope, "first.pdf", 1);
        var second = CreatePdf(scope, "second.pdf", 1);
        var output = CreatePdf(scope, "merged.pdf", 5);
        var original = File.ReadAllBytes(output);

        var run = ConsoleCapture.Run(() => new PdfCommands().Merge([first, second], output));

        Assert.Equal(1, run.ExitCode);
        Assert.Contains($"Output file already exists: '{output}'. Use --force to overwrite.", run.Error);
        Assert.Equal(original, File.ReadAllBytes(output));
    }

    [Fact]
    public void Merge_ExistingOutputWithForce_ReturnsZeroAndOverwrites()
    {
        using var scope = new TempDirectory();
        var first = CreatePdf(scope, "first.pdf", 1);
        var second = CreatePdf(scope, "second.pdf", 1);
        var output = CreatePdf(scope, "merged.pdf", 5);

        var run = ConsoleCapture.Run(() => new PdfCommands().Merge([first, second], output, force: true));

        Assert.Equal(0, run.ExitCode);
        Assert.Empty(run.Error);
        Assert.Equal(2, PageCount(output));
    }

    [Fact]
    public void Merge_OutputIsAnInput_ReturnsOneEvenWithForce()
    {
        using var scope = new TempDirectory();
        var first = CreatePdf(scope, "first.pdf", 1);
        var second = CreatePdf(scope, "second.pdf", 1);

        var run = ConsoleCapture.Run(() => new PdfCommands().Merge([first, second], first, force: true));

        Assert.Equal(1, run.ExitCode);
        Assert.Contains($"Output path cannot overwrite an input file: '{first}'.", run.Error);
        Assert.Equal(1, PageCount(first));
    }

    // ---- split ----

    [Fact]
    public void Split_ValidRanges_ReturnsZeroAndListsOutputs()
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

        Assert.Equal(0, run.ExitCode);
        Assert.Empty(run.Error);
        Assert.Contains("Created 2 files:", run.Output);
        Assert.All(expected, path => Assert.Contains(path, run.Output));
        Assert.Equal(2, PageCount(expected[0]));
        Assert.Equal(3, PageCount(expected[1]));
    }

    [Theory]
    [InlineData("a", "Suffix count (1) must match range count (2)")]
    [InlineData("a,b,c", "Suffix count (3) must match range count (2)")]
    [InlineData("a,A", "Duplicate suffix 'A' is not allowed")]
    [InlineData("a,,b", "Suffix list contains an empty value")]
    [InlineData("a,...", "Suffix '...' is empty without its trailing dots and spaces")]
    public void Split_InvalidSuffixes_ReturnsOneWithMessageOnStderrAndWritesNothing(string suffixes, string message)
    {
        using var scope = new TempDirectory();
        var input = CreatePdf(scope, "input.pdf", 3);

        var run = ConsoleCapture.Run(() => new PdfCommands().Split(
            input,
            "1,2-",
            output: Path.Combine(scope.Path, "part.pdf"),
            suffixes: suffixes));

        Assert.Equal(1, run.ExitCode);
        Assert.Contains(message, run.Error, StringComparison.Ordinal);
        Assert.Empty(run.Output);
        Assert.Equal([input], Directory.GetFiles(scope.Path));
    }

    [Fact]
    public void Split_InvalidRanges_ReturnsOneWithMessageOnStderr()
    {
        using var scope = new TempDirectory();
        var input = CreatePdf(scope, "input.pdf", 2);

        var run = ConsoleCapture.Run(() => new PdfCommands().Split(input, "abc"));

        Assert.Equal(1, run.ExitCode);
        Assert.NotEmpty(run.Error.Trim());
        Assert.Empty(run.Output);
        Assert.Equal([input], Directory.GetFiles(scope.Path));
    }

    [Fact]
    public void Split_RangeBeyondDocument_ReturnsOneWithMessageOnStderr()
    {
        using var scope = new TempDirectory();
        var input = CreatePdf(scope, "input.pdf", 2);

        var run = ConsoleCapture.Run(() => new PdfCommands().Split(input, "1-3"));

        Assert.Equal(1, run.ExitCode);
        Assert.Contains("outside the document page count (2)", run.Error);
    }

    [Fact]
    public void Split_MissingInput_ReturnsOneWithMessageOnStderr()
    {
        using var scope = new TempDirectory();
        var missing = Path.Combine(scope.Path, "missing.pdf");

        var run = ConsoleCapture.Run(() => new PdfCommands().Split(missing, "1-"));

        Assert.Equal(1, run.ExitCode);
        Assert.Contains($"Input file was not found: '{missing}'.", run.Error);
    }

    [Fact]
    public void Split_ExistingOutputWithoutForce_ReturnsOneAndKeepsOutput()
    {
        using var scope = new TempDirectory();
        var input = CreatePdf(scope, "input.pdf", 3);
        var existing = CreatePdf(scope, "part.1.pdf", 5);
        var original = File.ReadAllBytes(existing);

        // Without --suffixes the outputs are numbered: part.pdf gives part.1.pdf for the first range.
        var run = ConsoleCapture.Run(
            () => new PdfCommands().Split(input, "1-2", output: Path.Combine(scope.Path, "part.pdf")));

        Assert.Equal(1, run.ExitCode);
        Assert.Contains($"Output file already exists: '{existing}'. Use --force to overwrite.", run.Error);
        Assert.Equal(original, File.ReadAllBytes(existing));
    }

    [Fact]
    public void Split_ExistingOutputWithForce_ReturnsZeroAndOverwrites()
    {
        using var scope = new TempDirectory();
        var input = CreatePdf(scope, "input.pdf", 3);
        var existing = CreatePdf(scope, "part.1.pdf", 5);

        var run = ConsoleCapture.Run(
            () => new PdfCommands().Split(input, "1-2", output: Path.Combine(scope.Path, "part.pdf"), force: true));

        Assert.Equal(0, run.ExitCode);
        Assert.Empty(run.Error);
        Assert.Equal(2, PageCount(existing));
    }

    // ---- template render ----

    [Fact]
    public void Render_SingleRecord_ReturnsZeroAndWritesPdf()
    {
        using var scope = new TempDirectory();
        var output = Path.Combine(scope.Path, "invoice.pdf");

        var run = ConsoleCapture.Run(() => new TemplateCommands().Render(
            InvoiceTemplate, InvoiceData("invoices.single.json"), output));

        Assert.Equal(0, run.ExitCode);
        Assert.Empty(run.Error);
        Assert.Contains("Created 1 file(s):", run.Output);
        Assert.Contains(output, run.Output);
        Assert.Equal(1, PageCount(output));
    }

    [Fact]
    public void Render_BatchWithNamePattern_ReturnsZeroAndWritesOneFilePerRecord()
    {
        using var scope = new TempDirectory();
        var outputDirectory = Path.Combine(scope.Path, "out");

        var run = ConsoleCapture.Run(() => new TemplateCommands().Render(
            InvoiceTemplate, InvoiceData("invoices.batch.json"), outputDirectory, name: "{invoiceNo}.pdf"));

        Assert.Equal(0, run.ExitCode);
        Assert.Empty(run.Error);
        var files = Directory.GetFiles(outputDirectory, "*.pdf");
        Assert.True(files.Length > 1);
        Assert.Contains($"Created {files.Length} file(s):", run.Output);
    }

    [Fact]
    public void Render_DataFromStdin_ReturnsZeroAndWritesPdf()
    {
        using var scope = new TempDirectory();
        var output = Path.Combine(scope.Path, "invoice.pdf");
        var json = File.ReadAllText(InvoiceData("invoices.single.json"));

        var run = ConsoleCapture.Run(
            () => new TemplateCommands().Render(InvoiceTemplate, "-", output),
            input: json);

        Assert.Equal(0, run.ExitCode);
        Assert.Empty(run.Error);
        Assert.True(File.Exists(output));
    }

    [Fact]
    public void Render_MissingTemplate_ReturnsOneWithMessageOnStderr()
    {
        using var scope = new TempDirectory();
        var missing = Path.Combine(scope.Path, "missing.md");
        var output = Path.Combine(scope.Path, "invoice.pdf");

        var run = ConsoleCapture.Run(() => new TemplateCommands().Render(
            missing, InvoiceData("invoices.single.json"), output));

        Assert.Equal(1, run.ExitCode);
        Assert.Contains($"Input file was not found: '{missing}'.", run.Error);
        Assert.Empty(run.Output);
        Assert.False(File.Exists(output));
    }

    [Fact]
    public void Render_InvalidJson_ReturnsOneWithMessageOnStderr()
    {
        using var scope = new TempDirectory();
        var data = Path.Combine(scope.Path, "data.json");
        File.WriteAllText(data, "{ not json");
        var output = Path.Combine(scope.Path, "invoice.pdf");

        var run = ConsoleCapture.Run(() => new TemplateCommands().Render(InvoiceTemplate, data, output));

        Assert.Equal(1, run.ExitCode);
        Assert.Contains("Invalid JSON payload:", run.Error);
        Assert.False(File.Exists(output));
    }

    [Fact]
    public void Render_NonArrayPayload_ReturnsOneWithMessageOnStderr()
    {
        using var scope = new TempDirectory();
        var data = Path.Combine(scope.Path, "data.json");
        File.WriteAllText(data, """{ "invoiceNo": "X" }""");
        var output = Path.Combine(scope.Path, "invoice.pdf");

        var run = ConsoleCapture.Run(() => new TemplateCommands().Render(InvoiceTemplate, data, output));

        Assert.Equal(1, run.ExitCode);
        Assert.Contains("Data payload root must be a JSON array, not Object", run.Error);
        Assert.False(File.Exists(output));
    }

    [Fact]
    public void Render_ExistingOutputWithoutForce_ReturnsOneAndKeepsOutput()
    {
        using var scope = new TempDirectory();
        var output = Path.Combine(scope.Path, "invoice.pdf");
        File.WriteAllText(output, "existing");

        var run = ConsoleCapture.Run(() => new TemplateCommands().Render(
            InvoiceTemplate, InvoiceData("invoices.single.json"), output));

        Assert.Equal(1, run.ExitCode);
        Assert.Contains($"Output file already exists: '{output}'. Use --force to overwrite.", run.Error);
        Assert.Equal("existing", File.ReadAllText(output));
    }

    [Fact]
    public void Render_ExistingOutputWithForce_ReturnsZeroAndOverwrites()
    {
        using var scope = new TempDirectory();
        var output = Path.Combine(scope.Path, "invoice.pdf");
        File.WriteAllText(output, "existing");

        var run = ConsoleCapture.Run(() => new TemplateCommands().Render(
            InvoiceTemplate, InvoiceData("invoices.single.json"), output, force: true));

        Assert.Equal(0, run.ExitCode);
        Assert.Empty(run.Error);
        Assert.Equal(1, PageCount(output));
    }

    // ---- template validate ----

    [Fact]
    public void Validate_ValidTemplate_ReturnsZero()
    {
        var run = ConsoleCapture.Run(() => new TemplateCommands().Validate(InvoiceTemplate));

        Assert.Equal(0, run.ExitCode);
        Assert.Empty(run.Error);
        Assert.Contains("Template is valid.", run.Output);
    }

    [Fact]
    public void Validate_ValidTemplateWithData_ReturnsZero()
    {
        var run = ConsoleCapture.Run(
            () => new TemplateCommands().Validate(InvoiceTemplate, InvoiceData("invoices.batch.json")));

        Assert.Equal(0, run.ExitCode);
        Assert.Empty(run.Error);
        Assert.Contains("Template is valid.", run.Output);
    }

    [Fact]
    public void Validate_InvalidTemplate_ReturnsOneWithErrorsOnStderr()
    {
        using var scope = new TempDirectory();
        var template = Path.Combine(scope.Path, "invalid.md");
        File.WriteAllText(template, InvalidTemplate);

        var run = ConsoleCapture.Run(() => new TemplateCommands().Validate(template));

        Assert.Equal(1, run.ExitCode);
        Assert.Contains("Template validation failed:", run.Error);
        Assert.Contains("- ", run.Error);
        Assert.Empty(run.Output);
    }

    [Fact]
    public void Validate_NonMarkdownTemplate_ReturnsOneWithErrorsOnStderr()
    {
        using var scope = new TempDirectory();
        var template = Path.Combine(scope.Path, "invoice.sbn");
        File.WriteAllText(template, "{{ invoiceNo }}");

        var run = ConsoleCapture.Run(() => new TemplateCommands().Validate(template));

        Assert.Equal(1, run.ExitCode);
        Assert.Contains("Template validation failed:", run.Error);
    }

    [Fact]
    public void Validate_MissingTemplate_ReturnsOneWithMessageOnStderr()
    {
        using var scope = new TempDirectory();
        var missing = Path.Combine(scope.Path, "missing.md");

        var run = ConsoleCapture.Run(() => new TemplateCommands().Validate(missing));

        Assert.Equal(1, run.ExitCode);
        Assert.Contains($"Input file was not found: '{missing}'.", run.Error);
    }

    [Fact]
    public void Validate_DataNotMatchingTemplate_ReturnsOneWithErrorsOnStderr()
    {
        using var scope = new TempDirectory();
        var data = Path.Combine(scope.Path, "data.json");
        File.WriteAllText(data, "[ 1, 2 ]");

        var run = ConsoleCapture.Run(() => new TemplateCommands().Validate(InvoiceTemplate, data));

        Assert.Equal(1, run.ExitCode);
        Assert.Contains("Template validation failed:", run.Error);
        Assert.Contains("Each record in the data payload array must be a JSON object; record 1 is Number", run.Error);
    }

    // ---- template render --conformance ----

    [Fact]
    public void Render_WithConformancePdfA3b_EveryOutputDeclaresPdfA3b()
    {
        using var scope = new TempDirectory();
        var outputDirectory = Path.Combine(scope.Path, "out");

        var run = ConsoleCapture.Run(() => new TemplateCommands().Render(
            InvoiceTemplate,
            InvoiceData("invoices.batch.json"),
            outputDirectory,
            name: "{invoiceNo}.pdf",
            conformance: "pdfa-3b"));

        Assert.Equal(0, run.ExitCode);
        Assert.Empty(run.Error);
        var files = Directory.GetFiles(outputDirectory, "*.pdf");
        Assert.True(files.Length > 1);
        Assert.All(files, file =>
        {
            using var pdf = new PdfArchiveReader(File.ReadAllBytes(file));
            Assert.Equal("3B", pdf.PdfAIdentification);
            Assert.NotNull(pdf.OutputIntent);
        });
    }

    [Fact]
    public void Render_WithConformancePdfA2b_DeclaresPdfA2b()
    {
        using var scope = new TempDirectory();
        var output = Path.Combine(scope.Path, "invoice.pdf");

        var run = ConsoleCapture.Run(() => new TemplateCommands().Render(
            InvoiceTemplate, InvoiceData("invoices.single.json"), output, conformance: "PDFA-2B"));

        Assert.Equal(0, run.ExitCode);
        using var pdf = new PdfArchiveReader(File.ReadAllBytes(output));
        Assert.Equal("2B", pdf.PdfAIdentification);
    }

    [Fact]
    public void Render_WithConformanceAndAStandardFont_ReturnsOneAndWritesNothing()
    {
        using var scope = new TempDirectory();
        var template = Path.Combine(scope.Path, "plain.md");
        File.WriteAllText(template, "# Plain {{ number }}");
        var data = Path.Combine(scope.Path, "data.json");
        File.WriteAllText(data, """[{ "number": "1" }]""");
        var output = Path.Combine(scope.Path, "plain.pdf");

        var run = ConsoleCapture.Run(() => new TemplateCommands().Render(template, data, output, conformance: "pdfa-2b"));

        Assert.Equal(1, run.ExitCode);
        Assert.Contains("PDF/A-2b requires every font to be embedded", run.Error);
        Assert.Contains("Helvetica", run.Error);
        Assert.False(File.Exists(output));
    }

    [Fact]
    public void Render_WithAnUnknownConformance_ReturnsOneWithMessageOnStderr()
    {
        using var scope = new TempDirectory();
        var output = Path.Combine(scope.Path, "invoice.pdf");

        var run = ConsoleCapture.Run(() => new TemplateCommands().Render(
            InvoiceTemplate, InvoiceData("invoices.single.json"), output, conformance: "pdfa-1b"));

        Assert.Equal(1, run.ExitCode);
        Assert.Contains("Unknown conformance level 'pdfa-1b'; use one of none, pdfa-2b, pdfa-3b.", run.Error);
        Assert.False(File.Exists(output));
    }

    [Fact]
    public void Validate_WithConformanceAndAStandardFont_ReturnsOne()
    {
        using var scope = new TempDirectory();
        var template = Path.Combine(scope.Path, "plain.md");
        File.WriteAllText(template, "# Plain");

        var run = ConsoleCapture.Run(() => new TemplateCommands().Validate(template, conformance: "pdfa-3b"));

        Assert.Equal(1, run.ExitCode);
        Assert.Contains("PDF/A-3b requires every font to be embedded", run.Error);
        Assert.Equal(0, ConsoleCapture.Run(() => new TemplateCommands().Validate(InvoiceTemplate, conformance: "pdfa-3b")).ExitCode);
    }

    // ---- cancellation ----

    [Fact]
    public void Split_Cancelled_ReturnsOneWithCancelledOnStderrAndWritesNothing()
    {
        using var scope = new TempDirectory();
        var input = CreatePdf(scope, "input.pdf", 3);

        var run = ConsoleCapture.Run(() => new PdfCommands().Split(
            input, "1,2-", cancellationToken: new CancellationToken(canceled: true)));

        Assert.Equal(1, run.ExitCode);
        Assert.Equal("Cancelled.", run.Error.Trim());
        Assert.Equal([input], Directory.GetFileSystemEntries(scope.Path));
    }

    [Fact]
    public void Merge_Cancelled_ReturnsOneWithCancelledOnStderrAndWritesNothing()
    {
        using var scope = new TempDirectory();
        var first = CreatePdf(scope, "first.pdf", 1);
        var second = CreatePdf(scope, "second.pdf", 1);

        var run = ConsoleCapture.Run(() => new PdfCommands().Merge(
            [first, second], Path.Combine(scope.Path, "merged.pdf"), cancellationToken: new CancellationToken(canceled: true)));

        Assert.Equal(1, run.ExitCode);
        Assert.Equal("Cancelled.", run.Error.Trim());
        Assert.Equal(2, Directory.GetFileSystemEntries(scope.Path).Length);
    }

    [Fact]
    public void Render_Cancelled_ReturnsOneWithCancelledOnStderrAndWritesNothing()
    {
        using var scope = new TempDirectory();

        var run = ConsoleCapture.Run(() => new TemplateCommands().Render(
            InvoiceTemplate,
            InvoiceData("invoices.batch.json"),
            Path.Combine(scope.Path, "out"),
            name: "{invoiceNo}.pdf",
            cancellationToken: new CancellationToken(canceled: true)));

        Assert.Equal(1, run.ExitCode);
        Assert.Equal("Cancelled.", run.Error.Trim());
        Assert.Empty(Directory.GetFileSystemEntries(scope.Path));
    }

    [Fact]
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

        Assert.Equal(1, exitCode);
        Assert.Equal("Cancelled.", error.ToString().Trim());
        Assert.Equal([input], Directory.GetFileSystemEntries(scope.Path));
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

[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class ConsoleCollection
{
    public const string Name = "Console";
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

        Console.SetOut(output);
        Console.SetError(error);
        Console.SetIn(reader);
        try
        {
            var exitCode = command();
            return new CommandRun(exitCode, output.ToString(), error.ToString());
        }
        finally
        {
            Console.SetOut(originalOut);
            Console.SetError(originalError);
            Console.SetIn(originalIn);
        }
    }
}

internal sealed record CommandRun(int ExitCode, string Output, string Error);
