using System.CommandLine;
using Net.Code.Pdf.Commands;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Writer;

namespace Net.Code.Pdf.UnitTests;

/// <summary>
/// Runs the real <c>netpdf</c> command line in-process: System.CommandLine parses the arguments and invokes the
/// command, with stdin, stdout and stderr given to it (not the global <see cref="Console"/>).
/// </summary>
public sealed class CommandLineParserTests
{
    // ---- command surface ----

    [Test]
    [Arguments("merge", "--output,--force")]
    [Arguments("split", "--ranges,--output,--suffixes,--force")]
    [Arguments("template render", "--template,--data,--output,--name,--force,--conformance,--tagged,--accessibility,--assets,--report,--check,--merged,--double-sided")]
    [Arguments("template layout", "--template,--data,--record,--conformance,--assets")]
    [Arguments("template check", "--template,--data,--cases,--format,--conformance,--assets")]
    [Arguments("template cases", "--template,--sample,--output,--many,--force")]
    [Arguments("template validate", "--template,--data,--conformance,--accessibility,--assets,--warnings-as-errors,--format")]
    [Arguments("template explain", "--template,--effective")]
    [Arguments("template fix", "--template,--unsafe,--dry-run")]
    public async Task Command_HasExactlyTheDocumentedOptions(string path, string options)
    {
        var command = Find(path);

        var names = command.Options.Select(o => o.Name).Where(n => n != "--help").ToArray();

        await Assert.That(names).IsEquivalentTo(options.Split(','), CollectionOrdering.Matching);
    }

    [Test]
    [Arguments("merge", "inputs")]
    [Arguments("split", "input")]
    [Arguments("template render", "")]
    [Arguments("template validate", "")]
    [Arguments("template explain", "")]
    [Arguments("template layout", "")]
    [Arguments("template check", "")]
    [Arguments("template cases", "")]
    [Arguments("template fix", "")]
    public async Task Command_HasExactlyTheDocumentedArguments(string path, string arguments)
    {
        var command = Find(path);

        await Assert.That(command.Arguments.Select(a => a.Name).ToArray()).IsEquivalentTo(arguments.Split(',', StringSplitOptions.RemoveEmptyEntries), CollectionOrdering.Matching);
    }

    [Test]
    [Arguments("merge", "--output", true)]
    [Arguments("merge", "--force", false)]
    [Arguments("split", "--ranges", true)]
    [Arguments("split", "--output", false)]
    [Arguments("split", "--suffixes", false)]
    [Arguments("template render", "--template", true)]
    [Arguments("template render", "--data", false)]
    [Arguments("template render", "--output", true)]
    [Arguments("template render", "--name", false)]
    [Arguments("template render", "--conformance", false)]
    [Arguments("template render", "--assets", false)]
    [Arguments("template render", "--report", false)]
    [Arguments("template layout", "--template", true)]
    [Arguments("template layout", "--data", false)]
    [Arguments("template layout", "--record", false)]
    [Arguments("template render", "--check", false)]
    [Arguments("template check", "--template", true)]
    [Arguments("template check", "--data", false)]
    [Arguments("template check", "--cases", false)]
    [Arguments("template check", "--format", false)]
    [Arguments("template cases", "--template", true)]
    [Arguments("template cases", "--output", true)]
    [Arguments("template cases", "--sample", false)]
    [Arguments("template cases", "--many", false)]
    [Arguments("template validate", "--template", true)]
    [Arguments("template validate", "--data", false)]
    [Arguments("template validate", "--conformance", false)]
    [Arguments("template validate", "--assets", false)]
    [Arguments("template validate", "--warnings-as-errors", false)]
    [Arguments("template validate", "--format", false)]
    [Arguments("template explain", "--template", true)]
    [Arguments("template explain", "--effective", false)]
    [Arguments("template fix", "--template", true)]
    [Arguments("template fix", "--unsafe", false)]
    [Arguments("template fix", "--dry-run", false)]
    public async Task Option_IsRequiredOnlyWhenItHasNoDefault(string path, string option, bool required)
    {
        await Assert.That(Find(path).Options.Single(o => o.Name == option).Required).IsEqualTo(required);
    }

    // ---- merge / split ----

