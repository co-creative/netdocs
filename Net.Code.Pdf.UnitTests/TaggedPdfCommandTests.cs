using System.CommandLine;
using Net.Code.Pdf.Commands;

namespace Net.Code.Pdf.UnitTests;

/// <summary>Tagging and PDF/UA in the CLI (specs/tagged-pdf/spec.md): <c>--tagged</c> and <c>--accessibility</c>.</summary>
public sealed class TaggedPdfCommandTests
{
    private const string Fonts = "fonts:\n  Lato:\n    regular: Lato-Regular.ttf\ntheme:\n  fontName: Lato\n";

    [Test]
    public async Task Render_Tagged_WritesAStructureTree()
    {
        using var scope = new TempDirectory();
        var template = Write(scope, "note.md", "---\ndocumentTitle: Note\n---\n# Note\n\ntext\n");
        var data = Write(scope, "data.json", "[{}]");
        var output = Path.Combine(scope.Path, "note.pdf");

        var run = Run("template", "render", "--template", template, "--data", data, "--output", output, "--tagged");

        await Assert.That(run.ExitCode).IsEqualTo(0);
        using var pdf = new PdfArchiveReader(File.ReadAllBytes(output));
        await Assert.That(pdf.Catalog.Data.ContainsKey("StructTreeRoot")).IsTrue();
        await Assert.That(pdf.Catalog.Data.ContainsKey("Metadata")).IsFalse();
    }

    [Test]
    public async Task Render_PdfUA_TagsIdentifiesAndWarnsAboutDecorativeImages()
    {
        using var scope = new TempDirectory();
        CopyFont(scope);
        File.Copy(TemplateRenderingIntegrationTests.ExamplePath("invoices", "assets", "logo.png"), Path.Combine(scope.Path, "logo.png"));
        var template = Write(scope, "note.md", $"---\ndocumentTitle: Note\n{Fonts}---\n# Note\n\n![](logo.png)\n");
        var data = Write(scope, "data.json", "[{}]");
        var output = Path.Combine(scope.Path, "note.pdf");

        var run = Run("template", "render", "--template", template, "--data", data, "--output", output, "--accessibility", "pdfua-1", "--conformance", "pdfa-2b");

        await Assert.That(run.ExitCode).IsEqualTo(0);
        await Assert.That(run.Error).Contains("Warning: note.md line 11: DECORATIVE_IMAGE", StringComparison.Ordinal);
        using var pdf = new PdfArchiveReader(File.ReadAllBytes(output));
        await Assert.That(pdf.Catalog.Data.ContainsKey("StructTreeRoot")).IsTrue();
        await Assert.That(pdf.XmpText).Contains("<pdfuaid:part>1</pdfuaid:part>", StringComparison.Ordinal);
        await Assert.That(pdf.PdfAIdentification).IsEqualTo("2B");
    }

    [Test]
    public async Task Render_PdfUAWithAStandardFont_FailsAndWritesNothing()
    {
        using var scope = new TempDirectory();
        var template = Write(scope, "note.md", "---\ndocumentTitle: Note\n---\n# Note\n");
        var data = Write(scope, "data.json", "[{}]");
        var output = Path.Combine(scope.Path, "note.pdf");

        var run = Run("template", "render", "--template", template, "--data", data, "--output", output, "--accessibility", "pdfua-1");

        await Assert.That(run.ExitCode).IsEqualTo(1);
        await Assert.That(run.Error).Contains("PDF/UA-1 requires every font to be embedded", StringComparison.Ordinal);
        await Assert.That(File.Exists(output)).IsFalse();
    }

    [Test]
    public async Task Render_UnknownAccessibility_Fails()
    {
        using var scope = new TempDirectory();
        var template = Write(scope, "note.md", "# Note\n");
        var data = Write(scope, "data.json", "[{}]");

        var run = Run("template", "render", "--template", template, "--data", data, "--output", Path.Combine(scope.Path, "n.pdf"), "--accessibility", "pdfua-2");

        await Assert.That(run.ExitCode).IsEqualTo(1);
        await Assert.That(run.Error).Contains("Unknown accessibility standard 'pdfua-2'; use one of none, pdfua-1.", StringComparison.Ordinal);
    }

    [Test]
    public async Task Validate_PdfUA_ReportsDecorativeImagesWithTheirRange()
    {
        using var scope = new TempDirectory();
        CopyFont(scope);
        var template = Write(scope, "note.md", $"---\ndocumentTitle: Note\n{Fonts}---\n# Note\n\n![](logo.png)\n");

        var plain = Run("template", "validate", "--template", template, "--format", "json");
        var accessible = Run("template", "validate", "--template", template, "--accessibility", "pdfua-1", "--format", "json");

        await Assert.That(plain.ExitCode).IsEqualTo(0);
        await Assert.That(plain.Output).DoesNotContain("DECORATIVE_IMAGE", StringComparison.Ordinal);
        await Assert.That(accessible.ExitCode).IsEqualTo(0);
        await Assert.That(accessible.Output).Contains("\"code\": \"DECORATIVE_IMAGE\"", StringComparison.Ordinal);
        await Assert.That(accessible.Output).Contains("\"line\": 11", StringComparison.Ordinal);
    }

    [Test]
    public async Task Validate_PdfUAFromTheOption_FailsOnTheTemplatesRules()
    {
        using var scope = new TempDirectory();
        var template = Write(scope, "note.md", "---\ndocumentTitle: Note\n---\n# Note\n\n### Detail\n");

        var text = Run("template", "validate", "--template", template, "--accessibility", "pdfua-1");
        var json = Run("template", "validate", "--template", template, "--accessibility", "pdfua-1", "--format", "json");

        await Assert.That(text.ExitCode).IsEqualTo(1);
        await Assert.That(text.Error).Contains("PDF/UA-1 requires every font to be embedded", StringComparison.Ordinal);
        await Assert.That(text.Error).Contains("skips a level", StringComparison.Ordinal);
        await Assert.That(text.Error).Contains("at line 6", StringComparison.Ordinal);
        await Assert.That(json.ExitCode).IsEqualTo(1);
        await Assert.That(json.Output).Contains("\"line\": 6", StringComparison.Ordinal);
    }

    [Test]
    [Arguments("tagged: true")]
    [Arguments("accessibility: pdfua-1")]
    public async Task BrandFile_RefusesTheContentKeys(string line)
    {
        using var scope = new TempDirectory();
        Write(scope, "brand.yml", $"theme:\n  fontSize: 10\n{line}\n");
        var template = Write(scope, "note.md", "---\nbrand: brand.yml\n---\n# Note\n");

        var run = Run("template", "validate", "--template", template);

        await Assert.That(run.ExitCode).IsEqualTo(1);
        await Assert.That(run.Error).Contains("brand.yml", StringComparison.Ordinal);
        await Assert.That(run.Error).Contains(line.Split(':')[0], StringComparison.Ordinal);
    }

    private static void CopyFont(TempDirectory scope) =>
        File.Copy(TemplateRenderingIntegrationTests.ExamplePath("fonts", "Lato-Regular.ttf"), Path.Combine(scope.Path, "Lato-Regular.ttf"));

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
