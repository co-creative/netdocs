using Net.Code.Pdf.Site;

namespace Net.Code.Pdf.UnitTests;

/// <summary>
/// Requirement "Complete navigation and valid links" (specs/documentation-site): the site build fails on a page that
/// isn't in the navigation and on a link to a missing page or file. The real docs/ is built by tools/build-site.sh
/// in the Pages workflow, after the examples are rendered and the playground is published.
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

    [Fact]
    public void Build_LinkIntoAnOptionalFolderThatIsMissing_IsNotReported()
    {
        // A docs-only build has no playground: the site build publishes it (specs/documentation-site).
        var config = Config.Replace("\"sections\"", "\"optionalFolders\": [\"playground\"],\n  \"sections\"", StringComparison.Ordinal);
        const string page = "# Home\n\n[Playground](https://example.github.io/test/playground/?sample=quote), [other](https://example.github.io/test/other/).";

        var result = BuildWith(config, ("index.md", page));

        Assert.DoesNotContain(result.Errors, error => error.Contains("playground", StringComparison.Ordinal));
        Assert.Contains(result.Errors, error => error.Contains("other/", StringComparison.Ordinal));
    }

    [Fact]
    public void Build_PublishedPlayground_GetsTheSiteHeaderWithItsTabCurrent()
    {
        var (result, playground) = BuildWithPlayground("<body>\n<!-- site:header --><p>fallback</p><!-- /site:header -->\n<div id=\"app\"></div>\n</body>");

        Assert.Empty(result.Errors);
        Assert.DoesNotContain("fallback", playground, StringComparison.Ordinal);
        Assert.Contains("<header class=\"site-header\">", playground, StringComparison.Ordinal);
        Assert.Contains("<a href=\"../\">Start</a><a href=\"./\" aria-current=\"true\">Playground</a>", playground, StringComparison.Ordinal);
        Assert.Contains("<dialog class=\"search\"", playground, StringComparison.Ordinal);
    }

    [Fact]
    public void Build_PublishedPlaygroundWithoutTheHeaderBlock_FailsNamingThePlayground()
    {
        var (result, _) = BuildWithPlayground("<body><div id=\"app\"></div></body>");

        Assert.Contains(result.Errors, error => error.StartsWith("playground/index.html: has no", StringComparison.Ordinal));
    }

    [Fact]
    public void Build_WithAVersion_ShowsItNextToTheTitleAndPutsItInPlaceOfThePlaceholder()
    {
        using var scope = new TempDirectory();
        var docs = Path.Combine(scope.Path, "docs");
        var output = Path.Combine(scope.Path, "_site");
        Directory.CreateDirectory(docs);
        File.WriteAllText(Path.Combine(docs, "site.json"), Config.Replace("\"index.md\" ]", "\"index.md\", \"RELEASE_NOTES.md\" ]", StringComparison.Ordinal));
        File.WriteAllText(Path.Combine(docs, "index.md"), "# Home\n\n```xml\n<PackageReference Include=\"Net.Code.Pdf.Templating\" Version=\"{{version}}\" />\n```\n");
        File.WriteAllText(Path.Combine(docs, "RELEASE_NOTES.md"), "# Release notes");

        var result = SiteBuilder.Build(docs, output, version: "1.2.3");
        var index = File.ReadAllText(Path.Combine(output, "index.html"));

        Assert.Empty(result.Errors);
        Assert.Contains("Version=&quot;1.2.3&quot;", index, StringComparison.Ordinal);
        Assert.DoesNotContain("{{version}}", index, StringComparison.Ordinal);
        Assert.Contains("<a class=\"version\" href=\"RELEASE_NOTES.html\"", index, StringComparison.Ordinal);
    }

    [Fact]
    public void Build_PageWithTheVersionPlaceholderAndNoVersion_FailsNamingThePage()
    {
        var result = Build(("index.md", "# Home\n\nVersion {{version}}."));

        Assert.Contains(result.Errors, error => error.StartsWith("index.md: uses {{version}}", StringComparison.Ordinal));
    }

    private static SiteBuildResult Build(params (string Path, string Content)[] pages) => BuildWith(Config, pages);

    /// <summary>Builds the one-page site with a published playground and header tabs; returns the playground's page after the build.</summary>
    private static (SiteBuildResult Result, string Playground) BuildWithPlayground(string html)
    {
        using var scope = new TempDirectory();
        var docs = Path.Combine(scope.Path, "docs");
        var output = Path.Combine(scope.Path, "_site");
        Directory.CreateDirectory(docs);
        Directory.CreateDirectory(Path.Combine(output, "playground"));
        File.WriteAllText(Path.Combine(docs, "site.json"), Config.Replace(
            "\"sections\"",
            "\"tabs\": [ { \"title\": \"Start\", \"section\": \"start\" }, { \"title\": \"Playground\", \"url\": \"playground/\" } ],\n  \"sections\"",
            StringComparison.Ordinal));
        File.WriteAllText(Path.Combine(docs, "index.md"), "# Home");
        File.WriteAllText(Path.Combine(output, "playground", "index.html"), html);

        var result = SiteBuilder.Build(docs, output, ["playground"]);
        return (result, File.ReadAllText(Path.Combine(output, "playground", "index.html")));
    }

    private static SiteBuildResult BuildWith(string config, params (string Path, string Content)[] pages)
    {
        using var scope = new TempDirectory();
        var docs = Path.Combine(scope.Path, "docs");
        Directory.CreateDirectory(docs);
        File.WriteAllText(Path.Combine(docs, "site.json"), config);
        foreach (var (path, content) in pages)
        {
            var file = Path.Combine(docs, path);
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllText(file, content);
        }

        return SiteBuilder.Build(docs, Path.Combine(scope.Path, "_site"));
    }
}
