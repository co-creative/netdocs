using System.CommandLine;
using System.Text.Json;
using Net.Code.Pdf.Commands;

namespace Net.Code.Pdf.UnitTests;

/// <summary><c>template check</c> and <c>template render --check</c> (openspec template-checks, the CLI).</summary>
public sealed class TemplateCheckCommandTests
{
    private const string Template = """
        ---
        data:
          name: string
          lines[]:
            amount: number
        checks:
          - name: fits one page
            pages: { max: 1 }
          - shown: [name]
        ---
        # {{ name }}

        :::table rowsFrom=lines
        | Amount |
        |---:|
        | {{ amount }} |
        :::
        """;

    private static string InvoiceTemplate => TemplateRenderingIntegrationTests.ExamplePath("invoices", "templates", "invoice.md");

    private static string InvoiceData(string fileName) => TemplateRenderingIntegrationTests.ExamplePath("invoices", "data", fileName);

    private static string LetterTemplate => TemplateRenderingIntegrationTests.ExamplePath("letterhead", "templates", "letterhead.md");

    // Record 3 (1-based) has 60 lines, so it takes two pages; the others one.
    private static (string Template, string Data) Write(TempDirectory scope, int longRecord = 3)
    {
        var template = Path.Combine(scope.Path, "list.md");
        File.WriteAllText(template, Template);
        var records = Enumerable.Range(1, 4).Select(index => new
        {
            name = $"R{index}",
            lines = Enumerable.Range(1, index == longRecord ? 60 : 2).Select(amount => new { amount }).ToArray(),
        });
        var data = Path.Combine(scope.Path, "data.json");
        File.WriteAllText(data, JsonSerializer.Serialize(records));
        return (template, data);
    }

    [Test]
    public async Task Check_InvoiceExample_PrintsTheSummaryAndReturnsZero()
    {
        var run = Cli.Run("template", "check", "--template", InvoiceTemplate, "--data", InvoiceData("invoices.batch.json"));

        await Assert.That(run.ExitCode).IsEqualTo(0);
        await Assert.That(run.Error).IsEmpty();
        await Assert.That(run.Output.Trim()).IsEqualTo("2 record(s): 10 check(s) passed, 0 failed, 0 skipped.");
    }

    [Test]
    public async Task Check_LetterheadExample_Passes()
    {
        var run = Cli.Run("template", "check", "--template", LetterTemplate, "--data",
            TemplateRenderingIntegrationTests.ExamplePath("letterhead", "data", "letter.json"));

        await Assert.That(run.ExitCode).IsEqualTo(0);
        await Assert.That(run.Error).IsEmpty();
    }

    [Test]
    public async Task Check_FailingRecord_PrintsOneLinePerFailedCheckAndReturnsOne()
    {
        using var scope = new TempDirectory();
        var (template, data) = Write(scope);
        var before = Directory.GetFiles(scope.Path);

        var run = Cli.Run("template", "check", "--template", template, "--data", data);

        await Assert.That(run.ExitCode).IsEqualTo(1);
        await Assert.That(run.Error).IsEmpty();
        var lines = run.Output.Trim().Split('\n').Select(line => line.TrimEnd('\r')).ToArray();
        await Assert.That(lines.Length).IsEqualTo(2);
        await Assert.That(lines[0]).StartsWith("record 3, check \"fits one page\": 2 pages, max 1 (page 2, line ", StringComparison.Ordinal);
        await Assert.That(lines[1]).IsEqualTo("4 record(s): 7 check(s) passed, 1 failed, 0 skipped.");
        await Assert.That(Directory.GetFiles(scope.Path)).IsEquivalentTo(before, CollectionOrdering.Matching);
    }

    [Test]
    public async Task Check_FormatJson_PrintsTheResultsAsJson()
    {
        using var scope = new TempDirectory();
        var (template, data) = Write(scope);

        var run = Cli.Run("template", "check", "--template", template, "--data", data, "--format", "json");

        await Assert.That(run.ExitCode).IsEqualTo(1);
        await Assert.That(run.Error).IsEmpty();
        using var json = JsonDocument.Parse(run.Output);
        var root = json.RootElement;
        await Assert.That(root.GetProperty("checkVersion").GetInt32()).IsEqualTo(1);
        await Assert.That(root.GetProperty("template").GetString()).IsEqualTo("list.md");
        var records = root.GetProperty("records");
        await Assert.That(records.GetArrayLength()).IsEqualTo(4);
        await Assert.That(records[2].GetProperty("index").GetInt32()).IsEqualTo(2);
        await Assert.That(records[2].GetProperty("record").ValueKind).IsEqualTo(JsonValueKind.Null);
        await Assert.That(records[2].GetProperty("pages").GetInt32()).IsEqualTo(2);
        await Assert.That(records[2].GetProperty("passed").GetBoolean()).IsFalse();
        var result = records[2].GetProperty("results")[0];
        await Assert.That(result.GetProperty("name").GetString()).IsEqualTo("fits one page");
        await Assert.That(result.GetProperty("outcome").GetString()).IsEqualTo("failed");
        var summary = root.GetProperty("summary");
        await Assert.That(summary.GetProperty("records").GetInt32()).IsEqualTo(4);
        await Assert.That(summary.GetProperty("checks").GetInt32()).IsEqualTo(8);
        await Assert.That(summary.GetProperty("passed").GetInt32()).IsEqualTo(7);
        await Assert.That(summary.GetProperty("failed").GetInt32()).IsEqualTo(1);
        await Assert.That(summary.GetProperty("skipped").GetInt32()).IsEqualTo(0);
    }

