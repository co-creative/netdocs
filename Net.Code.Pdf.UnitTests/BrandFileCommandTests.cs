using System.CommandLine;
using Net.Code.Pdf.Commands;

namespace Net.Code.Pdf.UnitTests;

/// <summary>Brand files in the CLI: <c>template explain --effective</c>, <c>validate</c> and <c>render</c>.</summary>
public sealed class BrandFileCommandTests
{
    private const string Brand = "theme:\n  fontSize: 10\n  accentColor: \"#C8102E\"\n";

    [Fact]
    public void ExplainEffective_ListsEveryLookKeyWithItsSource_BeforeTheOutline()
    {
        using var scope = new TempDirectory();
        Write(scope, Path.Combine("brand", "acme.yml"), Brand);
        var template = Write(scope, Path.Combine("templates", "quote.md"), "---\nbrand: ../brand/acme.yml\ntheme:\n  fontSize: 11\n---\n# Quote\n");

        var run = Run("template", "explain", "--template", template, "--effective");

        Assert.Equal(0, run.ExitCode);
        Assert.Empty(run.Error);
        var lines = run.Output.ReplaceLineEndings("\n").Split('\n');
        Assert.Equal("Brand: ../brand/acme.yml", lines[0]);
        Assert.Contains("theme.fontSize = 11 (template)", lines);
        Assert.Contains("theme.accentColor = #C8102E (brand ../brand/acme.yml)", lines);
        Assert.Contains("theme.fontName = Helvetica (default)", lines);
        Assert.Contains("page.marginTopCm = 1.8 (default)", lines);
        var look = Array.IndexOf(lines, "theme.fontSize = 11 (template)");
        var outline = Array.FindIndex(lines, line => line.StartsWith("6  heading 1", StringComparison.Ordinal));
        Assert.True(look >= 0 && outline > look, run.Output);
        Assert.Contains(lines, line => line.StartsWith("- line 4: BRAND_OVERRIDE", StringComparison.Ordinal));
    }

    [Fact]
    public void Explain_WithoutEffective_PrintsNoLook()
    {
        using var scope = new TempDirectory();
        var template = Write(scope, "quote.md", "# Quote\n");

        var run = Run("template", "explain", "--template", template);

        Assert.Equal(0, run.ExitCode);
        Assert.DoesNotContain("Brand:", run.Output, StringComparison.Ordinal);
    }

    [Fact]
    public void Validate_NamesTheBrand_AndPrintsTheOverride()
    {
        using var scope = new TempDirectory();
        Write(scope, "acme.yml", Brand);
        var template = Write(scope, "quote.md", "---\nbrand: acme.yml\ntheme:\n  fontSize: 11\n---\n# Quote\n");

        var run = Run("template", "validate", "--template", template);

        Assert.Equal(0, run.ExitCode);
        Assert.Contains("Brand: acme.yml", run.Output, StringComparison.Ordinal);
        Assert.Contains("line 4: BRAND_OVERRIDE", run.Output, StringComparison.Ordinal);
    }

    [Fact]
    public void Validate_ContentKeyInTheBrand_FailsNamingTheBrandFileAndLine()
    {
        using var scope = new TempDirectory();
        Write(scope, "acme.yml", "theme:\n  fontSize: 10\ndata:\n  name: string\n");
        var template = Write(scope, "quote.md", "---\nbrand: acme.yml\n---\n# Quote\n");

        var run = Run("template", "validate", "--template", template);

        Assert.Equal(1, run.ExitCode);
        Assert.Contains("in brand file 'acme.yml' at line 3", run.Error, StringComparison.Ordinal);
    }

    [Fact]
    public void ValidateJson_InvalidBrandValue_IsMarkedOnTheBrandLine()
    {
        using var scope = new TempDirectory();
        Write(scope, "acme.yml", "theme:\n  accentColor: red\n");
        var template = Write(scope, "quote.md", "---\ndocumentTitle: Q\nbrand: acme.yml\n---\n# Quote\n");

        var run = Run("template", "validate", "--template", template, "--format", "json");

        Assert.Equal(1, run.ExitCode);
        var diagnostic = System.Text.Json.Nodes.JsonNode.Parse(run.Output)!["diagnostics"]!.AsArray().Single()!;
        Assert.Equal(3, diagnostic["range"]!["line"]!.GetValue<int>());
        Assert.Contains("from brand file 'acme.yml' at line 2", diagnostic["message"]!.GetValue<string>(), StringComparison.Ordinal);
        Assert.Empty(diagnostic["fixes"]!.AsArray());
    }

    [Fact]
    public void ValidateConformance_StandardFontFromTheBrand_IsMarkedOnTheBrandLine()
    {
        using var scope = new TempDirectory();
        Write(scope, "acme.yml", "theme:\n  fontName: Helvetica\n");
        var template = Write(scope, "quote.md", "---\ndocumentTitle: Q\nbrand: acme.yml\n---\n# Quote\n");

        var run = Run("template", "validate", "--template", template, "--conformance", "pdfa-2b", "--format", "json");

        Assert.Equal(1, run.ExitCode);
        var diagnostic = System.Text.Json.Nodes.JsonNode.Parse(run.Output)!["diagnostics"]!.AsArray().First()!;
        Assert.Equal(3, diagnostic["range"]!["line"]!.GetValue<int>());
        Assert.Contains("from brand file 'acme.yml' at line 2", diagnostic["message"]!.GetValue<string>(), StringComparison.Ordinal);
    }

    [Fact]
    public void Render_UsesTheBrand()
    {
        using var scope = new TempDirectory();
        Write(scope, "acme.yml", Brand);
        var branded = Write(scope, "branded.md", "---\nbrand: acme.yml\n---\n# Quote\n");
        var inline = Write(scope, "inline.md", $"---\n{Brand}---\n# Quote\n");
        var data = Write(scope, "data.json", "[{}]");

        Assert.Equal(0, Run("template", "render", "--template", branded, "--data", data, "--output", Path.Combine(scope.Path, "branded.pdf")).ExitCode);
        Assert.Equal(0, Run("template", "render", "--template", inline, "--data", data, "--output", Path.Combine(scope.Path, "inline.pdf")).ExitCode);

        Assert.Equal(File.ReadAllBytes(Path.Combine(scope.Path, "inline.pdf")), File.ReadAllBytes(Path.Combine(scope.Path, "branded.pdf")));
    }

    private static string Write(TempDirectory scope, string name, string content)
    {
        var path = Path.Combine(scope.Path, name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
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
