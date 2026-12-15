using System.CommandLine;
using Net.Code.Pdf.Commands;

namespace Net.Code.Pdf.UnitTests;

/// <summary>
/// Warnings in the CLI and <c>template explain</c> (openspec/changes/template-diagnostics, requirements "Warnings in
/// the CLI" and "Explain the body"), run through the parsed command line with their own writers.
/// </summary>
public sealed class TemplateDiagnosticsCommandTests
{
    private const string WarningTemplate = "# Quote\n\nTotal due\n---\n\nThanks.\n";

    // ---- template validate ----

    [Fact]
    public void Validate_TemplateWithAWarning_PrintsValidThenTheWarning_AndExitsZero()
    {
        using var scope = new TempDirectory();
        var template = Write(scope, "quote.md", WarningTemplate);

        var run = Run("template", "validate", "--template", template);

        Assert.Equal(0, run.ExitCode);
        Assert.Empty(run.Error);
        var valid = run.Output.IndexOf("Template is valid.", StringComparison.Ordinal);
        var warning = run.Output.IndexOf("line 4: SETEXT_HEADING", StringComparison.Ordinal);
        Assert.True(valid >= 0 && warning > valid, run.Output);
    }

    [Fact]
    public void Validate_WarningsAsErrors_PrintsTheWarning_AndExitsOne()
    {
        using var scope = new TempDirectory();
        var template = Write(scope, "quote.md", WarningTemplate);

        var run = Run("template", "validate", "--template", template, "--warnings-as-errors");

        Assert.Equal(1, run.ExitCode);
        Assert.Contains("--warnings-as-errors", run.Error, StringComparison.Ordinal);
        Assert.Contains("line 4: SETEXT_HEADING", run.Error, StringComparison.Ordinal);
        Assert.DoesNotContain("Template is valid.", run.Output, StringComparison.Ordinal);
    }

    [Fact]
    public void Validate_WarningsAsErrors_WithoutWarnings_ExitsZero()
    {
        using var scope = new TempDirectory();
        var template = Write(scope, "quote.md", "# Quote\n\nThanks.\n");

        var run = Run("template", "validate", "--template", template, "--warnings-as-errors");

        Assert.Equal(0, run.ExitCode);
        Assert.Equal("Template is valid.", run.Output.Trim());
    }

    [Fact]
    public void Validate_ErrorsAndWarnings_PrintsBoth_AndExitsOne()
    {
        using var scope = new TempDirectory();
        var template = Write(scope, "quote.md", WarningTemplate + "\n{{ missing }}\n");
        var data = Write(scope, "data.json", "[{}]");

        var run = Run("template", "validate", "--template", template, "--data", data);

        Assert.Equal(1, run.ExitCode);
        Assert.Contains("missing", run.Error, StringComparison.Ordinal);
        Assert.Contains("SETEXT_HEADING", run.Error, StringComparison.Ordinal);
    }

    public static TheoryData<string> ExampleTemplates() => TemplateWarningTests.ExampleTemplates();

    // The repository's own templates stay warning-free (design: checked with --warnings-as-errors).
    [Theory]
    [MemberData(nameof(ExampleTemplates))]
    public void Validate_EveryExampleTemplate_PassesWithWarningsAsErrors(string template)
    {
        var path = TemplateRenderingIntegrationTests.ExamplePath([.. template.Split('/')]);

        var run = Run("template", "validate", "--template", path, "--warnings-as-errors");

        Assert.True(run.ExitCode == 0, run.Error);
    }

    // ---- template render ----

    [Fact]
    public void Render_TemplateWithAWarning_PrintsItOnStderrOncePerRun_AndRenders()
    {
        using var scope = new TempDirectory();
        var template = Write(scope, "quote.md", WarningTemplate);
        var data = Write(scope, "data.json", """[{ "id": "a" }, { "id": "b" }, { "id": "c" }]""");
        var output = Path.Combine(scope.Path, "out");

        var run = Run("template", "render", "--template", template, "--data", data, "--output", output, "--name", "{id}.pdf");

        Assert.Equal(0, run.ExitCode);
        Assert.Single(run.Error.Split('\n', StringSplitOptions.RemoveEmptyEntries), line => line.Contains("SETEXT_HEADING", StringComparison.Ordinal));
        Assert.Contains("quote.md line 4: SETEXT_HEADING", run.Error, StringComparison.Ordinal);
        Assert.Equal(3, Directory.GetFiles(output, "*.pdf").Length);
    }

