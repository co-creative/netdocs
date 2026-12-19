using System.CommandLine;
using System.Text.Json;
using Net.Code.Pdf.Commands;
using Net.Code.Pdf.Templating.Services;

namespace Net.Code.Pdf.UnitTests;

/// <summary><c>template cases</c>, and <c>--cases</c> on <c>template check</c> and <c>template snapshot</c> (openspec edge-case-records).</summary>
public sealed class EdgeCaseCommandTests
{
    // Standard fonts, so a non-ASCII case fails validation; a narrow name column, so an unbroken name overflows.
    private const string Template = """
        ---
        data:
          customer:
            name: string
          items[]:
            amount: number
        checks:
          - name: no overflow
            noEvents: [OVERFLOW]
        ---
        # Invoice

        :::table widths="3 10"
        | Customer | Note |
        |---|---|
        | {{ customer.name }} | Thank you |
        :::

        :::table rowsFrom=items
        | Amount |
        |---:|
        | {{ amount | number:2 }} |
        :::
        """;

    private const string Sample = """[{ "customer": { "name": "Contoso" }, "items": [{ "amount": 12.5 }] }]""";

    private static (string Template, string Data) Write(TempDirectory scope)
    {
        var template = Path.Combine(scope.Path, "invoice.md");
        File.WriteAllText(template, Template);
        var data = Path.Combine(scope.Path, "data.json");
        File.WriteAllText(data, Sample);
        return (template, data);
    }

    private static string[] Lines(string output) =>
        output.Trim().Split('\n').Select(line => line.TrimEnd('\r')).ToArray();

    [Fact]
    public void Cases_WritesAJsonArrayThatRenderAccepts()
    {
        using var scope = new TempDirectory();
        var (template, data) = Write(scope);
        var output = Path.Combine(scope.Path, "cases.json");

        var run = Cli.Run("template", "cases", "--template", template, "--sample", data, "--output", output);

        Assert.Equal(0, run.ExitCode);
        Assert.Empty(run.Error);
        using var cases = JsonDocument.Parse(File.ReadAllText(output));
        var count = cases.RootElement.GetArrayLength();
        Assert.Equal($"Created {output} with {count} case(s).", run.Output.Trim());
        Assert.Equal("long customer.name", cases.RootElement[0].GetProperty("$case").GetString());
        Assert.Equal("Contoso", cases.RootElement.EnumerateArray()
            .Single(record => record.GetProperty("$case").GetString() == "negative items[].amount")
            .GetProperty("customer").GetProperty("name").GetString());

        // The cases that bind are records render accepts; the name pattern can use the case.
        var renderable = Path.Combine(scope.Path, "renderable.json");
        File.WriteAllText(renderable, JsonSerializer.Serialize(cases.RootElement.EnumerateArray()
            .Where(record => !record.GetProperty("$case").GetString()!.StartsWith("non-ASCII", StringComparison.Ordinal))));
        var pdfs = Path.Combine(scope.Path, "pdfs");
        var render = Cli.Run("template", "render", "--template", template, "--data", renderable, "--output", pdfs, "--name", "{$case}");
        Assert.Equal(0, render.ExitCode);
        Assert.Equal(count - 1, Directory.GetFiles(pdfs, "*.pdf").Length);
    }

    [Fact]
    public void Cases_ExistingOutput_IsOnlyOverwrittenWithForce()
    {
        using var scope = new TempDirectory();
        var (template, data) = Write(scope);
        var output = Path.Combine(scope.Path, "cases.json");
        File.WriteAllText(output, "keep");

        var run = Cli.Run("template", "cases", "--template", template, "--sample", data, "--output", output);

        Assert.Equal(1, run.ExitCode);
        Assert.Contains("--force", run.Error, StringComparison.Ordinal);
        Assert.Equal("keep", File.ReadAllText(output));

        var forced = Cli.Run("template", "cases", "--template", template, "--output", output, "--force");
        Assert.Equal(0, forced.ExitCode);
        Assert.StartsWith("[", File.ReadAllText(output), StringComparison.Ordinal);
    }

    [Fact]
    public void Cases_Many_SetsTheItemCountOfTheManyCase()
    {
        using var scope = new TempDirectory();
        var (template, _) = Write(scope);
        var output = Path.Combine(scope.Path, "cases.json");

        var run = Cli.Run("template", "cases", "--template", template, "--output", output, "--many", "7");

        Assert.Equal(0, run.ExitCode);
        using var cases = JsonDocument.Parse(File.ReadAllText(output));
        var many = cases.RootElement.EnumerateArray().Single(record => record.GetProperty("$case").GetString() == "many items");
        Assert.Equal(7, many.GetProperty("items").GetArrayLength());
        Assert.Equal(1, Cli.Run("template", "cases", "--template", template, "--output", output, "--force", "--many", "1").ExitCode);
    }

    [Fact]
    public void CheckCases_UnbrokenName_IsAnOverflowOfThatCase()
    {
        using var scope = new TempDirectory();
        var (template, data) = Write(scope);

        var run = Cli.Run("template", "check", "--template", template, "--data", data, "--cases");

        Assert.Equal(1, run.ExitCode);
        Assert.Empty(run.Error);
        var line = Assert.Single(Lines(run.Output), line => line.StartsWith("case \"unbroken customer.name\"", StringComparison.Ordinal));
        Assert.StartsWith("case \"unbroken customer.name\", check \"no overflow\": OVERFLOW: ", line, StringComparison.Ordinal);
        Assert.Contains("(page 1, line 13, customer.name)", line, StringComparison.Ordinal);
    }

