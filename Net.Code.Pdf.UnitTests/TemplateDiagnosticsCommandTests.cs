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

    [Test]
    public async Task Validate_TemplateWithAWarning_PrintsValidThenTheWarning_AndExitsZero()
    {
        using var scope = new TempDirectory();
        var template = Write(scope, "quote.md", WarningTemplate);

        var run = Run("template", "validate", "--template", template);

        await Assert.That(run.ExitCode).IsEqualTo(0);
        await Assert.That(run.Error).IsEmpty();
        var valid = run.Output.IndexOf("Template is valid.", StringComparison.Ordinal);
        var warning = run.Output.IndexOf("line 4: SETEXT_HEADING", StringComparison.Ordinal);
        await Assert.That(valid >= 0 && warning > valid).IsTrue().Because(run.Output);
    }

    [Test]
    public async Task Validate_WarningsAsErrors_PrintsTheWarning_AndExitsOne()
    {
        using var scope = new TempDirectory();
        var template = Write(scope, "quote.md", WarningTemplate);

        var run = Run("template", "validate", "--template", template, "--warnings-as-errors");

        await Assert.That(run.ExitCode).IsEqualTo(1);
        await Assert.That(run.Error).Contains("--warnings-as-errors", StringComparison.Ordinal);
        await Assert.That(run.Error).Contains("line 4: SETEXT_HEADING", StringComparison.Ordinal);
        await Assert.That(run.Output).DoesNotContain("Template is valid.", StringComparison.Ordinal);
    }

    [Test]
    public async Task Validate_WarningsAsErrors_WithoutWarnings_ExitsZero()
    {
        using var scope = new TempDirectory();
        var template = Write(scope, "quote.md", "# Quote\n\nThanks.\n");

        var run = Run("template", "validate", "--template", template, "--warnings-as-errors");

        await Assert.That(run.ExitCode).IsEqualTo(0);
        await Assert.That(run.Output.Trim()).IsEqualTo("Template is valid.");
    }

    [Test]
    public async Task Validate_ErrorsAndWarnings_PrintsBoth_AndExitsOne()
    {
        using var scope = new TempDirectory();
        var template = Write(scope, "quote.md", WarningTemplate + "\n{{ missing }}\n");
        var data = Write(scope, "data.json", "[{}]");

        var run = Run("template", "validate", "--template", template, "--data", data);

        await Assert.That(run.ExitCode).IsEqualTo(1);
        await Assert.That(run.Error).Contains("missing", StringComparison.Ordinal);
        await Assert.That(run.Error).Contains("SETEXT_HEADING", StringComparison.Ordinal);
    }

    public static IEnumerable<string> ExampleTemplates() => TemplateWarningTests.ExampleTemplates();

    // The repository's own templates stay warning-free (design: checked with --warnings-as-errors).
    [Test]
    [MethodDataSource(nameof(ExampleTemplates))]
    public async Task Validate_EveryExampleTemplate_PassesWithWarningsAsErrors(string template)
    {
        var path = TemplateRenderingIntegrationTests.ExamplePath([.. template.Split('/')]);

        var run = Run("template", "validate", "--template", path, "--warnings-as-errors");

        await Assert.That(run.ExitCode == 0).IsTrue().Because(run.Error);
    }

    // ---- template render ----

    [Test]
    public async Task Render_TemplateWithAWarning_PrintsItOnStderrOncePerRun_AndRenders()
    {
        using var scope = new TempDirectory();
        var template = Write(scope, "quote.md", WarningTemplate);
        var data = Write(scope, "data.json", """[{ "id": "a" }, { "id": "b" }, { "id": "c" }]""");
        var output = Path.Combine(scope.Path, "out");

        var run = Run("template", "render", "--template", template, "--data", data, "--output", output, "--name", "{id}.pdf");

        await Assert.That(run.ExitCode).IsEqualTo(0);
        await Assert.That(run.Error.Split('\n', StringSplitOptions.RemoveEmptyEntries)).HasSingleItem(line => line.Contains("SETEXT_HEADING", StringComparison.Ordinal));
        await Assert.That(run.Error).Contains("quote.md line 4: SETEXT_HEADING", StringComparison.Ordinal);
        await Assert.That(Directory.GetFiles(output, "*.pdf").Length).IsEqualTo(3);
    }

    [Test]
    public async Task Render_TemplateWithoutWarnings_WritesNothingOnStderr()
    {
        using var scope = new TempDirectory();
        var template = Write(scope, "quote.md", "# Quote\n");
        var data = Write(scope, "data.json", "[{}]");

        var run = Run("template", "render", "--template", template, "--data", data, "--output", Path.Combine(scope.Path, "quote.pdf"));

        await Assert.That(run.ExitCode).IsEqualTo(0);
        await Assert.That(run.Error).IsEmpty();
    }

    // ---- template explain ----

    [Test]
    public async Task Explain_DashedLineUnderText_ShowsALevelTwoHeadingAndTheWarning()
    {
        using var scope = new TempDirectory();
        var template = Write(scope, "quote.md", WarningTemplate);

        var run = Run("template", "explain", "--template", template);

        await Assert.That(run.ExitCode).IsEqualTo(0);
        await Assert.That(run.Error).IsEmpty();
        var lines = run.Output.ReplaceLineEndings("\n").Split('\n');
        await Assert.That(lines).Contains(line => line.StartsWith("1  heading 1", StringComparison.Ordinal) && line.EndsWith("Quote", StringComparison.Ordinal));
        await Assert.That(lines).Contains(line => line.StartsWith("3  heading 2", StringComparison.Ordinal) && line.Contains("Total due", StringComparison.Ordinal) && line.EndsWith("warning SETEXT_HEADING", StringComparison.Ordinal));
        await Assert.That(lines).Contains(line => line.StartsWith("6  paragraph", StringComparison.Ordinal));
        await Assert.That(lines).Contains(line => line.StartsWith("- line 4: SETEXT_HEADING", StringComparison.Ordinal));
    }

    [Test]
    public async Task Explain_ShowsEveryKindOfBlock_IndentedByNesting()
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

        await Assert.That(run.ExitCode == 0).IsTrue().Because(run.Error);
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
        await Assert.That(run.Output.ReplaceLineEndings("\n").TrimEnd('\n').Split('\n')).IsEquivalentTo(expected, CollectionOrdering.Matching);
    }

    [Test]
    public async Task Explain_TemplateThatDoesntParse_ExitsOneWithTheError()
    {
        using var scope = new TempDirectory();
        var template = Write(scope, "bad.md", ":::banner\nText\n:::\n");

        var run = Run("template", "explain", "--template", template);

        await Assert.That(run.ExitCode).IsEqualTo(1);
        await Assert.That(run.Error).Contains("Unsupported directive 'banner'", StringComparison.Ordinal);
        await Assert.That(run.Output).IsEmpty();
    }

    [Test]
    public async Task Explain_MissingTemplate_ExitsOne()
    {
        using var scope = new TempDirectory();

        var run = Run("template", "explain", "--template", Path.Combine(scope.Path, "missing.md"));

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
        using var output = new StringWriter();
        using var error = new StringWriter();
        using var input = new StringReader(string.Empty);

        var exitCode = NetPdfCommandLine.Run(args, new InvocationConfiguration { Output = output, Error = error }, input);

        return new CommandRun(exitCode, output.ToString(), error.ToString());
    }
}
