using System.CommandLine;
using System.Text;
using System.Text.Json;
using Net.Code.Pdf.Commands;

namespace Net.Code.Pdf.UnitTests;

/// <summary>
/// <c>template validate --format json</c> and <c>template fix</c> (openspec/changes/add-diagnostic-fixes, requirements
/// "Diagnostics as JSON" and "Fix command"), run through the parsed command line with their own writers.
/// </summary>
public sealed class TemplateFixCommandTests
{
    private const string TwoTypos = ":::table rowsfrom=lines\n| A |\n|---|\n| {{ a | currncy:EUR }} |\n:::\n";
    private const string Fixed = ":::table rowsFrom=lines\n| A |\n|---|\n| {{ a | currency:EUR }} |\n:::\n";

    // ---- template validate --format json ----

    [Test]
    public async Task ValidateJson_OneWarning_PrintsItWithItsRangeAndFixes_AndExitsZero()
    {
        using var scope = new TempDirectory();
        var template = Write(scope, "quote.md", "# Quote\n\nTotal due\n---\n");

        var run = Run("template", "validate", "--template", template, "--format", "json");

        await Assert.That(run.ExitCode).IsEqualTo(0);
        await Assert.That(run.Error).IsEmpty();
        using var json = JsonDocument.Parse(run.Output);
        var root = json.RootElement;
        await Assert.That(root.GetProperty("diagnosticsVersion").GetInt32()).IsEqualTo(1);
        await Assert.That(root.GetProperty("template").GetString()).IsEqualTo("quote.md");
        await Assert.That(root.GetProperty("valid").GetBoolean()).IsTrue();
        var warning = await Assert.That(root.GetProperty("diagnostics").EnumerateArray()).HasSingleItem();
        await Assert.That(warning.GetProperty("severity").GetString()).IsEqualTo("warning");
        await Assert.That(warning.GetProperty("code").GetString()).IsEqualTo("SETEXT_HEADING");
        var range = warning.GetProperty("range");
        await Assert.That((range.GetProperty("line").GetInt32(), range.GetProperty("column").GetInt32(), range.GetProperty("endLine").GetInt32(), range.GetProperty("endColumn").GetInt32())).IsEqualTo((4, 1, 4, 4));
        var fixes = warning.GetProperty("fixes").EnumerateArray().ToList();
        await Assert.That(fixes.Count).IsEqualTo(2);
        foreach (var fix in fixes)
        {
            await Assert.That(fix.GetProperty("safe").GetBoolean()).IsFalse();
        }
        await Assert.That(fixes[0].GetProperty("edits")[0].GetProperty("newText").GetString()).IsEqualTo("## Total due");
    }

    [Test]
    public async Task ValidateJson_Error_PrintsTheSafeFix_AndExitsOne()
    {
        using var scope = new TempDirectory();
        var template = Write(scope, "t.md", "Total: {{ total | currncy:EUR }}\n");

        var run = Run("template", "validate", "--template", template, "--format", "json");

        await Assert.That(run.ExitCode).IsEqualTo(1);
        using var json = JsonDocument.Parse(run.Output);
        await Assert.That(json.RootElement.GetProperty("valid").GetBoolean()).IsFalse();
        var error = await Assert.That(json.RootElement.GetProperty("diagnostics").EnumerateArray()).HasSingleItem();
        await Assert.That(error.GetProperty("severity").GetString()).IsEqualTo("error");
        var fix = await Assert.That(error.GetProperty("fixes").EnumerateArray()).HasSingleItem();
        await Assert.That(fix.GetProperty("safe").GetBoolean()).IsTrue();
        await Assert.That(fix.GetProperty("edits")[0].GetProperty("newText").GetString()).IsEqualTo("currency");
    }

    [Test]
    public async Task ValidateJson_RecordError_HasCodeDataAndTheLine()
    {
        using var scope = new TempDirectory();
        var template = Write(scope, "t.md", "---\ndata:\n  total: number\n---\n{{ total }}\n");
        var data = Write(scope, "data.json", """[{ "total": "x" }]""");

        var run = Run("template", "validate", "--template", template, "--data", data, "--format", "json");

        await Assert.That(run.ExitCode).IsEqualTo(1);
        using var json = JsonDocument.Parse(run.Output);
        var error = await Assert.That(json.RootElement.GetProperty("diagnostics").EnumerateArray()).HasSingleItem();
        await Assert.That(error.GetProperty("code").GetString()).IsEqualTo("DATA");
        await Assert.That(error.GetProperty("range").GetProperty("line").GetInt32()).IsEqualTo(3);
    }

    [Test]
    public async Task ValidateJson_WarningsAsErrors_ExitsOne()
    {
        using var scope = new TempDirectory();
        var template = Write(scope, "quote.md", "Total due\n---\n");

        var run = Run("template", "validate", "--template", template, "--format", "json", "--warnings-as-errors");

        await Assert.That(run.ExitCode).IsEqualTo(1);
        using var json = JsonDocument.Parse(run.Output);
        await Assert.That(json.RootElement.GetProperty("valid").GetBoolean()).IsTrue();
    }

