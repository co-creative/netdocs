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

    [Fact]
    public void Repository_HasAnMitLicenceFile()
    {
        var licence = File.ReadAllText(TemplateRenderingIntegrationTests.ExamplePath("..", "LICENSE"));

        Assert.StartsWith("MIT License", licence, StringComparison.Ordinal);
    }

    [Fact]
    public void TemplatingPackage_DeclaresTheMitLicenceExpression()
    {
        Assert.Equal("MIT", Project.Descendants("PackageLicenseExpression").Single().Value);
    }

    [Theory]
    [InlineData("ADOBE-CORE14-NOTICE.txt")]
    [InlineData("sRGB2014-LICENSE.txt")]
    public void TemplatingPackage_PacksTheBundledNotices(string notice)
    {
        Assert.Contains(Project.Descendants("None"), item =>
            (string?)item.Attribute("Pack") == "true" &&
            ((string?)item.Attribute("Include"))?.EndsWith(notice, StringComparison.Ordinal) == true);
    }
}