    [Test]
    public async Task Check_UnknownFormat_IsAnError()
    {
        using var scope = new TempDirectory();
        var (template, data) = Write(scope);

        var run = Cli.Run("template", "check", "--template", template, "--data", data, "--format", "xml");

        await Assert.That(run.ExitCode).IsEqualTo(1);
        await Assert.That(run.Error).Contains("xml", StringComparison.Ordinal);
    }

    [Test]
    public async Task Check_TemplateWithoutChecks_SaysSoAndReturnsZero()
    {
        using var scope = new TempDirectory();
        var template = Path.Combine(scope.Path, "plain.md");
        File.WriteAllText(template, "# {{ name }}\n");
        var data = Path.Combine(scope.Path, "data.json");
        File.WriteAllText(data, """[{ "name": "A" }]""");

        var run = Cli.Run("template", "check", "--template", template, "--data", data);

        await Assert.That(run.ExitCode).IsEqualTo(0);
        await Assert.That(run.Output.Trim()).IsEqualTo("plain.md has no checks (no 'checks:' in its front matter).");
    }

    [Test]
    public async Task Check_InvalidTemplate_WritesTheErrorToStderr()
    {
        using var scope = new TempDirectory();
        var template = Path.Combine(scope.Path, "bad.md");
        File.WriteAllText(template, "---\nchecks:\n  - onpage: { field: name, page: 1 }\n---\n# {{ name }}\n");
        var data = Path.Combine(scope.Path, "data.json");
        File.WriteAllText(data, """[{ "name": "A" }]""");

        var run = Cli.Run("template", "check", "--template", template, "--data", data);

        await Assert.That(run.ExitCode).IsEqualTo(1);
        await Assert.That(run.Output).IsEmpty();
        await Assert.That(run.Error).Contains("line 3", StringComparison.Ordinal);
        await Assert.That(run.Error).Contains("Did you mean 'onPage'?", StringComparison.Ordinal);
    }

    [Test]
    public async Task Render_WithCheck_FailingRecord_WritesNothingAndReportsOnStderr()
    {
        using var scope = new TempDirectory();
        var (template, data) = Write(scope);
        var output = Path.Combine(scope.Path, "out");

        var run = Cli.Run("template", "render", "--template", template, "--data", data, "--output", output,
            "--name", "{name}.pdf", "--check");

        await Assert.That(run.ExitCode).IsEqualTo(1);
        await Assert.That(run.Output).IsEmpty();
        await Assert.That(run.Error).Contains("record 3, check \"fits one page\": 2 pages, max 1", StringComparison.Ordinal);
        await Assert.That(Directory.Exists(output) && Directory.EnumerateFileSystemEntries(output).Any()).IsFalse();
    }

    [Test]
    public async Task Render_WithCheck_PassingRecords_Renders()
    {
        using var scope = new TempDirectory();
        var (template, data) = Write(scope, longRecord: 0);
        var output = Path.Combine(scope.Path, "out");

        var run = Cli.Run("template", "render", "--template", template, "--data", data, "--output", output,
            "--name", "{name}.pdf", "--check");

        await Assert.That(run.ExitCode).IsEqualTo(0);
        await Assert.That(Directory.GetFiles(output, "*.pdf").Length).IsEqualTo(4);
    }

    [Test]
    public async Task Render_WithoutCheck_DoesntRunTheChecks()
    {
        using var scope = new TempDirectory();
        var (template, data) = Write(scope);
        var output = Path.Combine(scope.Path, "out");

        var run = Cli.Run("template", "render", "--template", template, "--data", data, "--output", output,
            "--name", "{name}.pdf");

        await Assert.That(run.ExitCode).IsEqualTo(0);
        await Assert.That(Directory.GetFiles(output, "*.pdf").Length).IsEqualTo(4);
    }

    private static class Cli
    {
        public static CommandRun Run(params string[] args)
        {
            using var output = new StringWriter();
            using var error = new StringWriter();

            var exitCode = NetPdfCommandLine.Run(
                args,
                new InvocationConfiguration { Output = output, Error = error },
                new StringReader(string.Empty));

            return new CommandRun(exitCode, output.ToString(), error.ToString());
        }
    }
}
