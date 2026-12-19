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

    [Fact]
    public void ValidateJson_OneWarning_PrintsItWithItsRangeAndFixes_AndExitsZero()
    {
        using var scope = new TempDirectory();
        var template = Write(scope, "quote.md", "# Quote\n\nTotal due\n---\n");

        var run = Run("template", "validate", "--template", template, "--format", "json");

        Assert.Equal(0, run.ExitCode);
        Assert.Empty(run.Error);
        using var json = JsonDocument.Parse(run.Output);
        var root = json.RootElement;
        Assert.Equal(1, root.GetProperty("diagnosticsVersion").GetInt32());
        Assert.Equal("quote.md", root.GetProperty("template").GetString());
        Assert.True(root.GetProperty("valid").GetBoolean());
        var warning = Assert.Single(root.GetProperty("diagnostics").EnumerateArray());
        Assert.Equal("warning", warning.GetProperty("severity").GetString());
        Assert.Equal("SETEXT_HEADING", warning.GetProperty("code").GetString());
        var range = warning.GetProperty("range");
        Assert.Equal((4, 1, 4, 4), (range.GetProperty("line").GetInt32(), range.GetProperty("column").GetInt32(), range.GetProperty("endLine").GetInt32(), range.GetProperty("endColumn").GetInt32()));
        var fixes = warning.GetProperty("fixes").EnumerateArray().ToList();
        Assert.Equal(2, fixes.Count);
        Assert.All(fixes, fix => Assert.False(fix.GetProperty("safe").GetBoolean()));
        Assert.Equal("## Total due", fixes[0].GetProperty("edits")[0].GetProperty("newText").GetString());
    }

    [Fact]
    public void ValidateJson_Error_PrintsTheSafeFix_AndExitsOne()
    {
        using var scope = new TempDirectory();
        var template = Write(scope, "t.md", "Total: {{ total | currncy:EUR }}\n");

        var run = Run("template", "validate", "--template", template, "--format", "json");

        Assert.Equal(1, run.ExitCode);
        using var json = JsonDocument.Parse(run.Output);
        Assert.False(json.RootElement.GetProperty("valid").GetBoolean());
        var error = Assert.Single(json.RootElement.GetProperty("diagnostics").EnumerateArray());
        Assert.Equal("error", error.GetProperty("severity").GetString());
        var fix = Assert.Single(error.GetProperty("fixes").EnumerateArray());
        Assert.True(fix.GetProperty("safe").GetBoolean());
        Assert.Equal("currency", fix.GetProperty("edits")[0].GetProperty("newText").GetString());
    }

    [Fact]
    public void ValidateJson_RecordError_HasCodeDataAndTheLine()
    {
        using var scope = new TempDirectory();
        var template = Write(scope, "t.md", "---\ndata:\n  total: number\n---\n{{ total }}\n");
        var data = Write(scope, "data.json", """[{ "total": "x" }]""");

        var run = Run("template", "validate", "--template", template, "--data", data, "--format", "json");

        Assert.Equal(1, run.ExitCode);
        using var json = JsonDocument.Parse(run.Output);
        var error = Assert.Single(json.RootElement.GetProperty("diagnostics").EnumerateArray());
        Assert.Equal("DATA", error.GetProperty("code").GetString());
        Assert.Equal(3, error.GetProperty("range").GetProperty("line").GetInt32());
    }

    [Fact]
    public void ValidateJson_WarningsAsErrors_ExitsOne()
    {
        using var scope = new TempDirectory();
        var template = Write(scope, "quote.md", "Total due\n---\n");

        var run = Run("template", "validate", "--template", template, "--format", "json", "--warnings-as-errors");

        Assert.Equal(1, run.ExitCode);
        using var json = JsonDocument.Parse(run.Output);
        Assert.True(json.RootElement.GetProperty("valid").GetBoolean());
    }

    // ---- template fix ----

    [Fact]
    public void Fix_TwoTypos_FixesBothInPlace_PrintsEachChange_AndExitsZero()
    {
        using var scope = new TempDirectory();
        var template = Write(scope, "t.md", TwoTypos);

        var run = Run("template", "fix", "--template", template);

        Assert.Equal(0, run.ExitCode);
        Assert.Empty(run.Error);
        Assert.Equal(Fixed, File.ReadAllText(template));
        Assert.Contains("line 1: TEMPLATE Replace 'rowsfrom' with 'rowsFrom'", run.Output, StringComparison.Ordinal);
        Assert.Contains("line 4: TEMPLATE Replace 'currncy' with 'currency'", run.Output, StringComparison.Ordinal);
        Assert.Equal(0, Run("template", "validate", "--template", template).ExitCode);
    }

    [Fact]
    public void Fix_DryRun_PrintsTheDiff_AndLeavesTheFile()
    {
        using var scope = new TempDirectory();
        var template = Write(scope, "t.md", TwoTypos);

        var run = Run("template", "fix", "--template", template, "--dry-run");

        Assert.Equal(0, run.ExitCode);
        Assert.Equal(TwoTypos, File.ReadAllText(template));
        Assert.Contains("--- a/t.md\n+++ b/t.md\n@@ -1,5 +1,5 @@\n-:::table rowsfrom=lines\n+:::table rowsFrom=lines\n", run.Output, StringComparison.Ordinal);
        Assert.Contains("-| {{ a | currncy:EUR }} |\n+| {{ a | currency:EUR }} |\n", run.Output, StringComparison.Ordinal);
    }

    [Fact]
    public void Fix_WarningsNeedUnsafe()
    {
        using var scope = new TempDirectory();
        var template = Write(scope, "t.md", "Total due\n---\n");

        var safeOnly = Run("template", "fix", "--template", template);
        Assert.Equal(0, safeOnly.ExitCode);
        Assert.Contains("Nothing to fix", safeOnly.Output, StringComparison.Ordinal);
        Assert.Contains("SETEXT_HEADING", safeOnly.Output, StringComparison.Ordinal);
        Assert.Equal("Total due\n---\n", File.ReadAllText(template));

        var run = Run("template", "fix", "--template", template, "--unsafe");
        Assert.Equal(0, run.ExitCode);
        Assert.Equal("## Total due\n", File.ReadAllText(template));
    }

    [Fact]
    public void Fix_ErrorWithoutAFix_ExitsOne_AndWritesNothing()
    {
        using var scope = new TempDirectory();
        var template = Write(scope, "t.md", "{{ total | uppercase }}\n");

        var run = Run("template", "fix", "--template", template);

        Assert.Equal(1, run.ExitCode);
        Assert.Contains("still has errors", run.Error, StringComparison.Ordinal);
        Assert.Contains("uppercase", run.Error, StringComparison.Ordinal);
        Assert.Equal("{{ total | uppercase }}\n", File.ReadAllText(template));
    }

    [Fact]
    public void Fix_KeepsTheByteOrderMarkAndCrlf()
    {
        using var scope = new TempDirectory();
        var path = Path.Combine(scope.Path, "t.md");
        File.WriteAllBytes(path, [0xEF, 0xBB, 0xBF, .. Encoding.UTF8.GetBytes("Intro\r\n\r\n{{ a | currncy:EUR }}\r\n")]);

        var run = Run("template", "fix", "--template", path);

        Assert.Equal(0, run.ExitCode);
        Assert.Equal([0xEF, 0xBB, 0xBF, .. Encoding.UTF8.GetBytes("Intro\r\n\r\n{{ a | currency:EUR }}\r\n")], File.ReadAllBytes(path));
    }

    [Fact]
    public void Fix_MissingTemplate_ExitsOne()
    {
        using var scope = new TempDirectory();

        var run = Run("template", "fix", "--template", Path.Combine(scope.Path, "missing.md"));

        Assert.Equal(1, run.ExitCode);
        Assert.NotEmpty(run.Error);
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