    [Fact]
    public void Render_TemplateWithoutWarnings_WritesNothingOnStderr()
    {
        using var scope = new TempDirectory();
        var template = Write(scope, "quote.md", "# Quote\n");
        var data = Write(scope, "data.json", "[{}]");

        var run = Run("template", "render", "--template", template, "--data", data, "--output", Path.Combine(scope.Path, "quote.pdf"));

        Assert.Equal(0, run.ExitCode);
        Assert.Empty(run.Error);
    }

    // ---- template explain ----

    [Fact]
    public void Explain_DashedLineUnderText_ShowsALevelTwoHeadingAndTheWarning()
    {
        using var scope = new TempDirectory();
        var template = Write(scope, "quote.md", WarningTemplate);

        var run = Run("template", "explain", "--template", template);

        Assert.Equal(0, run.ExitCode);
        Assert.Empty(run.Error);
        var lines = run.Output.ReplaceLineEndings("\n").Split('\n');
        Assert.Contains(lines, line => line.StartsWith("1  heading 1", StringComparison.Ordinal) && line.EndsWith("Quote", StringComparison.Ordinal));
        Assert.Contains(lines, line => line.StartsWith("3  heading 2", StringComparison.Ordinal) && line.Contains("Total due", StringComparison.Ordinal) && line.EndsWith("warning SETEXT_HEADING", StringComparison.Ordinal));
        Assert.Contains(lines, line => line.StartsWith("6  paragraph", StringComparison.Ordinal));
        Assert.Contains(lines, line => line.StartsWith("- line 4: SETEXT_HEADING", StringComparison.Ordinal));
    }

    [Fact]
    public void Explain_ShowsEveryKindOfBlock_IndentedByNesting()
    {
        using var scope = new TempDirectory();
        var template = Write(
            scope,
            "all.md",
            """
            ---
            documentTitle: All
            ---
            Text

            1. one
            2. two

               - nested

            > quote

            ```js
            code
            ```

            ***

            ![logo](logo.png)

            | A | B |
            |---|---|
            | a | b |

            :::table rowsFrom=lines widths="1 2"
            | Item | Amount |
            |---|---:|
            | {{ item }} | {{ amount }} |
            :::

            :::if condition=paid
            Paid.
            :::

            :::pageBreak
            :::

            :::spacer spacingCm=1
            :::
            """);
        File.WriteAllBytes(Path.Combine(scope.Path, "logo.png"), []);

        var run = Run("template", "explain", "--template", template);

        Assert.True(run.ExitCode == 0, run.Error);
        string[] expected =
        [
            " 4  paragraph",
            " 6  list               ordered from 1, 2 items, loose",
            " 6    item",
            " 6      paragraph",
            " 7    item",
            " 7      paragraph",
            " 9      list           bullet, 1 item, tight",
            " 9        item",
            " 9          paragraph",
            "11  quote",
            "11    paragraph",
            "13  code block         fenced, js",
            "17  thematic break",
            "19  image              logo.png",
            "21  table              2 columns, 1 row",
            "25  :::table           rowsFrom=lines widths=\"1 2\", 2 columns, 1 row",
            "31  :::if              condition=paid",
            "32    paragraph",
            "35  :::pageBreak",
            "38  :::spacer          spacingCm=1",
            string.Empty,
            "No warnings.",
        ];
        Assert.Equal(expected, run.Output.ReplaceLineEndings("\n").TrimEnd('\n').Split('\n'));
    }

    [Fact]
    public void Explain_TemplateThatDoesntParse_ExitsOneWithTheError()
    {
        using var scope = new TempDirectory();
        var template = Write(scope, "bad.md", ":::banner\nText\n:::\n");

        var run = Run("template", "explain", "--template", template);

        Assert.Equal(1, run.ExitCode);
        Assert.Contains("Unsupported directive 'banner'", run.Error, StringComparison.Ordinal);
        Assert.Empty(run.Output);
    }

    [Fact]
    public void Explain_MissingTemplate_ExitsOne()
    {
        using var scope = new TempDirectory();

        var run = Run("template", "explain", "--template", Path.Combine(scope.Path, "missing.md"));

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
        using var output = new StringWriter();
        using var error = new StringWriter();
        using var input = new StringReader(string.Empty);

        var exitCode = NetPdfCommandLine.Run(args, new InvocationConfiguration { Output = output, Error = error }, input);

        return new CommandRun(exitCode, output.ToString(), error.ToString());
    }
}