    [Test]
    public async Task Merge_ParsesInputsAndOutput()
    {
        using var scope = new TempDirectory();
        var first = CreatePdf(scope, "first.pdf", 2);
        var second = CreatePdf(scope, "second.pdf", 1);
        var output = Path.Combine(scope.Path, "merged.pdf");

        var run = Cli.Run("merge", first, second, "--output", output);

        await Assert.That(run.ExitCode).IsEqualTo(0);
        await Assert.That(run.Error).IsEmpty();
        await Assert.That(run.Output).Contains($"Merged 2 files into '{output}'.");
        await Assert.That(PageCount(output)).IsEqualTo(3);
    }

    [Test]
    public async Task Merge_InputsAfterDoubleDash_MayStartWithADash()
    {
        // Relative names: an absolute path never starts with '-'. They live in the current directory for this test.
        using var scope = new TempDirectory();
        var id = Guid.NewGuid().ToString("N");
        var first = $"-netpdf-{id}-a.pdf";
        var second = $"-netpdf-{id}-b.pdf";
        var output = Path.Combine(scope.Path, "merged.pdf");
        try
        {
            File.Copy(CreatePdf(scope, "a.pdf", 2), first);
            File.Copy(CreatePdf(scope, "b.pdf", 1), second);

            var run = Cli.Run("merge", "--output", output, "--", first, second);

            await Assert.That(run.ExitCode).IsEqualTo(0);
            await Assert.That(run.Error).IsEmpty();
            await Assert.That(PageCount(output)).IsEqualTo(3);
        }
        finally
        {
            File.Delete(first);
            File.Delete(second);
        }
    }

    [Test]
    public async Task Merge_DashTokenBeforeDoubleDash_IsStillAnUnknownOption()
    {
        using var scope = new TempDirectory();
        var output = Path.Combine(scope.Path, "merged.pdf");

        var run = Cli.Run("merge", "-first.pdf", "--output", output, "--", "-second.pdf");

        await Assert.That(run.ExitCode).IsEqualTo(1);
        await Assert.That(run.Error).Contains("Unrecognized command or argument '-first.pdf'", StringComparison.Ordinal);
        await Assert.That(run.Error).DoesNotContain("'-second.pdf'", StringComparison.Ordinal);
        await Assert.That(File.Exists(output)).IsFalse();
    }

    [Test]
    public async Task Merge_MisspelledOption_IsAnUnknownOptionNotAnInput()
    {
        using var scope = new TempDirectory();
        var first = CreatePdf(scope, "first.pdf", 1);
        var second = CreatePdf(scope, "second.pdf", 1);

        var run = Cli.Run("merge", first, second, "--outptu", Path.Combine(scope.Path, "x.pdf"), "--output", Path.Combine(scope.Path, "o.pdf"));

        await Assert.That(run.ExitCode).IsEqualTo(1);
        await Assert.That(run.Error).Contains("Unrecognized command or argument '--outptu'", StringComparison.Ordinal);
    }

    [Test]
    public async Task Merge_ExistingOutput_FailsWithoutForceAndOverwritesWithForce()
    {
        using var scope = new TempDirectory();
        var first = CreatePdf(scope, "first.pdf", 1);
        var second = CreatePdf(scope, "second.pdf", 1);
        var output = CreatePdf(scope, "merged.pdf", 5);

        var withoutForce = Cli.Run("merge", first, second, "--output", output);
        await Assert.That(withoutForce.ExitCode).IsEqualTo(1);
        await Assert.That(withoutForce.Error).Contains($"Output file already exists: '{output}'. Use --force to overwrite.");
        await Assert.That(PageCount(output)).IsEqualTo(5);

        var withForce = Cli.Run("merge", first, second, "--output", output, "--force");
        await Assert.That(withForce.ExitCode).IsEqualTo(0);
        await Assert.That(withForce.Error).IsEmpty();
        await Assert.That(PageCount(output)).IsEqualTo(2);
    }

    [Test]
    public async Task Split_ParsesRangesOutputSuffixesAndForce()
    {
        using var scope = new TempDirectory();
        var input = CreatePdf(scope, "input.pdf", 5);
        var existing = CreatePdf(scope, "part.a.pdf", 4);
        var expected = new[] { existing, Path.Combine(scope.Path, "part.b.pdf") };

        var run = Cli.Run(
            "split", input, "--ranges", "1-2,3-", "--output", Path.Combine(scope.Path, "part.pdf"),
            "--suffixes", "a,b", "--force");

        await Assert.That(run.ExitCode).IsEqualTo(0);
        await Assert.That(run.Error).IsEmpty();
        await Assert.That(run.Output).Contains("Created 2 files:");
        await Assert.That(PageCount(expected[0])).IsEqualTo(2);
        await Assert.That(PageCount(expected[1])).IsEqualTo(3);
    }

