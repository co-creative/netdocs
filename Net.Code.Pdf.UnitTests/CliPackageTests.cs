using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Net.Code.Pdf.Commands;

namespace Net.Code.Pdf.UnitTests;

/// <summary>
/// The CLI's package (specs/package-release, requirements "MIT licence", "CLI as a .NET tool" and "Third-party
/// notices"). tools/ci-extra.sh packs, installs and runs the tool as well.
/// </summary>
public sealed partial class CliPackageTests
{
    private static readonly string ProjectFolder = TemplateRenderingIntegrationTests.ExamplePath("..", "Net.Code.Pdf");

    private static readonly XDocument Project = XDocument.Load(Path.Combine(ProjectFolder, "Net.Code.Pdf.csproj"));

    [Test]
    [Arguments("PackAsTool", "true")]
    [Arguments("ToolCommandName", "netpdf")]
    [Arguments("PackageId", "Net.Code.Pdf.Cli")]
    [Arguments("PackageLicenseExpression", "MIT")]
    public async Task Project_DeclaresTheTool(string property, string value)
    {
        await Assert.That(Project.Descendants(property).Single().Value).IsEqualTo(value);
    }

    [Test]
    [Arguments("THIRD-PARTY-NOTICES.txt")]
    [Arguments("ADOBE-CORE14-NOTICE.txt")]
    [Arguments("sRGB2014-LICENSE.txt")]
    [Arguments("ENTITIES-NOTICE.txt")]
    [Arguments("HYPHENATION-NOTICE.txt")]
    public async Task Project_PacksTheNotices(string notice)
    {
        await Assert.That(Project.Descendants("None")).Contains(item =>
            (string?)item.Attribute("Pack") == "true" &&
            ((string?)item.Attribute("Include"))?.EndsWith(notice, StringComparison.Ordinal) == true);
    }

    [Test]
    public async Task ThirdPartyNotices_NameEveryPackageTheToolShips_WithItsVersion()
    {
        var configuration = new DirectoryInfo(Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory)).Parent!.Name;
        var dependencies = Path.Combine(ProjectFolder, "bin", configuration, "net11.0", "netpdf.deps.json");
        using var document = JsonDocument.Parse(await File.ReadAllTextAsync(dependencies));
        var shipped = document.RootElement.GetProperty("libraries").EnumerateObject()
            .Where(library => library.Value.GetProperty("type").GetString() == "package")
            .Select(library => library.Name.Replace('/', ' '))
            .ToList();
        var notices = await File.ReadAllTextAsync(Path.Combine(ProjectFolder, "THIRD-PARTY-NOTICES.txt"));
        var named = PackageLine().Matches(notices).Select(match => match.Groups["package"].Value).ToList();

        await Assert.That(shipped).IsNotEmpty();
        await Assert.That(named).IsEquivalentTo(shipped);
    }

    [Test]
    public async Task Assembly_HasNoPublicTypes()
    {
        await Assert.That(typeof(NetPdfCommandLine).Assembly.GetExportedTypes()).IsEmpty();
    }

    [GeneratedRegex(@"^Package: (?<package>\S+ \S+) \([^)]+\)\r?$", RegexOptions.Multiline | RegexOptions.CultureInvariant)]
    private static partial Regex PackageLine();
}
