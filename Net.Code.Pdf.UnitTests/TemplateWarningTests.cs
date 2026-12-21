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

    [Test]
    public async Task DashedLineUnderText_WarnsAtTheUnderline_ThatItMakesAHeading()
    {
        var template = DocumentTemplate.Parse("Intro\n\nTotal due\n---\n\nAfter\n");

        var warning = await Assert.That(template.Warnings).HasSingleItem();
        await Assert.That(warning.Code).IsEqualTo("SETEXT_HEADING");
        await Assert.That(warning.Line).IsEqualTo(4);
        await Assert.That(warning.Message).Contains("'Total due'", StringComparison.Ordinal);
        await Assert.That(warning.Message).Contains("heading", StringComparison.Ordinal);
        await Assert.That(warning.Message).Contains("blank line before '---'", StringComparison.Ordinal);
        await Assert.That(warning.Message).Contains("divider", StringComparison.Ordinal);
    }

    [Test]
    public async Task EqualsLineUnderText_WarnsAboutALevelOneHeading()
    {
        var warning = await Assert.That(DocumentTemplate.Parse("Title {{ name }}\n===\n").Warnings).HasSingleItem();

        await Assert.That(warning.Code).IsEqualTo("SETEXT_HEADING");
        await Assert.That(warning.Line).IsEqualTo(2);
        await Assert.That(warning.Message).Contains("'Title {{ name }}'", StringComparison.Ordinal);
        await Assert.That(warning.Message).Contains("level-1 heading", StringComparison.Ordinal);
    }

    [Test]
    public async Task SetextHeading_AfterFrontMatter_UsesTheTemplateLine()
    {
        var template = DocumentTemplate.Parse("---\ndocumentTitle: X\n---\nTotal due\n---\n");

        await Assert.That((await Assert.That(template.Warnings).HasSingleItem()).Line).IsEqualTo(5);
    }

    [Test]
    public async Task AtxHeadingAndThematicBreakAfterABlankLine_DontWarn()
    {
        var template = DocumentTemplate.Parse("## Total due\n\nText\n\n---\n\nMore\n");

        await Assert.That(template.Warnings).IsEmpty();
    }

    // ---- ORDERED_LIST_START ----

    [Test]
    [Arguments("2026. A good year\n", '.')]
    [Arguments("Intro\n\n2026. A good year\n", '.')]
    [Arguments("12) twelve\n", ')')]
    public async Task ASingleItemListNotStartingAtOne_Warns(string body, char delimiter)
    {
        var warning = await Assert.That(DocumentTemplate.Parse(body).Warnings).HasSingleItem();

        await Assert.That(warning.Code).IsEqualTo("ORDERED_LIST_START");
        await Assert.That(warning.Line).IsEqualTo(body.Split('\n').ToList().FindIndex(line => line.Length > 0 && char.IsAsciiDigit(line[0])) + 1);
        await Assert.That(warning.Message).Contains("ordered list numbered from", StringComparison.Ordinal);
        await Assert.That(warning.Message).Contains($"\\{delimiter}'", StringComparison.Ordinal);
    }

    [Test]
    public async Task YearAtTheStartOfABlock_MessageNamesTheEscape()
    {
        var warning = await Assert.That(DocumentTemplate.Parse("2026. A good year\n").Warnings).HasSingleItem();

        await Assert.That(warning.Message).Contains("numbered from 2026", StringComparison.Ordinal);
        await Assert.That(warning.Message).Contains("'2026\\.'", StringComparison.Ordinal);
    }

    [Test]
    [Arguments("1. one\n")]
    [Arguments("3. three\n4. four\n")]
    [Arguments("Intro\n2026. A good year\n")]
    [Arguments("2026\\. A good year\n")]
    public async Task ListsStartingAtOne_SeveralItems_OrNoList_DontWarn(string body)
    {
        await Assert.That(DocumentTemplate.Parse(body).Warnings).IsEmpty();
    }

    // ---- INDENTED_CODE ----

    [Test]
    public async Task IndentedParagraphAfterABlankLine_WarnsThatItIsACodeBlock()
    {
        var warning = await Assert.That(DocumentTemplate.Parse("Intro\n\n    indented text\n").Warnings).HasSingleItem();

        await Assert.That(warning.Code).IsEqualTo("INDENTED_CODE");
        await Assert.That(warning.Line).IsEqualTo(3);
        await Assert.That(warning.Message).Contains("code block", StringComparison.Ordinal);
    }

    [Test]
    public async Task FencedCode_DoesntWarn()
    {
        await Assert.That(DocumentTemplate.Parse("```\ncode\n```\n").Warnings).IsEmpty();
    }

    // ---- Nested blocks ----

    [Test]
    [Arguments("> Total due\n> ---\n", "SETEXT_HEADING", 2)]
    [Arguments("- Total due\n  ---\n", "SETEXT_HEADING", 2)]
    [Arguments(":::if condition=a\nTotal due\n---\n:::\n", "SETEXT_HEADING", 3)]
    [Arguments("> 2026. A good year\n", "ORDERED_LIST_START", 1)]
    [Arguments("- item\n\n  2026. A good year\n", "ORDERED_LIST_START", 3)]
    [Arguments(":::if condition=a\n2026. A good year\n:::\n", "ORDERED_LIST_START", 2)]
    [Arguments(">     code\n", "INDENTED_CODE", 1)]
    [Arguments("- item\n\n      code\n", "INDENTED_CODE", 3)]
    [Arguments(":::if condition=a\nIntro\n\n    code\n:::\n", "INDENTED_CODE", 4)]
    public async Task Warnings_InsideQuotesItemsAndConditions_AreReported(string body, string code, int line)
    {
        var warning = await Assert.That(DocumentTemplate.Parse(body).Warnings).HasSingleItem();

        await Assert.That(warning.Code).IsEqualTo(code);
        await Assert.That(warning.Line).IsEqualTo(line);
    }

    // ---- UNDEFINED_REFERENCE ----

    [Test]
    public async Task BracketedTextWithoutDefinition_WarnsThatItPrintsAsText()
    {
        var warning = await Assert.That(DocumentTemplate.Parse("Intro\n\nSee [note] below.\n").Warnings).HasSingleItem();

        await Assert.That(warning.Code).IsEqualTo("UNDEFINED_REFERENCE");
        await Assert.That(warning.Line).IsEqualTo(3);
        await Assert.That(warning.Message).Contains("'[note]' prints as text", StringComparison.Ordinal);
    }

    [Test]
    [Arguments("See [text][label].\n", "[text][label]")]
    [Arguments("See [text][].\n", "[text][]")]
    [Arguments("See ![logo].\n", "![logo]")]
    public async Task FullCollapsedAndImageReferences_WarnOnce(string body, string text)
    {
        var warning = await Assert.That(DocumentTemplate.Parse(body).Warnings).HasSingleItem();

        await Assert.That(warning.Code).IsEqualTo("UNDEFINED_REFERENCE");
        await Assert.That(warning.Message).Contains($"'{text}'", StringComparison.Ordinal);
    }

    [Test]
    [Arguments("See [note].\n", "\\[note]")]
    [Arguments("See [text][label].\n", "\\[text]\\[label]")]
    [Arguments("See [text][].\n", "\\[text]\\[]")]
    [Arguments("See ![logo].\n", "!\\[logo]")]
    public async Task Reference_SuggestedEscape_PrintsTheTextWithoutAWarning(string body, string escaped)
    {
        var warning = await Assert.That(DocumentTemplate.Parse(body).Warnings).HasSingleItem();

        await Assert.That(warning.Message).Contains($"'{escaped}'", StringComparison.Ordinal);
        await Assert.That(DocumentTemplate.Parse($"See {escaped}.\n").Warnings).IsEmpty();
    }

    [Test]
    public async Task Reference_OnALaterLineOfAParagraph_HasThatLine()
    {
        var warning = await Assert.That(DocumentTemplate.Parse("First line\nsecond [note]\n").Warnings).HasSingleItem();

        await Assert.That(warning.Line).IsEqualTo(2);
    }

    [Test]
    [Arguments("See [note].\n\n[note]: https://example.com\n")]
    [Arguments("See [the site](https://example.com).\n")]
    [Arguments("Item [{{ number }}] of the list.\n")]
    [Arguments("Range [ ] and \\[note\\] and `[code]`.\n")]
    public async Task DefinedLinksPlaceholdersEscapesAndCode_DontWarn(string body)
    {
        await Assert.That(DocumentTemplate.Parse(body).Warnings).IsEmpty();
    }

    [Test]
    public async Task Reference_InATableCell_Warns()
    {
        var warning = await Assert.That(DocumentTemplate.Parse("| A | B |\n|---|---|\n| [x] | y |\n").Warnings).HasSingleItem();

        await Assert.That((warning.Code, warning.Line)).IsEqualTo(("UNDEFINED_REFERENCE", 3));
    }

    // ---- COLLAPSED_BLANK_LINES ----

    [Test]
    public async Task SeveralBlankLines_WithCollapse_WarnAtTheFirstExtraLine()
    {
        var template = DocumentTemplate.Parse("---\nmarkdown:\n  blankLines: collapse\n---\nOne\n\n\n\nTwo\n");

        var warning = await Assert.That(template.Warnings).HasSingleItem();
        await Assert.That(warning.Code).IsEqualTo("COLLAPSED_BLANK_LINES");
        await Assert.That(warning.Line).IsEqualTo(7);
        await Assert.That(warning.Message).Contains("3 blank lines", StringComparison.Ordinal);
    }

    [Test]
    public async Task BlankLinesBetweenListItems_WithCollapse_Warn()
    {
        var template = DocumentTemplate.Parse("---\nmarkdown:\n  blankLines: collapse\n---\n- one\n\n\n- two\n");

        await Assert.That((await Assert.That(template.Warnings).HasSingleItem()).Code).IsEqualTo("COLLAPSED_BLANK_LINES");
    }

    [Test]
    [Arguments("---\nmarkdown:\n  blankLines: collapse\n---\nOne\n\nTwo\n")]
    [Arguments("One\n\n\n\nTwo\n")]
    public async Task OneBlankLine_OrBlankLinesWithSpace_DontWarn(string markdown)
    {
        await Assert.That(DocumentTemplate.Parse(markdown).Warnings).IsEmpty();
    }

    // ---- The repository's own templates ----

    public static IEnumerable<string> ExampleTemplates()
    {
        var data = new List<string>();
        foreach (var path in Directory.EnumerateFiles(TemplateRenderingIntegrationTests.ExamplePath(), "*.md", SearchOption.AllDirectories)
                     .Where(path => Path.GetFileName(Path.GetDirectoryName(path)) == "templates")
                     .Order(StringComparer.Ordinal))
        {
            data.Add(Path.GetRelativePath(TemplateRenderingIntegrationTests.ExamplePath(), path).Replace('\\', '/'));
        }

        return data;
    }

    [Test]
    [MethodDataSource(nameof(ExampleTemplates))]
    public async Task EveryExampleTemplate_HasNoWarnings(string template)
    {
        var path = TemplateRenderingIntegrationTests.ExamplePath([.. template.Split('/')]);
        var parsed = DocumentTemplate.Load(
            path,
            new TemplateOptions
            {
                Assets = new DirectoryAssetProvider(TemplateRenderingIntegrationTests.ExamplePath(), Path.GetDirectoryName(path)!)
            });

        await Assert.That(parsed.Warnings.Count == 0).IsTrue().Because(string.Join("\n", parsed.Warnings));
    }

    [Test]
    public async Task ExampleTemplates_AreFound()
    {
        await Assert.That(ExampleTemplates().Count() >= 7).IsTrue();
    }

    [Test]
    public async Task EveryPlaygroundSample_HasNoWarnings()
    {
        foreach (var sample in Net.Code.Pdf.Playground.Samples.All)
        {
            var parsed = DocumentTemplate.Parse(
                sample.Template,
                new TemplateOptions { Name = sample.Name, Assets = PlaygroundTestAssets.All });
            await Assert.That(parsed.Warnings.Count == 0).IsTrue().Because($"{sample.Name}: {string.Join("\n", parsed.Warnings)}");
        }
    }

    // ---- The list ----

    [Test]
    public async Task Warnings_AreSortedByLine_AndEmptyWithoutAny()
    {
        var template = DocumentTemplate.Parse("See [note].\n\n2026. Year\n\nTotal\n---\n");

        await Assert.That(template.Warnings.Select(warning => warning.Code)).IsEquivalentTo(["UNDEFINED_REFERENCE", "ORDERED_LIST_START", "SETEXT_HEADING"], CollectionOrdering.Matching);
        await Assert.That(template.Warnings.Select(warning => warning.Line)).IsEquivalentTo([1, 3, 6], CollectionOrdering.Matching);
        await Assert.That(DocumentTemplate.Parse("Plain text.\n").Warnings).IsEmpty();
    }

    [Test]
    public async Task Warnings_CantBeChangedByTheCaller()
    {
        var template = DocumentTemplate.Parse("Total due\n---\n");
        var list = await Assert.That(template.Warnings).IsAssignableTo<IList<TemplateWarning>>();

        Assert.ThrowsExactly<NotSupportedException>(() => list![0] = new TemplateWarning("X", 1, "Changed."));
        await Assert.That(template.Warnings[0].Code).IsEqualTo("SETEXT_HEADING");
    }

    [Test]
    public async Task Warning_ToString_NamesLineAndCode()
    {
        var warning = new TemplateWarning("SETEXT_HEADING", 4, "Message.");

        await Assert.That(warning.ToString()).IsEqualTo("line 4: SETEXT_HEADING Message.");
    }

    [Test]
    public async Task TemplateWithWarnings_RendersAsWithout()
    {
        var withWarning = DocumentTemplate.Parse("Total due\n---\n");
        var heading = DocumentTemplate.Parse("## Total due\n");

        await Assert.That(withWarning.Warnings).IsNotEmpty();
        var pdf = withWarning.Render(new { });
        await Assert.That(pdf).IsEquivalentTo(heading.Render(new { }), CollectionOrdering.Matching);
        using var document = PdfDocument.Open(pdf);
        await Assert.That(document.GetPage(1).Text).Contains("Total due", StringComparison.Ordinal);
    }
}