    [Test]
    public async Task Split_ExistingOutputWithoutForce_ReturnsOne()
    {
        using var scope = new TempDirectory();
        var input = CreatePdf(scope, "input.pdf", 3);
        var existing = CreatePdf(scope, "input.1.pdf", 5);

        var run = Cli.Run("split", input, "--ranges", "1-2");

        await Assert.That(run.ExitCode).IsEqualTo(1);
        await Assert.That(run.Error).Contains($"Output file already exists: '{existing}'. Use --force to overwrite.");
        await Assert.That(PageCount(existing)).IsEqualTo(5);
    }

    // ---- template render / validate ----

    [Test]
    public async Task Render_ParsesEveryOption()
    {
        using var scope = new TempDirectory();
        var outputDirectory = Path.Combine(scope.Path, "out");

        var run = Cli.Run(
            "template", "render",
            "--template", InvoiceTemplate,
            "--data", InvoiceData("invoices.batch.json"),
            "--output", outputDirectory,
            "--name", "{invoiceNo}.pdf",
            "--force",
            "--conformance", "pdfa-3b");

        await Assert.That(run.ExitCode).IsEqualTo(0);
        await Assert.That(run.Error).IsEmpty();
        var files = Directory.GetFiles(outputDirectory, "*.pdf");
        await Assert.That(files.Length > 1).IsTrue();
        await Assert.That(run.Output).Contains($"Created {files.Length} file(s):");
        foreach (var file in files)
        {
            using var pdf = new PdfArchiveReader(File.ReadAllBytes(file));
            await Assert.That(pdf.PdfAIdentification).IsEqualTo("3B");
        }
    }

    [Test]
    public async Task Render_DataDashReadsTheGivenStdin()
    {
        using var scope = new TempDirectory();
        var output = Path.Combine(scope.Path, "invoice.pdf");
        var json = File.ReadAllText(InvoiceData("invoices.single.json"));

        var run = Cli.RunWithInput(json, "template", "render", "--template", InvoiceTemplate, "--data", "-", "--output", output);

        await Assert.That(run.ExitCode).IsEqualTo(0);
        await Assert.That(run.Error).IsEmpty();
        await Assert.That(PageCount(output)).IsEqualTo(1);
    }

    [Test]
    public async Task Render_ExistingOutputWithForce_Overwrites()
    {
        using var scope = new TempDirectory();
        var output = Path.Combine(scope.Path, "invoice.pdf");
        File.WriteAllText(output, "existing");
        string[] args = ["template", "render", "--template", InvoiceTemplate, "--data", InvoiceData("invoices.single.json"), "--output", output];

        var withoutForce = Cli.Run(args);
        await Assert.That(withoutForce.ExitCode).IsEqualTo(1);
        await Assert.That(withoutForce.Error).Contains("Use --force to overwrite.");
        await Assert.That(File.ReadAllText(output)).IsEqualTo("existing");

        var withForce = Cli.Run([.. args, "--force"]);
        await Assert.That(withForce.ExitCode).IsEqualTo(0);
        await Assert.That(PageCount(output)).IsEqualTo(1);
    }

    [Test]
    public async Task Render_UnknownConformance_ReturnsOneWithMessageOnStderr()
    {
        using var scope = new TempDirectory();
        var output = Path.Combine(scope.Path, "invoice.pdf");

        var run = Cli.Run(
            "template", "render", "--template", InvoiceTemplate, "--data", InvoiceData("invoices.single.json"),
            "--output", output, "--conformance", "pdfa-1b");

        await Assert.That(run.ExitCode).IsEqualTo(1);
        await Assert.That(run.Error).Contains("Unknown conformance level 'pdfa-1b'");
        await Assert.That(File.Exists(output)).IsFalse();
    }

    [Test]
    public async Task Validate_ParsesEveryOption()
    {
        var run = Cli.Run(
            "template", "validate", "--template", InvoiceTemplate, "--data", InvoiceData("invoices.batch.json"),
            "--conformance", "pdfa-2b");

        await Assert.That(run.ExitCode).IsEqualTo(0);
        await Assert.That(run.Error).IsEmpty();
        await Assert.That(run.Output).Contains("Template is valid.");
    }

    [Test]
    public async Task Validate_DataDashReadsTheGivenStdin()
    {
        var run = Cli.RunWithInput("[ 1 ]", "template", "validate", "--template", InvoiceTemplate, "--data", "-");

        await Assert.That(run.ExitCode).IsEqualTo(1);
        await Assert.That(run.Error).Contains("Each record in the data payload array must be a JSON object; record 1 is Number");
    }

