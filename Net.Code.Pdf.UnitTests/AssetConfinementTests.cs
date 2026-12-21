using System.CommandLine;
using System.Text.Json;
using Net.Code.Pdf.Commands;
using Net.Code.Pdf.Templating;
using UglyToad.PdfPig;

namespace Net.Code.Pdf.UnitTests;

/// <summary>
/// Image paths that come from record data resolve inside the asset root (the template's directory, or
/// <c>--assets</c>); paths written in the template itself keep their behaviour; <c>data:</c> URIs are unaffected.
/// </summary>
public sealed class AssetConfinementTests
{
    private const string DataPathTemplate = """
        Intro

        :::image path="{{ logo }}" width=2
        :::
        """;

    private const string LiteralParentPathTemplate = """
        Intro

        :::image path="../assets/logo.png" width=2
        :::
        """;

    // ---- library ----

    [Test]
    public async Task Load_DataPathEscapingTheTemplateDirectory_FailsNamingRecordAndPath()
    {
        using var scope = new TempDirectory();
        var templatePath = Layout(scope, DataPathTemplate);
        var template = DocumentTemplate.Load(templatePath);

        var exception = Assert.ThrowsExactly<DocumentTemplateException>(() => template.Render(Json("""{ "logo": "../assets/logo.png" }""")));

        await Assert.That(exception.Record).IsEqualTo("1");
        await Assert.That(exception.Line).IsEqualTo(3);
        await Assert.That(exception.Message).Contains("'../assets/logo.png'", StringComparison.Ordinal);
        await Assert.That(exception.Message).Contains("outside the asset root", StringComparison.Ordinal);
    }

    [Test]
    public async Task Load_DataPathInsideTheRoot_Renders()
    {
        using var scope = new TempDirectory();
        var templatePath = Layout(scope, DataPathTemplate);
        File.WriteAllBytes(Path.Combine(scope.Path, "templates", "inside.png"), Png());
        var template = DocumentTemplate.Load(templatePath);

        using var pdf = PdfDocument.Open(template.Render(Json("""{ "logo": "inside.png" }""")));

        await Assert.That(pdf.GetPage(1).GetImages()).HasSingleItem();
    }

    [Test]
    public async Task DataUri_FromData_IsUnaffected()
    {
        using var scope = new TempDirectory();
        var template = DocumentTemplate.Load(Layout(scope, DataPathTemplate));
        var uri = "data:image/png;base64," + Convert.ToBase64String(Png());

        using var pdf = PdfDocument.Open(template.Render(Json($$"""{ "logo": "{{uri}}" }""")));

        await Assert.That(pdf.GetPage(1).GetImages()).HasSingleItem();
    }

    // ---- CLI ----

    [Test]
    public async Task Render_LiteralParentPathInTheTemplate_StillWorks()
    {
        using var scope = new TempDirectory();
        var templatePath = Layout(scope, LiteralParentPathTemplate);
        var data = WriteData(scope, """[{ "id": 1 }]""");
        var output = Path.Combine(scope.Path, "out.pdf");

        var run = Cli.Run("template", "render", "--template", templatePath, "--data", data, "--output", output);

        await Assert.That(run.ExitCode).IsEqualTo(0);
        await Assert.That(File.Exists(output)).IsTrue();
    }

    [Test]
    public async Task Render_DataPathEscapingTheTemplateDirectory_ReturnsOneNamingRecordAndPath()
    {
        using var scope = new TempDirectory();
        var templatePath = Layout(scope, DataPathTemplate);
        var data = WriteData(scope, """[{ "id": "a", "logo": "assets/logo.png" }, { "id": "b", "logo": "../assets/logo.png" }]""");
        var output = Path.Combine(scope.Path, "out");

        var run = Cli.Run(
            "template", "render", "--template", templatePath, "--data", data, "--output", output, "--name", "{id}.pdf");

        await Assert.That(run.ExitCode).IsEqualTo(1);
        await Assert.That(run.Error).Contains("'../assets/logo.png'", StringComparison.Ordinal);
        await Assert.That(run.Error).Contains("outside the asset root", StringComparison.Ordinal);
        await Assert.That(run.Error).Contains("--assets", StringComparison.Ordinal);
        await Assert.That(run.Error).Contains("record 2", StringComparison.Ordinal);
        await Assert.That(Directory.Exists(output)).IsFalse();
    }

    [Test]
    public async Task Render_DataPathWithAnAbsolutePath_ReturnsOne()
    {
        using var scope = new TempDirectory();
        var templatePath = Layout(scope, DataPathTemplate);
        var absolute = Path.Combine(scope.Path, "assets", "logo.png");
        var data = WriteData(scope, JsonSerializer.Serialize(new[] { new { logo = absolute } }));

        var run = Cli.Run(
            "template", "validate", "--template", templatePath, "--data", data);

        await Assert.That(run.ExitCode).IsEqualTo(1);
        await Assert.That(run.Error).Contains("outside the asset root", StringComparison.Ordinal);
        await Assert.That(run.Error).Contains("record 1", StringComparison.Ordinal);
    }

