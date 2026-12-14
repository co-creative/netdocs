using Net.Code.Pdf.Site;

namespace Net.Code.Pdf.UnitTests;

/// <summary>
/// Requirement "Complete navigation and valid links" (specs/documentation-site): the site build fails on a page that
/// isn't in the navigation and on a link to a missing page or file. The real docs/ is built by tools/build-site.sh
/// in the Pages workflow, after the examples are rendered.
/// </summary>
public sealed class DocumentationSiteTests
{
    private const string Config = """
        {
          "title": "Test",
          "description": "Test site",
          "repository": "https://github.com/example/test",
          "siteUrl": "https://example.github.io/test/",
          "sections": [ { "id": "start", "title": "Start", "pages": [ "index.md" ] } ]
        }
        """;

    [Fact]
    public void Build_ListedPagesWithValidLinks_HasNoErrors()
    {
        var result = Build(("index.md", "# Home\n\nSee [the overview](#home)."));

        Assert.Empty(result.Errors);
        Assert.Equal(1, result.PageCount);
    }

    [Fact]
    public void Build_PageMissingFromTheNavigation_FailsNamingThePage()
    {
        var result = Build(("index.md", "# Home"), ("templating/new-page.md", "# New page"));

        Assert.Contains(result.Errors, error => error.Contains("templating/new-page.md", StringComparison.Ordinal));
    }

    [Fact]
    public void Build_LinkToAMissingPage_FailsNamingThePageAndTheLink()
    {
        var result = Build(("index.md", "# Home\n\nSee [missing](missing.md)."));

        Assert.Contains(result.Errors, error =>
            error.Contains("index.md", StringComparison.Ordinal) && error.Contains("missing.md", StringComparison.Ordinal));
    }

    private static SiteBuildResult Build(params (string Path, string Content)[] pages)
    {
        using var scope = new TempDirectory();
        var docs = Path.Combine(scope.Path, "docs");
        Directory.CreateDirectory(docs);
        File.WriteAllText(Path.Combine(docs, "site.json"), Config);
        foreach (var (path, content) in pages)
        {
            var file = Path.Combine(docs, path);
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllText(file, content);
        }

        return SiteBuilder.Build(docs, Path.Combine(scope.Path, "_site"));
    }
}
