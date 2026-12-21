using System.Xml.Linq;
using Net.Code.Pdf.Templating;

namespace Net.Code.Pdf.UnitTests;

/// <summary>
/// Requirement "No third-party PDF dependency" (specs/pdf-writer): the templating library references no PDF library.
/// CI checks the packed .nuspec as well.
/// </summary>
public sealed class PackageDependencyTests
{
    [Test]
    public async Task TemplatingAssembly_ReferencesNoPdfLibrary()
    {
        var references = typeof(DocumentTemplate).Assembly.GetReferencedAssemblies().Select(name => name.Name ?? string.Empty);

        await Assert.That(references).DoesNotContain(name => name.StartsWith("UglyToad", StringComparison.OrdinalIgnoreCase) ||
            name.Contains("PdfSharp", StringComparison.OrdinalIgnoreCase) || name.Contains("iText", StringComparison.OrdinalIgnoreCase));
    }

    [Test]
    public async Task TemplatingProject_HasNoPackageReferences()
    {
        var project = XDocument.Load(TemplateRenderingIntegrationTests.ExamplePath("..", "Net.Code.Pdf.Templating", "Net.Code.Pdf.Templating.csproj"));

        await Assert.That(project.Descendants("PackageReference")).IsEmpty();
    }
}
