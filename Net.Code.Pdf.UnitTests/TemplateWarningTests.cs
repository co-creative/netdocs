using Net.Code.Pdf.Templating;
using Net.Code.Pdf.Templating.Abstractions;
using Net.Code.Pdf.Templating.Assets;
using UglyToad.PdfPig;

namespace Net.Code.Pdf.UnitTests;

/// <summary>
/// Template warnings (openspec/changes/template-diagnostics, requirement "Template warnings"): text that parses but
/// probably doesn't mean what it looks like, with the template line and a stable code; never an error.
/// </summary>
public sealed class TemplateWarningTests
{
    // ---- SETEXT_HEADING ----

    [Fact]
    public void DashedLineUnderText_WarnsAtTheUnderline_ThatItMakesAHeading()
    {
        var template = DocumentTemplate.Parse("Intro\n\nTotal due\n---\n\nAfter\n");

        var warning = Assert.Single(template.Warnings);
        Assert.Equal("SETEXT_HEADING", warning.Code);
        Assert.Equal(4, warning.Line);
        Assert.Contains("'Total due'", warning.Message, StringComparison.Ordinal);
        Assert.Contains("heading", warning.Message, StringComparison.Ordinal);
        Assert.Contains("blank line before '---'", warning.Message, StringComparison.Ordinal);
        Assert.Contains("divider", warning.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void EqualsLineUnderText_WarnsAboutALevelOneHeading()
    {
        var warning = Assert.Single(DocumentTemplate.Parse("Title {{ name }}\n===\n").Warnings);

        Assert.Equal("SETEXT_HEADING", warning.Code);
        Assert.Equal(2, warning.Line);
        Assert.Contains("'Title {{ name }}'", warning.Message, StringComparison.Ordinal);
        Assert.Contains("level-1 heading", warning.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void SetextHeading_AfterFrontMatter_UsesTheTemplateLine()
    {
        var template = DocumentTemplate.Parse("---\ndocumentTitle: X\n---\nTotal due\n---\n");

        Assert.Equal(5, Assert.Single(template.Warnings).Line);
    }

    [Fact]
    public void AtxHeadingAndThematicBreakAfterABlankLine_DontWarn()
    {
        var template = DocumentTemplate.Parse("## Total due\n\nText\n\n---\n\nMore\n");

        Assert.Empty(template.Warnings);
    }

    // ---- ORDERED_LIST_START ----

    [Theory]
    [InlineData("2026. A good year\n", '.')]
    [InlineData("Intro\n\n2026. A good year\n", '.')]
    [InlineData("12) twelve\n", ')')]
    public void ASingleItemListNotStartingAtOne_Warns(string body, char delimiter)
    {
        var warning = Assert.Single(DocumentTemplate.Parse(body).Warnings);

        Assert.Equal("ORDERED_LIST_START", warning.Code);
        Assert.Equal(body.Split('\n').ToList().FindIndex(line => line.Length > 0 && char.IsAsciiDigit(line[0])) + 1, warning.Line);
        Assert.Contains("ordered list numbered from", warning.Message, StringComparison.Ordinal);
        Assert.Contains($"\\{delimiter}'", warning.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void YearAtTheStartOfABlock_MessageNamesTheEscape()
    {
        var warning = Assert.Single(DocumentTemplate.Parse("2026. A good year\n").Warnings);

        Assert.Contains("numbered from 2026", warning.Message, StringComparison.Ordinal);
        Assert.Contains("'2026\\.'", warning.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("1. one\n")]
    [InlineData("3. three\n4. four\n")]
    [InlineData("Intro\n2026. A good year\n")]
    [InlineData("2026\\. A good year\n")]
    public void ListsStartingAtOne_SeveralItems_OrNoList_DontWarn(string body)
    {
        Assert.Empty(DocumentTemplate.Parse(body).Warnings);
    }

    // ---- INDENTED_CODE ----

    [Fact]
    public void IndentedParagraphAfterABlankLine_WarnsThatItIsACodeBlock()
    {
        var warning = Assert.Single(DocumentTemplate.Parse("Intro\n\n    indented text\n").Warnings);

        Assert.Equal("INDENTED_CODE", warning.Code);
        Assert.Equal(3, warning.Line);
        Assert.Contains("code block", warning.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void FencedCode_DoesntWarn()
    {
        Assert.Empty(DocumentTemplate.Parse("```\ncode\n```\n").Warnings);
    }

    // ---- Nested blocks ----

    [Theory]
    [InlineData("> Total due\n> ---\n", "SETEXT_HEADING", 2)]
    [InlineData("- Total due\n  ---\n", "SETEXT_HEADING", 2)]
    [InlineData(":::if condition=a\nTotal due\n---\n:::\n", "SETEXT_HEADING", 3)]
    [InlineData("> 2026. A good year\n", "ORDERED_LIST_START", 1)]
    [InlineData("- item\n\n  2026. A good year\n", "ORDERED_LIST_START", 3)]
    [InlineData(":::if condition=a\n2026. A good year\n:::\n", "ORDERED_LIST_START", 2)]
    [InlineData(">     code\n", "INDENTED_CODE", 1)]
    [InlineData("- item\n\n      code\n", "INDENTED_CODE", 3)]
    [InlineData(":::if condition=a\nIntro\n\n    code\n:::\n", "INDENTED_CODE", 4)]
    public void Warnings_InsideQuotesItemsAndConditions_AreReported(string body, string code, int line)
    {
        var warning = Assert.Single(DocumentTemplate.Parse(body).Warnings);

        Assert.Equal(code, warning.Code);
        Assert.Equal(line, warning.Line);
    }

    // ---- UNDEFINED_REFERENCE ----

    [Fact]
    public void BracketedTextWithoutDefinition_WarnsThatItPrintsAsText()
    {
        var warning = Assert.Single(DocumentTemplate.Parse("Intro\n\nSee [note] below.\n").Warnings);

        Assert.Equal("UNDEFINED_REFERENCE", warning.Code);
        Assert.Equal(3, warning.Line);
        Assert.Contains("'[note]' prints as text", warning.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("See [text][label].\n", "[text][label]")]
    [InlineData("See [text][].\n", "[text][]")]
    [InlineData("See ![logo].\n", "![logo]")]
    public void FullCollapsedAndImageReferences_WarnOnce(string body, string text)
    {
        var warning = Assert.Single(DocumentTemplate.Parse(body).Warnings);

        Assert.Equal("UNDEFINED_REFERENCE", warning.Code);
        Assert.Contains($"'{text}'", warning.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("See [note].\n", "\\[note]")]
    [InlineData("See [text][label].\n", "\\[text]\\[label]")]
    [InlineData("See [text][].\n", "\\[text]\\[]")]
    [InlineData("See ![logo].\n", "!\\[logo]")]
    public void Reference_SuggestedEscape_PrintsTheTextWithoutAWarning(string body, string escaped)
    {
        var warning = Assert.Single(DocumentTemplate.Parse(body).Warnings);

        Assert.Contains($"'{escaped}'", warning.Message, StringComparison.Ordinal);
        Assert.Empty(DocumentTemplate.Parse($"See {escaped}.\n").Warnings);
    }

    [Fact]
    public void Reference_OnALaterLineOfAParagraph_HasThatLine()
    {
        var warning = Assert.Single(DocumentTemplate.Parse("First line\nsecond [note]\n").Warnings);

        Assert.Equal(2, warning.Line);
    }

    [Theory]
    [InlineData("See [note].\n\n[note]: https://example.com\n")]
    [InlineData("See [the site](https://example.com).\n")]
    [InlineData("Item [{{ number }}] of the list.\n")]
    [InlineData("Range [ ] and \\[note\\] and `[code]`.\n")]
    public void DefinedLinksPlaceholdersEscapesAndCode_DontWarn(string body)
    {
        Assert.Empty(DocumentTemplate.Parse(body).Warnings);
    }

    [Fact]
    public void Reference_InATableCell_Warns()
    {
        var warning = Assert.Single(DocumentTemplate.Parse("| A | B |\n|---|---|\n| [x] | y |\n").Warnings);

        Assert.Equal(("UNDEFINED_REFERENCE", 3), (warning.Code, warning.Line));
    }

    // ---- COLLAPSED_BLANK_LINES ----

    [Fact]
    public void SeveralBlankLines_WithCollapse_WarnAtTheFirstExtraLine()
    {
        var template = DocumentTemplate.Parse("---\nmarkdown:\n  blankLines: collapse\n---\nOne\n\n\n\nTwo\n");

        var warning = Assert.Single(template.Warnings);
        Assert.Equal("COLLAPSED_BLANK_LINES", warning.Code);
        Assert.Equal(7, warning.Line);
        Assert.Contains("3 blank lines", warning.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void BlankLinesBetweenListItems_WithCollapse_Warn()
    {
        var template = DocumentTemplate.Parse("---\nmarkdown:\n  blankLines: collapse\n---\n- one\n\n\n- two\n");

        Assert.Equal("COLLAPSED_BLANK_LINES", Assert.Single(template.Warnings).Code);
    }

    [Theory]
    [InlineData("---\nmarkdown:\n  blankLines: collapse\n---\nOne\n\nTwo\n")]
    [InlineData("One\n\n\n\nTwo\n")]
    public void OneBlankLine_OrBlankLinesWithSpace_DontWarn(string markdown)
    {
        Assert.Empty(DocumentTemplate.Parse(markdown).Warnings);
    }

    // ---- The repository's own templates ----

    public static TheoryData<string> ExampleTemplates()
    {
        var data = new TheoryData<string>();
        foreach (var path in Directory.EnumerateFiles(TemplateRenderingIntegrationTests.ExamplePath(), "*.md", SearchOption.AllDirectories)
                     .Where(path => Path.GetFileName(Path.GetDirectoryName(path)) == "templates")
                     .Order(StringComparer.Ordinal))
        {
            data.Add(Path.GetRelativePath(TemplateRenderingIntegrationTests.ExamplePath(), path).Replace('\\', '/'));
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(ExampleTemplates))]
    public void EveryExampleTemplate_HasNoWarnings(string template)
    {
        var path = TemplateRenderingIntegrationTests.ExamplePath([.. template.Split('/')]);
        var parsed = DocumentTemplate.Load(
            path,
            new TemplateOptions
            {
                Assets = new DirectoryAssetProvider(TemplateRenderingIntegrationTests.ExamplePath(), Path.GetDirectoryName(path)!)
            });

        Assert.True(parsed.Warnings.Count == 0, string.Join("\n", parsed.Warnings));
    }

    [Fact]
    public void ExampleTemplates_AreFound()
    {
        Assert.True(ExampleTemplates().Count >= 7);
    }

    [Fact]
    public void EveryPlaygroundSample_HasNoWarnings()
    {
        Assert.All(Net.Code.Pdf.Playground.Samples.All, sample =>
        {
            var parsed = DocumentTemplate.Parse(
                sample.Template,
                new TemplateOptions { Name = sample.Name, Assets = new Net.Code.Pdf.Playground.FileNameAssetProvider(Net.Code.Pdf.Playground.Samples.Assets) });
            Assert.True(parsed.Warnings.Count == 0, $"{sample.Name}: {string.Join("\n", parsed.Warnings)}");
        });
    }

    // ---- The list ----

    [Fact]
    public void Warnings_AreSortedByLine_AndEmptyWithoutAny()
    {
        var template = DocumentTemplate.Parse("See [note].\n\n2026. Year\n\nTotal\n---\n");

        Assert.Equal(["UNDEFINED_REFERENCE", "ORDERED_LIST_START", "SETEXT_HEADING"], template.Warnings.Select(warning => warning.Code));
        Assert.Equal([1, 3, 6], template.Warnings.Select(warning => warning.Line));
        Assert.Empty(DocumentTemplate.Parse("Plain text.\n").Warnings);
    }

    [Fact]
    public void Warnings_CantBeChangedByTheCaller()
    {
        var template = DocumentTemplate.Parse("Total due\n---\n");
        var list = Assert.IsAssignableFrom<IList<TemplateWarning>>(template.Warnings);

        Assert.Throws<NotSupportedException>(() => list[0] = new TemplateWarning("X", 1, "Changed."));
        Assert.Equal("SETEXT_HEADING", template.Warnings[0].Code);
    }

    [Fact]
    public void Warning_ToString_NamesLineAndCode()
    {
        var warning = new TemplateWarning("SETEXT_HEADING", 4, "Message.");

        Assert.Equal("line 4: SETEXT_HEADING Message.", warning.ToString());
    }

    [Fact]
    public void TemplateWithWarnings_RendersAsWithout()
    {
        var withWarning = DocumentTemplate.Parse("Total due\n---\n");
        var heading = DocumentTemplate.Parse("## Total due\n");

        Assert.NotEmpty(withWarning.Warnings);
        var pdf = withWarning.Render(new { });
        Assert.Equal(heading.Render(new { }), pdf);
        using var document = PdfDocument.Open(pdf);
        Assert.Contains("Total due", document.GetPage(1).Text, StringComparison.Ordinal);
    }
}
