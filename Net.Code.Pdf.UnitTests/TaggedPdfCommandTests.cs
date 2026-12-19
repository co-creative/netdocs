using System.CommandLine;
using Net.Code.Pdf.Commands;

namespace Net.Code.Pdf.UnitTests;

/// <summary>Tagging and PDF/UA in the CLI (specs/tagged-pdf/spec.md): <c>--tagged</c> and <c>--accessibility</c>.</summary>
public sealed class TaggedPdfCommandTests
{
    private const string Fonts = "fonts:\n  Lato:\n    regular: Lato-Regular.ttf\ntheme:\n  fontName: Lato\n";

    [Fact]
    public void Render_Tagged_WritesAStructureTree()
    {
        using var scope = new TempDirectory();
        var template = Write(scope, "note.md", "---\ndocumentTitle: Note\n---\n# Note\n\ntext\n");
        var data = Write(scope, "data.json", "[{}]");
        var output = Path.Combine(scope.Path, "note.pdf");

        var run = Run("template", "render", "--template", template, "--data", data, "--output", output, "--tagged");

        Assert.Equal(0, run.ExitCode);
        using var pdf = new PdfArchiveReader(File.ReadAllBytes(output));
        Assert.True(pdf.Catalog.Data.ContainsKey("StructTreeRoot"));
        Assert.False(pdf.Catalog.Data.ContainsKey("Metadata"));
    }

    [Fact]
    public void Render_PdfUA_TagsIdentifiesAndWarnsAboutDecorativeImages()
    {
        using var scope = new TempDirectory();
        CopyFont(scope);
        File.Copy(TemplateRenderingIntegrationTests.ExamplePath("invoices", "assets", "logo.png"), Path.Combine(scope.Path, "logo.png"));
        var template = Write(scope, "note.md", $"---\ndocumentTitle: Note\n{Fonts}---\n# Note\n\n![](logo.png)\n");
        var data = Write(scope, "data.json", "[{}]");
        var output = Path.Combine(scope.Path, "note.pdf");

        var run = Run("template", "render", "--template", template, "--data", data, "--output", output, "--accessibility", "pdfua-1", "--conformance", "pdfa-2b");

        Assert.Equal(0, run.ExitCode);
        Assert.Contains("Warning: note.md line 11: DECORATIVE_IMAGE", run.Error, StringComparison.Ordinal);
        using var pdf = new PdfArchiveReader(File.ReadAllBytes(output));
        Assert.True(pdf.Catalog.Data.ContainsKey("StructTreeRoot"));
        Assert.Contains("<pdfuaid:part>1</pdfuaid:part>", pdf.XmpText, StringComparison.Ordinal);
        Assert.Equal("2B", pdf.PdfAIdentification);
    }

    [Fact]
    public void Render_PdfUAWithAStandardFont_FailsAndWritesNothing()
    {
        using var scope = new TempDirectory();
        var template = Write(scope, "note.md", "---\ndocumentTitle: Note\n---\n# Note\n");
        var data = Write(scope, "data.json", "[{}]");
        var output = Path.Combine(scope.Path, "note.pdf");

        var run = Run("template", "render", "--template", template, "--data", data, "--output", output, "--accessibility", "pdfua-1");

        Assert.Equal(1, run.ExitCode);
        Assert.Contains("PDF/UA-1 requires every font to be embedded", run.Error, StringComparison.Ordinal);
        Assert.False(File.Exists(output));
    }

    [Fact]
    public void Render_UnknownAccessibility_Fails()
    {
        using var scope = new TempDirectory();
        var template = Write(scope, "note.md", "# Note\n");
        var data = Write(scope, "data.json", "[{}]");

        var run = Run("template", "render", "--template", template, "--data", data, "--output", Path.Combine(scope.Path, "n.pdf"), "--accessibility", "pdfua-2");

        Assert.Equal(1, run.ExitCode);
        Assert.Contains("Unknown accessibility standard 'pdfua-2'; use one of none, pdfua-1.", run.Error, StringComparison.Ordinal);
    }

    [Fact]
    public void Validate_PdfUA_ReportsDecorativeImagesWithTheirRange()
    {
        using var scope = new TempDirectory();
        CopyFont(scope);
        var template = Write(scope, "note.md", $"---\ndocumentTitle: Note\n{Fonts}---\n# Note\n\n![](logo.png)\n");

        var plain = Run("template", "validate", "--template", template, "--format", "json");
        var accessible = Run("template", "validate", "--template", template, "--accessibility", "pdfua-1", "--format", "json");

        Assert.Equal(0, plain.ExitCode);
        Assert.DoesNotContain("DECORATIVE_IMAGE", plain.Output, StringComparison.Ordinal);
        Assert.Equal(0, accessible.ExitCode);
        Assert.Contains("\"code\": \"DECORATIVE_IMAGE\"", accessible.Output, StringComparison.Ordinal);
        Assert.Contains("\"line\": 11", accessible.Output, StringComparison.Ordinal);
    }

    [Fact]
    public void Validate_PdfUAFromTheOption_FailsOnTheTemplatesRules()
    {
        using var scope = new TempDirectory();
        var template = Write(scope, "note.md", "---\ndocumentTitle: Note\n---\n# Note\n\n### Detail\n");

        var text = Run("template", "validate", "--template", template, "--accessibility", "pdfua-1");
        var json = Run("template", "validate", "--template", template, "--accessibility", "pdfua-1", "--format", "json");

        Assert.Equal(1, text.ExitCode);
        Assert.Contains("PDF/UA-1 requires every font to be embedded", text.Error, StringComparison.Ordinal);
        Assert.Contains("skips a level", text.Error, StringComparison.Ordinal);
        Assert.Contains("at line 6", text.Error, StringComparison.Ordinal);
        Assert.Equal(1, json.ExitCode);
        Assert.Contains("\"line\": 6", json.Output, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("tagged: true")]
    [InlineData("accessibility: pdfua-1")]
    public void BrandFile_RefusesTheContentKeys(string line)
    {
        using var scope = new TempDirectory();
        Write(scope, "brand.yml", $"theme:\n  fontSize: 10\n{line}\n");
        var template = Write(scope, "note.md", "---\nbrand: brand.yml\n---\n# Note\n");

        var run = Run("template", "validate", "--template", template);

        Assert.Equal(1, run.ExitCode);
        Assert.Contains("brand.yml", run.Error, StringComparison.Ordinal);
        Assert.Contains(line.Split(':')[0], run.Error, StringComparison.Ordinal);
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