    [Test]
    public async Task Render_WithAssetsOption_AllowsDataPathsInsideThatRoot()
    {
        using var scope = new TempDirectory();
        var templatePath = Layout(scope, DataPathTemplate);
        var data = WriteData(scope, """[{ "logo": "../assets/logo.png" }]""");
        var output = Path.Combine(scope.Path, "out.pdf");

        var validate = Cli.Run(
            "template", "validate", "--template", templatePath, "--data", data, "--assets", scope.Path);
        var render = Cli.Run(
            "template", "render", "--template", templatePath, "--data", data, "--output", output,
            "--assets", scope.Path);

        await Assert.That(validate.ExitCode).IsEqualTo(0);
        await Assert.That(render.ExitCode).IsEqualTo(0);
        using var pdf = PdfDocument.Open(output);
        await Assert.That(pdf.GetPage(1).GetImages()).HasSingleItem();
    }

    [Test]
    public async Task Render_WithAssetsOption_StillRejectsDataPathsOutsideThatRoot()
    {
        using var scope = new TempDirectory();
        var templatePath = Layout(scope, DataPathTemplate);
        var data = WriteData(scope, """[{ "logo": "../../secret.png" }]""");

        var run = Cli.Run(
            "template", "validate", "--template", templatePath, "--data", data, "--assets", scope.Path);

        await Assert.That(run.ExitCode).IsEqualTo(1);
        await Assert.That(run.Error).Contains("'../../secret.png'", StringComparison.Ordinal);
    }

    [Test]
    public async Task Render_WithAMissingAssetsDirectory_ReturnsOne()
    {
        using var scope = new TempDirectory();
        var templatePath = Layout(scope, DataPathTemplate);
        var data = WriteData(scope, """[{ "logo": "x.png" }]""");
        var missing = Path.Combine(scope.Path, "missing");

        var run = Cli.Run(
            "template", "render", "--template", templatePath, "--data", data,
            "--output", Path.Combine(scope.Path, "out.pdf"), "--assets", missing);

        await Assert.That(run.ExitCode).IsEqualTo(1);
        await Assert.That(run.Error).Contains(missing, StringComparison.Ordinal);
        await Assert.That(File.Exists(Path.Combine(scope.Path, "out.pdf"))).IsFalse();
    }

    [Test]
    public async Task Validate_DataPathWithAPrefixOfTheRoot_IsOutside()
    {
        // "templates2" starts with "templates" but isn't inside it.
        using var scope = new TempDirectory();
        var templatePath = Layout(scope, DataPathTemplate);
        Directory.CreateDirectory(Path.Combine(scope.Path, "templates2"));
        File.WriteAllBytes(Path.Combine(scope.Path, "templates2", "logo.png"), Png());
        var data = WriteData(scope, """[{ "logo": "../templates2/logo.png" }]""");

        var run = Cli.Run("template", "validate", "--template", templatePath, "--data", data);

        await Assert.That(run.ExitCode).IsEqualTo(1);
        await Assert.That(run.Error).Contains("outside the asset root", StringComparison.Ordinal);
    }

    [Test]
    [Arguments(@"C:\Windows\win.ini")]
    [Arguments(@"\\server\share\logo.png")]
    [Arguments(@"..\assets\logo.png")]
    public async Task Validate_WindowsStylePathsOutsideTheRoot_AreOutsideOnWindows(string path)
    {
        if (!OperatingSystem.IsWindows())
        {
            return; // On other systems these are plain file names inside the root.
        }

        using var scope = new TempDirectory();
        var templatePath = Layout(scope, DataPathTemplate);
        var data = WriteData(scope, JsonSerializer.Serialize(new[] { new { logo = path } }));

        var run = Cli.Run("template", "validate", "--template", templatePath, "--data", data);

        await Assert.That(run.ExitCode).IsEqualTo(1);
        await Assert.That(run.Error).Contains("outside the asset root", StringComparison.Ordinal);
    }

    [Test]
    public async Task Validate_DataPathThroughASymbolicLinkLeavingTheRoot_IsOutside()
    {
        using var scope = new TempDirectory();
        var templatePath = Layout(scope, DataPathTemplate);
        var link = Path.Combine(scope.Path, "templates", "linked");
        try
        {
            Directory.CreateSymbolicLink(link, Path.Combine(scope.Path, "assets"));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return; // Creating symbolic links needs a privilege on Windows.
        }

        var data = WriteData(scope, """[{ "logo": "linked/logo.png" }]""");

        var run = Cli.Run("template", "validate", "--template", templatePath, "--data", data);

        await Assert.That(run.ExitCode).IsEqualTo(1);
        await Assert.That(run.Error).Contains("outside the asset root", StringComparison.Ordinal);
    }

    // scope/templates/t.md, scope/assets/logo.png
    private static string Layout(TempDirectory scope, string template)
    {
        Directory.CreateDirectory(Path.Combine(scope.Path, "templates", "assets"));
        Directory.CreateDirectory(Path.Combine(scope.Path, "assets"));
        File.WriteAllBytes(Path.Combine(scope.Path, "assets", "logo.png"), Png());
        File.WriteAllBytes(Path.Combine(scope.Path, "templates", "assets", "logo.png"), Png());
        var templatePath = Path.Combine(scope.Path, "templates", "t.md");
        File.WriteAllText(templatePath, template);
        return templatePath;
    }

    private static string WriteData(TempDirectory scope, string json)
    {
        var path = Path.Combine(scope.Path, "data.json");
        File.WriteAllText(path, json);
        return path;
    }

    private static byte[] Png() => TestPng.Build(4, 4, 8, 0, (x, y) => x * 60);

    private static object Json(string json)
    {
        using var document = JsonDocument.Parse(json);
        return document.RootElement.Clone();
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