    [Fact]
    public void CheckCases_CharacterOutsideWinAnsi_FailsThatCaseAndTheOthersStillRun()
    {
        using var scope = new TempDirectory();
        var (template, data) = Write(scope);
        var output = Path.Combine(scope.Path, "cases.json");
        Assert.Equal(0, Cli.Run("template", "cases", "--template", template, "--sample", data, "--output", output).ExitCode);
        using var cases = JsonDocument.Parse(File.ReadAllText(output));

        var run = Cli.Run("template", "check", "--template", template, "--data", data, "--cases");

        var lines = Lines(run.Output);
        var invalid = Assert.Single(lines, line => line.StartsWith("case \"non-ASCII customer.name\": invalid: ", StringComparison.Ordinal));
        Assert.Contains("'Ł' (U+0141)", invalid, StringComparison.Ordinal);
        Assert.StartsWith($"{cases.RootElement.GetArrayLength()} case(s): ", lines[^1], StringComparison.Ordinal);
        Assert.EndsWith(" case(s) invalid.", lines[^1], StringComparison.Ordinal);
        Assert.Equal(1, run.ExitCode);
    }

    [Fact]
    public void CheckCases_FormatJson_NamesEachCaseAndCarriesTheError()
    {
        using var scope = new TempDirectory();
        var (template, _) = Write(scope);

        var run = Cli.Run("template", "check", "--template", template, "--cases", "--format", "json");

        Assert.Equal(1, run.ExitCode);
        using var json = JsonDocument.Parse(run.Output);
        var records = json.RootElement.GetProperty("records").EnumerateArray().ToList();
        Assert.All(records, record => Assert.False(string.IsNullOrEmpty(record.GetProperty("record").GetString())));
        var nonAscii = records.Single(record => record.GetProperty("record").GetString() == "non-ASCII customer.name");
        Assert.False(nonAscii.GetProperty("passed").GetBoolean());
        Assert.Contains("U+0141", nonAscii.GetProperty("error").GetString(), StringComparison.Ordinal);
        Assert.Equal(0, nonAscii.GetProperty("pages").GetInt32());
        Assert.Equal(JsonValueKind.Null, records.Single(record => record.GetProperty("record").GetString() == "long customer.name").GetProperty("error").ValueKind);
        var summary = json.RootElement.GetProperty("summary");
        Assert.Equal(records.Count(record => record.GetProperty("error").ValueKind == JsonValueKind.String), summary.GetProperty("errors").GetInt32());
        Assert.True(summary.GetProperty("errors").GetInt32() > 0);
    }

    [Fact]
    public void Check_WithoutDataOrCases_IsAnError()
    {
        using var scope = new TempDirectory();
        var (template, _) = Write(scope);

        var run = Cli.Run("template", "check", "--template", template);

        Assert.Equal(1, run.ExitCode);
        Assert.Contains("--data", run.Error, StringComparison.Ordinal);
    }

    [Fact]
    public void Check_RecordThatDoesNotBind_StillStopsTheRunWithoutCases()
    {
        using var scope = new TempDirectory();
        var (template, data) = Write(scope);
        File.WriteAllText(data, """[{ "customer": { "name": "Łukasz" }, "items": [] }]""");

        var run = Cli.Run("template", "check", "--template", template, "--data", data);

        Assert.Equal(1, run.ExitCode);
        Assert.Contains("U+0141", run.Error, StringComparison.Ordinal);
    }

    [Fact]
    public void SnapshotCases_NamesPagesAfterTheCaseAndReportsInvalidCases()
    {
        using var scope = new TempDirectory();
        var (template, data) = Write(scope);
        var approved = Path.Combine(scope.Path, "snapshots");

        var run = Cli.Run("template", "snapshot", "--template", template, "--data", data, "--cases", "--approved", approved, "--approve");

        Assert.Equal(1, run.ExitCode);
        Assert.Contains("case \"non-ASCII customer.name\": invalid: ", run.Output, StringComparison.Ordinal);
        Assert.True(File.Exists(Path.Combine(approved, "invoice.long-customer.name.page-1.svg")));
        Assert.True(File.Exists(Path.Combine(approved, "invoice.negative-items.amount.page-1.svg")));
        Assert.False(File.Exists(Path.Combine(approved, "invoice.non-ascii-customer.name.page-1.svg")));

        // Approved: a second run has nothing changed, but the invalid cases still fail it.
        var again = Cli.Run("template", "snapshot", "--template", template, "--data", data, "--cases", "--approved", approved);
        Assert.Equal(1, again.ExitCode);
        Assert.Contains(" 0 changed, 0 added, 0 removed.", again.Output, StringComparison.Ordinal);
    }

    [Fact]
    public void CaseFileNames_AreSanitizedAndUnique()
    {
        var names = TemplateRenderService.CaseFileNames("invoice", ["negative items[].amount", "long customer.name", "Long customer.name", "non-ASCII x"]);

        Assert.Equal(
            ["invoice.negative-items.amount", "invoice.long-customer.name", "invoice.long-customer.name-2", "invoice.non-ascii-x"],
            names);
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
