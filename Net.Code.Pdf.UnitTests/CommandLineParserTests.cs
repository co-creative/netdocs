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

    [Theory]
    [InlineData("merge", "--output,--force")]
    [InlineData("split", "--ranges,--output,--suffixes,--force")]
    [InlineData("template render", "--template,--data,--output,--name,--force,--conformance,--tagged,--accessibility,--assets,--report,--check")]
    [InlineData("template layout", "--template,--data,--index,--conformance,--assets")]
    [InlineData("template check", "--template,--data,--cases,--format,--conformance,--assets")]
    [InlineData("template cases", "--template,--sample,--output,--many,--force")]
    [InlineData("template validate", "--template,--data,--conformance,--accessibility,--assets,--warnings-as-errors,--format")]
    [InlineData("template explain", "--template,--effective")]
    [InlineData("template fix", "--template,--unsafe,--dry-run")]
    public void Command_HasExactlyTheDocumentedOptions(string path, string options)
    {
        var command = Find(path);

        var names = command.Options.Select(o => o.Name).Where(n => n != "--help").ToArray();

        Assert.Equal(options.Split(','), names);
    }

    [Theory]
    [InlineData("merge", "inputs")]
    [InlineData("split", "input")]
    [InlineData("template render", "")]
    [InlineData("template validate", "")]
    [InlineData("template explain", "")]
    [InlineData("template layout", "")]
    [InlineData("template check", "")]
    [InlineData("template cases", "")]
    [InlineData("template fix", "")]
    public void Command_HasExactlyTheDocumentedArguments(string path, string arguments)
    {
        var command = Find(path);

        Assert.Equal(
            arguments.Split(',', StringSplitOptions.RemoveEmptyEntries),
            command.Arguments.Select(a => a.Name).ToArray());
    }

    [Theory]
    [InlineData("merge", "--output", true)]
    [InlineData("merge", "--force", false)]
    [InlineData("split", "--ranges", true)]
    [InlineData("split", "--output", false)]
    [InlineData("split", "--suffixes", false)]
    [InlineData("template render", "--template", true)]
    [InlineData("template render", "--data", true)]
    [InlineData("template render", "--output", true)]
    [InlineData("template render", "--name", false)]
    [InlineData("template render", "--conformance", false)]
    [InlineData("template render", "--assets", false)]
    [InlineData("template render", "--report", false)]
    [InlineData("template layout", "--template", true)]
    [InlineData("template layout", "--data", true)]
    [InlineData("template layout", "--index", false)]
    [InlineData("template render", "--check", false)]
    [InlineData("template check", "--template", true)]
    [InlineData("template check", "--data", false)]
    [InlineData("template check", "--cases", false)]
    [InlineData("template check", "--format", false)]
    [InlineData("template cases", "--template", true)]
    [InlineData("template cases", "--output", true)]
    [InlineData("template cases", "--sample", false)]
    [InlineData("template cases", "--many", false)]
    [InlineData("template validate", "--template", true)]
    [InlineData("template validate", "--data", false)]
    [InlineData("template validate", "--conformance", false)]
    [InlineData("template validate", "--assets", false)]
    [InlineData("template validate", "--warnings-as-errors", false)]
    [InlineData("template validate", "--format", false)]
    [InlineData("template explain", "--template", true)]
    [InlineData("template explain", "--effective", false)]
    [InlineData("template fix", "--template", true)]
    [InlineData("template fix", "--unsafe", false)]
    [InlineData("template fix", "--dry-run", false)]
    public void Option_IsRequiredOnlyWhenItHasNoDefault(string path, string option, bool required)
    {
        Assert.Equal(required, Find(path).Options.Single(o => o.Name == option).Required);
    }

    // ---- merge / split ----

    [Fact]
    public void Merge_ParsesInputsAndOutput()
    {
        using var scope = new TempDirectory();
        var first = CreatePdf(scope, "first.pdf", 2);
        var second = CreatePdf(scope, "second.pdf", 1);
        var output = Path.Combine(scope.Path, "merged.pdf");

        var run = Cli.Run("merge", first, second, "--output", output);

        Assert.Equal(0, run.ExitCode);
        Assert.Empty(run.Error);
        Assert.Contains($"Merged 2 files into '{output}'.", run.Output);
        Assert.Equal(3, PageCount(output));
    }

    [Fact]
    public void Merge_InputsAfterDoubleDash_MayStartWithADash()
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

            Assert.Equal(0, run.ExitCode);
            Assert.Empty(run.Error);
            Assert.Equal(3, PageCount(output));
        }
        finally
        {
            File.Delete(first);
            File.Delete(second);
        }
    }

    [Fact]
    public void Merge_DashTokenBeforeDoubleDash_IsStillAnUnknownOption()
    {
        using var scope = new TempDirectory();
        var output = Path.Combine(scope.Path, "merged.pdf");

        var run = Cli.Run("merge", "-first.pdf", "--output", output, "--", "-second.pdf");

        Assert.Equal(1, run.ExitCode);
        Assert.Contains("Unrecognized command or argument '-first.pdf'", run.Error, StringComparison.Ordinal);
        Assert.DoesNotContain("'-second.pdf'", run.Error, StringComparison.Ordinal);
        Assert.False(File.Exists(output));
    }

    [Fact]
    public void Merge_MisspelledOption_IsAnUnknownOptionNotAnInput()
    {
        using var scope = new TempDirectory();
        var first = CreatePdf(scope, "first.pdf", 1);
        var second = CreatePdf(scope, "second.pdf", 1);

        var run = Cli.Run("merge", first, second, "--outptu", Path.Combine(scope.Path, "x.pdf"), "--output", Path.Combine(scope.Path, "o.pdf"));

        Assert.Equal(1, run.ExitCode);
        Assert.Contains("Unrecognized command or argument '--outptu'", run.Error, StringComparison.Ordinal);
    }

    [Fact]
    public void Merge_ExistingOutput_FailsWithoutForceAndOverwritesWithForce()
    {
        using var scope = new TempDirectory();
        var first = CreatePdf(scope, "first.pdf", 1);
        var second = CreatePdf(scope, "second.pdf", 1);
        var output = CreatePdf(scope, "merged.pdf", 5);

        var withoutForce = Cli.Run("merge", first, second, "--output", output);
        Assert.Equal(1, withoutForce.ExitCode);
        Assert.Contains($"Output file already exists: '{output}'. Use --force to overwrite.", withoutForce.Error);
        Assert.Equal(5, PageCount(output));

        var withForce = Cli.Run("merge", first, second, "--output", output, "--force");
        Assert.Equal(0, withForce.ExitCode);
        Assert.Empty(withForce.Error);
        Assert.Equal(2, PageCount(output));
    }

    [Fact]
    public void Split_ParsesRangesOutputSuffixesAndForce()
    {
        using var scope = new TempDirectory();
        var input = CreatePdf(scope, "input.pdf", 5);
        var existing = CreatePdf(scope, "part.a.pdf", 4);
        var expected = new[] { existing, Path.Combine(scope.Path, "part.b.pdf") };

        var run = Cli.Run(
            "split", input, "--ranges", "1-2,3-", "--output", Path.Combine(scope.Path, "part.pdf"),
            "--suffixes", "a,b", "--force");

        Assert.Equal(0, run.ExitCode);
        Assert.Empty(run.Error);
        Assert.Contains("Created 2 files:", run.Output);
        Assert.Equal(2, PageCount(expected[0]));
        Assert.Equal(3, PageCount(expected[1]));
    }

    [Fact]
    public void Split_ExistingOutputWithoutForce_ReturnsOne()
    {
        using var scope = new TempDirectory();
        var input = CreatePdf(scope, "input.pdf", 3);
        var existing = CreatePdf(scope, "input.1.pdf", 5);

        var run = Cli.Run("split", input, "--ranges", "1-2");

        Assert.Equal(1, run.ExitCode);
        Assert.Contains($"Output file already exists: '{existing}'. Use --force to overwrite.", run.Error);
        Assert.Equal(5, PageCount(existing));
    }

    // ---- template render / validate ----

    [Fact]
    public void Render_ParsesEveryOption()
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

        Assert.Equal(0, run.ExitCode);
        Assert.Empty(run.Error);
        var files = Directory.GetFiles(outputDirectory, "*.pdf");
        Assert.True(files.Length > 1);
        Assert.Contains($"Created {files.Length} file(s):", run.Output);
        Assert.All(files, file =>
        {
            using var pdf = new PdfArchiveReader(File.ReadAllBytes(file));
            Assert.Equal("3B", pdf.PdfAIdentification);
        });
    }

    [Fact]
    public void Render_DataDashReadsTheGivenStdin()
    {
        using var scope = new TempDirectory();
        var output = Path.Combine(scope.Path, "invoice.pdf");
        var json = File.ReadAllText(InvoiceData("invoices.single.json"));

        var run = Cli.RunWithInput(json, "template", "render", "--template", InvoiceTemplate, "--data", "-", "--output", output);

        Assert.Equal(0, run.ExitCode);
        Assert.Empty(run.Error);
        Assert.Equal(1, PageCount(output));
    }

    [Fact]
    public void Render_ExistingOutputWithForce_Overwrites()
    {
        using var scope = new TempDirectory();
        var output = Path.Combine(scope.Path, "invoice.pdf");
        File.WriteAllText(output, "existing");
        string[] args = ["template", "render", "--template", InvoiceTemplate, "--data", InvoiceData("invoices.single.json"), "--output", output];

        var withoutForce = Cli.Run(args);
        Assert.Equal(1, withoutForce.ExitCode);
        Assert.Contains("Use --force to overwrite.", withoutForce.Error);
        Assert.Equal("existing", File.ReadAllText(output));

        var withForce = Cli.Run([.. args, "--force"]);
        Assert.Equal(0, withForce.ExitCode);
        Assert.Equal(1, PageCount(output));
    }

    [Fact]
    public void Render_UnknownConformance_ReturnsOneWithMessageOnStderr()
    {
        using var scope = new TempDirectory();
        var output = Path.Combine(scope.Path, "invoice.pdf");

        var run = Cli.Run(
            "template", "render", "--template", InvoiceTemplate, "--data", InvoiceData("invoices.single.json"),
            "--output", output, "--conformance", "pdfa-1b");

        Assert.Equal(1, run.ExitCode);
        Assert.Contains("Unknown conformance level 'pdfa-1b'", run.Error);
        Assert.False(File.Exists(output));
    }

    [Fact]
    public void Validate_ParsesEveryOption()
    {
        var run = Cli.Run(
            "template", "validate", "--template", InvoiceTemplate, "--data", InvoiceData("invoices.batch.json"),
            "--conformance", "pdfa-2b");

        Assert.Equal(0, run.ExitCode);
        Assert.Empty(run.Error);
        Assert.Contains("Template is valid.", run.Output);
    }

    [Fact]
    public void Validate_DataDashReadsTheGivenStdin()
    {
        var run = Cli.RunWithInput("[ 1 ]", "template", "validate", "--template", InvoiceTemplate, "--data", "-");

        Assert.Equal(1, run.ExitCode);
        Assert.Contains("Each record in the data payload array must be a JSON object; record 1 is Number", run.Error);
    }

    // ---- parse errors and help ----

    [Theory]
    [InlineData("merge", "a.pdf", "b.pdf", "--output", "out.pdf", "--bogus")]
    [InlineData("split", "a.pdf", "--ranges", "1-", "--bogus")]
    [InlineData("template", "render", "--template", "t.md", "--data", "d.json", "--output", "o.pdf", "--bogus")]
    [InlineData("template", "validate", "--template", "t.md", "--bogus")]
    [InlineData("--bogus")]
    public void UnknownOption_ReturnsNonZeroWithErrorOnStderr(params string[] args)
    {
        var run = Cli.Run(args);

        Assert.NotEqual(0, run.ExitCode);
        Assert.Contains("'--bogus'", run.Error);
    }

    [Theory]
    [InlineData("Option '--output' is required.", "merge", "a.pdf", "b.pdf")]
    [InlineData("Option '--ranges' is required.", "split", "a.pdf")]
    [InlineData("Option '--template' is required.", "template", "validate")]
    [InlineData("Option '--template' is required.", "template", "explain")]
    [InlineData("Option '--data' is required.", "template", "render", "--template", "t.md", "--output", "o.pdf")]
    public void MissingRequiredOption_ReturnsOneWithErrorOnStderr(string message, params string[] args)
    {
        var run = Cli.Run(args);

        Assert.Equal(1, run.ExitCode);
        Assert.Contains(message, run.Error);
    }

    [Theory]
    [InlineData("--help")]
    [InlineData("-h")]
    public void Help_ListsTheCommands(string help)
    {
        var run = Cli.Run(help);

        Assert.Equal(0, run.ExitCode);
        Assert.Empty(run.Error);
        Assert.Contains("merge", run.Output);
        Assert.Contains("Merge multiple PDF files into a single output file.", run.Output);
        Assert.Contains("Split a PDF file into separate files by page ranges.", run.Output);
        Assert.Contains("Template-based PDF generation commands.", run.Output);
    }

    [Theory]
    [InlineData("merge", "Input PDF files in merge order.", "--output", "--force")]
    [InlineData("split", "Comma-separated ranges: 3-5, -5, 5-, or -.", "--suffixes", "--force")]
    [InlineData("template render", "Data JSON array file path or '-' for STDIN.", "--name", "--conformance")]
    [InlineData("template validate", "Also check that the template can be rendered as pdfa-2b or pdfa-3b.", "--data", "--template")]
    public void Help_DescribesTheCommandsOptions(string path, string description, string option1, string option2)
    {
        var run = Cli.Run([.. path.Split(' '), "--help"]);

        Assert.Equal(0, run.ExitCode);
        Assert.Empty(run.Error);
        Assert.Contains(description, run.Output);
        Assert.Contains(option1, run.Output);
        Assert.Contains(option2, run.Output);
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