    // ---- template fix ----

    [Test]
    public async Task Fix_TwoTypos_FixesBothInPlace_PrintsEachChange_AndExitsZero()
    {
        using var scope = new TempDirectory();
        var template = Write(scope, "t.md", TwoTypos);

        var run = Run("template", "fix", "--template", template);

        await Assert.That(run.ExitCode).IsEqualTo(0);
        await Assert.That(run.Error).IsEmpty();
        await Assert.That(File.ReadAllText(template)).IsEqualTo(Fixed);
        await Assert.That(run.Output).Contains("line 1: TEMPLATE Replace 'rowsfrom' with 'rowsFrom'", StringComparison.Ordinal);
        await Assert.That(run.Output).Contains("line 4: TEMPLATE Replace 'currncy' with 'currency'", StringComparison.Ordinal);
        await Assert.That(Run("template", "validate", "--template", template).ExitCode).IsEqualTo(0);
    }

    [Test]
    public async Task Fix_DryRun_PrintsTheDiff_AndLeavesTheFile()
    {
        using var scope = new TempDirectory();
        var template = Write(scope, "t.md", TwoTypos);

        var run = Run("template", "fix", "--template", template, "--dry-run");

        await Assert.That(run.ExitCode).IsEqualTo(0);
        await Assert.That(File.ReadAllText(template)).IsEqualTo(TwoTypos);
        await Assert.That(run.Output).Contains("--- a/t.md\n+++ b/t.md\n@@ -1,5 +1,5 @@\n-:::table rowsfrom=lines\n+:::table rowsFrom=lines\n", StringComparison.Ordinal);
        await Assert.That(run.Output).Contains("-| {{ a | currncy:EUR }} |\n+| {{ a | currency:EUR }} |\n", StringComparison.Ordinal);
    }

    [Test]
    public async Task Fix_WarningsNeedUnsafe()
    {
        using var scope = new TempDirectory();
        var template = Write(scope, "t.md", "Total due\n---\n");

        var safeOnly = Run("template", "fix", "--template", template);
        await Assert.That(safeOnly.ExitCode).IsEqualTo(0);
        await Assert.That(safeOnly.Output).Contains("Nothing to fix", StringComparison.Ordinal);
        await Assert.That(safeOnly.Output).Contains("SETEXT_HEADING", StringComparison.Ordinal);
        await Assert.That(File.ReadAllText(template)).IsEqualTo("Total due\n---\n");

        var run = Run("template", "fix", "--template", template, "--unsafe");
        await Assert.That(run.ExitCode).IsEqualTo(0);
        await Assert.That(File.ReadAllText(template)).IsEqualTo("## Total due\n");
    }

    [Test]
    public async Task Fix_ErrorWithoutAFix_ExitsOne_AndWritesNothing()
    {
        using var scope = new TempDirectory();
        var template = Write(scope, "t.md", "{{ total | uppercase }}\n");

        var run = Run("template", "fix", "--template", template);

        await Assert.That(run.ExitCode).IsEqualTo(1);
        await Assert.That(run.Error).Contains("still has errors", StringComparison.Ordinal);
        await Assert.That(run.Error).Contains("uppercase", StringComparison.Ordinal);
        await Assert.That(File.ReadAllText(template)).IsEqualTo("{{ total | uppercase }}\n");
    }

    [Test]
    public async Task Fix_KeepsTheByteOrderMarkAndCrlf()
    {
        using var scope = new TempDirectory();
        var path = Path.Combine(scope.Path, "t.md");
        File.WriteAllBytes(path, [0xEF, 0xBB, 0xBF, .. Encoding.UTF8.GetBytes("Intro\r\n\r\n{{ a | currncy:EUR }}\r\n")]);

        var run = Run("template", "fix", "--template", path);

        await Assert.That(run.ExitCode).IsEqualTo(0);
        byte[] expected = [0xEF, 0xBB, 0xBF, .. Encoding.UTF8.GetBytes("Intro\r\n\r\n{{ a | currency:EUR }}\r\n")];
        await Assert.That(File.ReadAllBytes(path)).IsEquivalentTo(expected, CollectionOrdering.Matching);
    }

    [Test]
    public async Task Fix_MissingTemplate_ExitsOne()
    {
        using var scope = new TempDirectory();

        var run = Run("template", "fix", "--template", Path.Combine(scope.Path, "missing.md"));

        await Assert.That(run.ExitCode).IsEqualTo(1);
        await Assert.That(run.Error).IsNotEmpty();
    }

    private static string Write(TempDirectory scope, string name, string content)
    {
        var path = Path.Combine(scope.Path, name);
        File.WriteAllText(path, content);
        return path;
    }

    private static CommandRun Run(params string[] args)
    {
        using var output = new StringWriter { NewLine = "\n" };
        using var error = new StringWriter { NewLine = "\n" };
        using var input = new StringReader(string.Empty);

        var exitCode = NetPdfCommandLine.Run(args, new InvocationConfiguration { Output = output, Error = error }, input);

        return new CommandRun(exitCode, output.ToString(), error.ToString());
    }
}