    // ---- parse errors and help ----

    [Test]
    [Arguments("merge", "a.pdf", "b.pdf", "--output", "out.pdf", "--bogus")]
    [Arguments("split", "a.pdf", "--ranges", "1-", "--bogus")]
    [Arguments("template", "render", "--template", "t.md", "--data", "d.json", "--output", "o.pdf", "--bogus")]
    [Arguments("template", "validate", "--template", "t.md", "--bogus")]
    [Arguments("--bogus")]
    public async Task UnknownOption_ReturnsNonZeroWithErrorOnStderr(params string[] args)
    {
        var run = Cli.Run(args);

        await Assert.That(run.ExitCode).IsNotEqualTo(0);
        await Assert.That(run.Error).Contains("'--bogus'");
    }

    [Test]
    [Arguments("Option '--output' is required.", "merge", "a.pdf", "b.pdf")]
    [Arguments("Option '--ranges' is required.", "split", "a.pdf")]
    [Arguments("Option '--template' is required.", "template", "validate")]
    [Arguments("Option '--template' is required.", "template", "explain")]
    [Arguments("Option '--output' is required.", "template", "render", "--template", "t.md")]
    public async Task MissingRequiredOption_ReturnsOneWithErrorOnStderr(string message, params string[] args)
    {
        var run = Cli.Run(args);

        await Assert.That(run.ExitCode).IsEqualTo(1);
        await Assert.That(run.Error).Contains(message);
    }

    [Test]
    [Arguments("--help")]
    [Arguments("-h")]
    public async Task Help_ListsTheCommands(string help)
    {
        var run = Cli.Run(help);

        await Assert.That(run.ExitCode).IsEqualTo(0);
        await Assert.That(run.Error).IsEmpty();
        await Assert.That(run.Output).Contains("merge");
        await Assert.That(run.Output).Contains("Merge multiple PDF files into a single output file.");
        await Assert.That(run.Output).Contains("Split a PDF file into separate files by page ranges.");
        await Assert.That(run.Output).Contains("Template-based PDF generation commands.");
    }

    [Test]
    [Arguments("merge", "Input PDF files in merge order.", "--output", "--force")]
    [Arguments("split", "Comma-separated ranges: 3-5, -5, 5-, or -.", "--suffixes", "--force")]
    [Arguments("template render", "without it, one empty record (as [{}])", "--name", "--conformance")]
    [Arguments("template validate", "Also check that the template can be rendered as pdfa-2b or pdfa-3b.", "--data", "--template")]
    public async Task Help_DescribesTheCommandsOptions(string path, string description, string option1, string option2)
    {
        var run = Cli.Run([.. path.Split(' '), "--help"]);

        await Assert.That(run.ExitCode).IsEqualTo(0);
        await Assert.That(run.Error).IsEmpty();
        await Assert.That(run.Output).Contains(description);
        await Assert.That(run.Output).Contains(option1);
        await Assert.That(run.Output).Contains(option2);
    }

    // ---- helpers ----

    private static Command Find(string path)
    {
        Command command = NetPdfCommandLine.Create();
        foreach (var name in path.Split(' '))
        {
            command = command.Subcommands.Single(c => c.Name == name);
        }

        return command;
    }

    private static string InvoiceTemplate => RepositoryPath("example", "invoices", "templates", "invoice.md");

    private static string InvoiceData(string fileName) => RepositoryPath("example", "invoices", "data", fileName);

    private static string RepositoryPath(params string[] parts)
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "Net.Code.Pdf.slnx")))
        {
            directory = directory.Parent;
        }

        return directory is null
            ? throw new InvalidOperationException("Repository root (Net.Code.Pdf.slnx) not found.")
            : Path.Combine([directory.FullName, .. parts]);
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

    /// <summary>Parses and invokes the command line with its own stdin, stdout and stderr.</summary>
    private static class Cli
    {
        public static CommandRun Run(params string[] args) => RunWithInput(string.Empty, args);

        public static CommandRun RunWithInput(string input, params string[] args)
        {
            using var output = new StringWriter();
            using var error = new StringWriter();
            using var reader = new StringReader(input);

            var exitCode = NetPdfCommandLine.Run(
                args,
                new InvocationConfiguration { Output = output, Error = error },
                reader);

            return new CommandRun(exitCode, output.ToString(), error.ToString());
        }
    }
}
