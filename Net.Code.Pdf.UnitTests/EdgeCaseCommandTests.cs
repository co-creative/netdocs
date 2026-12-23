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

    [Test]
    public async Task Cases_WritesAJsonArrayThatRenderAccepts()
    {
        using var scope = new TempDirectory();
        var (template, data) = Write(scope);
        var output = Path.Combine(scope.Path, "cases.json");

        var run = Cli.Run("template", "cases", "--template", template, "--sample", data, "--output", output);

        await Assert.That(run.ExitCode).IsEqualTo(0);
        await Assert.That(run.Error).IsEmpty();
        using var cases = JsonDocument.Parse(File.ReadAllText(output));
        var count = cases.RootElement.GetArrayLength();
        await Assert.That(run.Output.Trim()).IsEqualTo($"Created {output} with {count} case(s).");
        await Assert.That(cases.RootElement[0].GetProperty("$case").GetString()).IsEqualTo("long customer.name");
        await Assert.That(cases.RootElement.EnumerateArray()
            .Single(record => record.GetProperty("$case").GetString() == "negative items[].amount")
            .GetProperty("customer").GetProperty("name").GetString()).IsEqualTo("Contoso");

        // The cases that bind are records render accepts; the name pattern can use the case.
        var renderable = Path.Combine(scope.Path, "renderable.json");
        File.WriteAllText(renderable, JsonSerializer.Serialize(cases.RootElement.EnumerateArray()
            .Where(record => record.GetProperty("$case").GetString() is { } name && !name.StartsWith("non-ASCII", StringComparison.Ordinal) && !name.StartsWith("CJK", StringComparison.Ordinal))));
        var pdfs = Path.Combine(scope.Path, "pdfs");
        var render = Cli.Run("template", "render", "--template", template, "--data", renderable, "--output", pdfs, "--name", "{$case}");
        await Assert.That(render.ExitCode).IsEqualTo(0);
        await Assert.That(Directory.GetFiles(pdfs, "*.pdf").Length).IsEqualTo(count - 2);
    }

    [Test]
    public async Task Cases_ExistingOutput_IsOnlyOverwrittenWithForce()
    {
        using var scope = new TempDirectory();
        var (template, data) = Write(scope);
        var output = Path.Combine(scope.Path, "cases.json");
        File.WriteAllText(output, "keep");

        var run = Cli.Run("template", "cases", "--template", template, "--sample", data, "--output", output);

        await Assert.That(run.ExitCode).IsEqualTo(1);
        await Assert.That(run.Error).Contains("--force", StringComparison.Ordinal);
        await Assert.That(File.ReadAllText(output)).IsEqualTo("keep");

        var forced = Cli.Run("template", "cases", "--template", template, "--output", output, "--force");
        await Assert.That(forced.ExitCode).IsEqualTo(0);
        await Assert.That(File.ReadAllText(output)).StartsWith("[", StringComparison.Ordinal);
    }

    [Test]
    public async Task Cases_Many_SetsTheItemCountOfTheManyCase()
    {
        using var scope = new TempDirectory();
        var (template, _) = Write(scope);
        var output = Path.Combine(scope.Path, "cases.json");

        var run = Cli.Run("template", "cases", "--template", template, "--output", output, "--many", "7");

        await Assert.That(run.ExitCode).IsEqualTo(0);
        using var cases = JsonDocument.Parse(File.ReadAllText(output));
        var many = cases.RootElement.EnumerateArray().Single(record => record.GetProperty("$case").GetString() == "many items");
        await Assert.That(many.GetProperty("items").GetArrayLength()).IsEqualTo(7);
        await Assert.That(Cli.Run("template", "cases", "--template", template, "--output", output, "--force", "--many", "1").ExitCode).IsEqualTo(1);
    }

    [Test]
    public async Task CheckCases_UnbrokenName_IsAnOverflowOfThatCase()
    {
        using var scope = new TempDirectory();
        var (template, data) = Write(scope);

        var run = Cli.Run("template", "check", "--template", template, "--data", data, "--cases");

        await Assert.That(run.ExitCode).IsEqualTo(1);
        await Assert.That(run.Error).IsEmpty();
        var line = await Assert.That(Lines(run.Output)).HasSingleItem(line => line.StartsWith("case \"unbroken customer.name\"", StringComparison.Ordinal));
        await Assert.That(line).StartsWith("case \"unbroken customer.name\", check \"no overflow\": OVERFLOW: ", StringComparison.Ordinal);
        await Assert.That(line).Contains("(page 1, line 13, customer.name)", StringComparison.Ordinal);
    }

    [Test]
    public async Task CheckCases_CharacterOutsideWinAnsi_FailsThatCaseAndTheOthersStillRun()
    {
        using var scope = new TempDirectory();
        var (template, data) = Write(scope);
        var output = Path.Combine(scope.Path, "cases.json");
        await Assert.That(Cli.Run("template", "cases", "--template", template, "--sample", data, "--output", output).ExitCode).IsEqualTo(0);
        using var cases = JsonDocument.Parse(File.ReadAllText(output));

        var run = Cli.Run("template", "check", "--template", template, "--data", data, "--cases");

        var lines = Lines(run.Output);
        var invalid = await Assert.That(lines).HasSingleItem(line => line.StartsWith("case \"non-ASCII customer.name\": invalid: ", StringComparison.Ordinal));
        await Assert.That(invalid).Contains("'Ł' (U+0141)", StringComparison.Ordinal);
        await Assert.That(lines[^1]).StartsWith($"{cases.RootElement.GetArrayLength()} case(s): ", StringComparison.Ordinal);
        await Assert.That(lines[^1]).EndsWith(" case(s) invalid.", StringComparison.Ordinal);
        await Assert.That(run.ExitCode).IsEqualTo(1);
    }

    [Test]
    public async Task CheckCases_FormatJson_NamesEachCaseAndCarriesTheError()
    {
        using var scope = new TempDirectory();
        var (template, _) = Write(scope);

        var run = Cli.Run("template", "check", "--template", template, "--cases", "--format", "json");

        await Assert.That(run.ExitCode).IsEqualTo(1);
        using var json = JsonDocument.Parse(run.Output);
        var records = json.RootElement.GetProperty("records").EnumerateArray().ToList();
        foreach (var record in records)
        {
            await Assert.That(string.IsNullOrEmpty(record.GetProperty("case").GetString())).IsFalse();
        }
        var nonAscii = records.Single(record => record.GetProperty("case").GetString() == "non-ASCII customer.name");
        await Assert.That(nonAscii.GetProperty("passed").GetBoolean()).IsFalse();
        await Assert.That(nonAscii.GetProperty("error").GetString()).Contains("U+0141", StringComparison.Ordinal);
        await Assert.That(nonAscii.GetProperty("pages").GetInt32()).IsEqualTo(0);
        await Assert.That(records.Single(record => record.GetProperty("case").GetString() == "long customer.name").GetProperty("error").ValueKind).IsEqualTo(JsonValueKind.Null);
        var summary = json.RootElement.GetProperty("summary");
        await Assert.That(summary.GetProperty("errors").GetInt32()).IsEqualTo(records.Count(record => record.GetProperty("error").ValueKind == JsonValueKind.String));
        await Assert.That(summary.GetProperty("errors").GetInt32() > 0).IsTrue();
    }

    [Test]
    public async Task Check_WithoutDataOrCases_ChecksOneEmptyRecord()
    {
        using var scope = new TempDirectory();
        var (template, _) = Write(scope);

        var run = Cli.Run("template", "check", "--template", template);

        // The template's placeholders need data: the one empty record doesn't bind.
        await Assert.That(run.ExitCode).IsEqualTo(1);
        await Assert.That(run.Error).Contains("customer", StringComparison.Ordinal);
    }

    [Test]
    public async Task RenderAndCheck_WithoutData_UseOneEmptyRecord()
    {
        using var scope = new TempDirectory();
        var template = Path.Combine(scope.Path, "book.md");
        File.WriteAllText(template, "---\nchecks:\n  - name: one page\n    pages: { exactly: 1 }\n---\n# A book\n\nNo data.\n");
        var output = Path.Combine(scope.Path, "book.pdf");

        var render = Cli.Run("template", "render", "--template", template, "--output", output);
        var check = Cli.Run("template", "check", "--template", template);

        await Assert.That(render.ExitCode).IsEqualTo(0).Because(render.Error);
        await Assert.That(File.Exists(output)).IsTrue();
        await Assert.That(check.ExitCode).IsEqualTo(0).Because(check.Error);
        await Assert.That(check.Output).Contains("1 record(s): 1 check(s) passed", StringComparison.Ordinal);
    }

    [Test]
    public async Task Check_RecordThatDoesNotBind_StillStopsTheRunWithoutCases()
    {
        using var scope = new TempDirectory();
        var (template, data) = Write(scope);
        File.WriteAllText(data, """[{ "customer": { "name": "Łukasz" }, "items": [] }]""");

        var run = Cli.Run("template", "check", "--template", template, "--data", data);

        await Assert.That(run.ExitCode).IsEqualTo(1);
        await Assert.That(run.Error).Contains("U+0141", StringComparison.Ordinal);
    }

    [Test]
    public async Task SnapshotCases_NamesPagesAfterTheCaseAndReportsInvalidCases()
    {
        using var scope = new TempDirectory();
        var (template, data) = Write(scope);
        var approved = Path.Combine(scope.Path, "snapshots");

        var run = Cli.Run("template", "snapshot", "--template", template, "--data", data, "--cases", "--approved", approved, "--approve");

        await Assert.That(run.ExitCode).IsEqualTo(1);
        await Assert.That(run.Output).Contains("case \"non-ASCII customer.name\": invalid: ", StringComparison.Ordinal);
        await Assert.That(File.Exists(Path.Combine(approved, "invoice.long-customer.name.page-1.svg"))).IsTrue();
        await Assert.That(File.Exists(Path.Combine(approved, "invoice.negative-items.amount.page-1.svg"))).IsTrue();
        await Assert.That(File.Exists(Path.Combine(approved, "invoice.non-ascii-customer.name.page-1.svg"))).IsFalse();

        // Approved: a second run has nothing changed, but the invalid cases still fail it.
        var again = Cli.Run("template", "snapshot", "--template", template, "--data", data, "--cases", "--approved", approved);
        await Assert.That(again.ExitCode).IsEqualTo(1);
        await Assert.That(again.Output).Contains(" 0 changed, 0 added, 0 removed.", StringComparison.Ordinal);
    }

    [Test]
    public async Task CaseFileNames_AreSanitizedAndUnique()
    {
        var names = TemplateRenderService.CaseFileNames("invoice", ["negative items[].amount", "long customer.name", "Long customer.name", "non-ASCII x"]);

        await Assert.That(names).IsEquivalentTo(["invoice.negative-items.amount", "invoice.long-customer.name", "invoice.long-customer.name-2", "invoice.non-ascii-x"], CollectionOrdering.Matching);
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
