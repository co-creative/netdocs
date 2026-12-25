using System.Xml.Linq;

namespace Net.Code.Pdf.UnitTests;

/// <summary>
/// Requirement "MIT licence" (specs/package-release): the repository has an MIT licence, the package declares it and
/// packs the bundled third-party notices. CI checks the packed .nuspec as well.
/// </summary>
public sealed class PackageMetadataTests
{
    private static readonly XDocument Project =
        XDocument.Load(TemplateRenderingIntegrationTests.ExamplePath("..", "Net.Code.Pdf.Templating", "Net.Code.Pdf.Templating.csproj"));

    [Test]
    public async Task Repository_HasAnMitLicenceFile()
    {
        var licence = File.ReadAllText(TemplateRenderingIntegrationTests.ExamplePath("..", "LICENSE"));

        await Assert.That(licence).StartsWith("MIT License", StringComparison.Ordinal);
    }

    [Test]
    public async Task TemplatingPackage_DeclaresTheMitLicenceExpression()
    {
        await Assert.That(Project.Descendants("PackageLicenseExpression").Single().Value).IsEqualTo("MIT");
    }

    [Test]
    [Arguments("ADOBE-CORE14-NOTICE.txt")]
    [Arguments("sRGB2014-LICENSE.txt")]
    [Arguments("HYPHENATION-NOTICE.txt")]
    public async Task TemplatingPackage_PacksTheBundledNotices(string notice)
    {
        await Assert.That(Project.Descendants("None")).Contains(item =>
            (string?)item.Attribute("Pack") == "true" &&
            ((string?)item.Attribute("Include"))?.EndsWith(notice, StringComparison.Ordinal) == true);
    }
}
