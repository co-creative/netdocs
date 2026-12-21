using System.CommandLine;
using Net.Code.Pdf.Commands;

namespace Net.Code.Pdf.UnitTests;

/// <summary>Brand files in the CLI: <c>template explain --effective</c>, <c>validate</c> and <c>render</c>.</summary>
public sealed class BrandFileCommandTests
{
    private const string Brand = "theme:\n  fontSize: 10\n  accentColor: \"#C8102E\"\n";

    [Test]
    public async Task ExplainEffective_ListsEveryLookKeyWithItsSource_BeforeTheOutline()
    {
        using var scope = new TempDirectory();
        Write(scope, Path.Combine("brand", "acme.yml"), Brand);
        var template = Write(scope, Path.Combine("templates", "quote.md"), "---\nbrand: ../brand/acme.yml\ntheme:\n  fontSize: 11\n---\n# Quote\n");

        var run = Run("template", "explain", "--template", template, "--effective");

        await Assert.That(run.ExitCode).IsEqualTo(0);
        await Assert.That(run.Error).IsEmpty();
        var lines = run.Output.ReplaceLineEndings("\n").Split('\n');
        await Assert.That(lines[0]).IsEqualTo("Brand: ../brand/acme.yml");
        await Assert.That(lines).Contains("theme.fontSize = 11 (template)");
        await Assert.That(lines).Contains("theme.accentColor = #C8102E (brand ../brand/acme.yml)");
        await Assert.That(lines).Contains("theme.fontName = Helvetica (default)");
        await Assert.That(lines).Contains("page.marginTopCm = 1.8 (default)");
        var look = Array.IndexOf(lines, "theme.fontSize = 11 (template)");
        var outline = Array.FindIndex(lines, line => line.StartsWith("6  heading 1", StringComparison.Ordinal));
        await Assert.That(look >= 0 && outline > look).IsTrue().Because(run.Output);
        await Assert.That(lines).Contains(line => line.StartsWith("- line 4: BRAND_OVERRIDE", StringComparison.Ordinal));
    }

    [Test]
    public async Task Explain_WithoutEffective_PrintsNoLook()
    {
        using var scope = new TempDirectory();
        var template = Write(scope, "quote.md", "# Quote\n");

        var run = Run("template", "explain", "--template", template);

        await Assert.That(run.ExitCode).IsEqualTo(0);
        await Assert.That(run.Output).DoesNotContain("Brand:", StringComparison.Ordinal);
    }

    [Test]
    public async Task Validate_NamesTheBrand_AndPrintsTheOverride()
    {
        using var scope = new TempDirectory();
        Write(scope, "acme.yml", Brand);
        var template = Write(scope, "quote.md", "---\nbrand: acme.yml\ntheme:\n  fontSize: 11\n---\n# Quote\n");

        var run = Run("template", "validate", "--template", template);

        await Assert.That(run.ExitCode).IsEqualTo(0);
        await Assert.That(run.Output).Contains("Brand: acme.yml", StringComparison.Ordinal);
        await Assert.That(run.Output).Contains("line 4: BRAND_OVERRIDE", StringComparison.Ordinal);
    }

    [Test]
    public async Task Validate_ContentKeyInTheBrand_FailsNamingTheBrandFileAndLine()
    {
        using var scope = new TempDirectory();
        Write(scope, "acme.yml", "theme:\n  fontSize: 10\ndata:\n  name: string\n");
        var template = Write(scope, "quote.md", "---\nbrand: acme.yml\n---\n# Quote\n");

        var run = Run("template", "validate", "--template", template);

        await Assert.That(run.ExitCode).IsEqualTo(1);
        await Assert.That(run.Error).Contains("in brand file 'acme.yml' at line 3", StringComparison.Ordinal);
    }

    [Test]
    public async Task ValidateJson_InvalidBrandValue_IsMarkedOnTheBrandLine()
    {
        using var scope = new TempDirectory();
        Write(scope, "acme.yml", "theme:\n  accentColor: red\n");
        var template = Write(scope, "quote.md", "---\ndocumentTitle: Q\nbrand: acme.yml\n---\n# Quote\n");

        var run = Run("template", "validate", "--template", template, "--format", "json");

        await Assert.That(run.ExitCode).IsEqualTo(1);
        var diagnostic = System.Text.Json.Nodes.JsonNode.Parse(run.Output)!["diagnostics"]!.AsArray().Single()!;
        await Assert.That(diagnostic["range"]!["line"]!.GetValue<int>()).IsEqualTo(3);
        await Assert.That(diagnostic["message"]!.GetValue<string>()).Contains("from brand file 'acme.yml' at line 2", StringComparison.Ordinal);
        await Assert.That(diagnostic["fixes"]!.AsArray()).IsEmpty();
    }

    [Test]
    public async Task ValidateConformance_StandardFontFromTheBrand_IsMarkedOnTheBrandLine()
    {
        using var scope = new TempDirectory();
        Write(scope, "acme.yml", "theme:\n  fontName: Helvetica\n");
        var template = Write(scope, "quote.md", "---\ndocumentTitle: Q\nbrand: acme.yml\n---\n# Quote\n");

        var run = Run("template", "validate", "--template", template, "--conformance", "pdfa-2b", "--format", "json");

        await Assert.That(run.ExitCode).IsEqualTo(1);
        var diagnostic = System.Text.Json.Nodes.JsonNode.Parse(run.Output)!["diagnostics"]!.AsArray().First()!;
        await Assert.That(diagnostic["range"]!["line"]!.GetValue<int>()).IsEqualTo(3);
        await Assert.That(diagnostic["message"]!.GetValue<string>()).Contains("from brand file 'acme.yml' at line 2", StringComparison.Ordinal);
    }

    [Test]
    public async Task Render_UsesTheBrand()
    {
        using var scope = new TempDirectory();
        Write(scope, "acme.yml", Brand);
        var branded = Write(scope, "branded.md", "---\nbrand: acme.yml\n---\n# Quote\n");
        var inline = Write(scope, "inline.md", $"---\n{Brand}---\n# Quote\n");
        var data = Write(scope, "data.json", "[{}]");

        await Assert.That(Run("template", "render", "--template", branded, "--data", data, "--output", Path.Combine(scope.Path, "branded.pdf")).ExitCode).IsEqualTo(0);
        await Assert.That(Run("template", "render", "--template", inline, "--data", data, "--output", Path.Combine(scope.Path, "inline.pdf")).ExitCode).IsEqualTo(0);

        await Assert.That(File.ReadAllBytes(Path.Combine(scope.Path, "branded.pdf"))).IsEquivalentTo(File.ReadAllBytes(Path.Combine(scope.Path, "inline.pdf")), CollectionOrdering.Matching);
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
