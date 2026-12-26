using System.Reflection;
using Net.Code.Pdf.Templating;
using TUnit.Assertions.Enums;

namespace Net.Code.Pdf.UnitTests;

/// <summary>One name per setting, with the old ones named and fixed (openspec settle-names-and-api).</summary>
public sealed class SettledNamesTests
{
    private const double Cm = 72d / 2.54d;

    private const string Rule = "data:image/svg+xml,%3Csvg xmlns='http://www.w3.org/2000/svg' width='100pt' height='6pt'/%3E";

    private static DocumentTemplateException Fails(string template) =>
        Assert.ThrowsExactly<DocumentTemplateException>(() => DocumentTemplate.Parse(template));

    private static async Task<LayoutReport> Layout(string template) =>
        await DocumentTemplate.Parse(template).LayoutAsync(new { }, cancellationToken: TestContext.Current!.Execution.CancellationToken);

    // --- Page ----------------------------------------------------------------------------------------------------

    [Test]
    [Arguments("[1, 2, 3, 4]", 1, 4)]
    [Arguments("2.5", 2.5, 2.5)]
    public async Task Margins_AreInCssOrder_OrOneNumber(string margins, double top, double left)
    {
        var box = (await Layout($"---\npage:\n  margins: {margins}\n---\nText\n")).Pages[0].Blocks[0].Box;

        await Assert.That(box.Y).IsEqualTo(top * Cm).Within(0.01);
        await Assert.That(box.X).IsEqualTo(left * Cm).Within(0.01);
    }

    [Test]
    [Arguments("[1, 2, 3]", "page.margins takes one number or [top, right, bottom, left], not 3 values.")]
    [Arguments("[1, 2, 3, x]", "page.margins: 'x' is not a number.")]
    [Arguments("wide", "page.margins takes a number, not 'wide'.")]
    public async Task Margins_NameTheirFormWhenWrong(string margins, string message)
    {
        await Assert.That(Fails($"---\npage:\n  margins: {margins}\n---\nText\n").Message).EndsWith(message);
    }

    [Test]
    [Arguments("---\npage:\n  widthCm: 15\n  heightCm: 20\n---\nText\n", "page.widthCm is now page.width.", "---\npage:\n  width: 15\n  height: 20\n---\nText\n")]
    [Arguments("---\npage:\n  marginLeftCm: 2\n---\nText\n", "page.marginLeftCm is now page.marginLeft.", "---\npage:\n  marginLeft: 2\n---\nText\n")]
    [Arguments("---\npage:\n  marginsCm: [1, 2.5, 3 , 4]\n---\nText\n", "[top, right, bottom, left]", "---\npage:\n  margins: [1, 4, 3, 2.5]\n---\nText\n")]
    [Arguments("Text\n\n:::spacer spacingCm=1\n:::\n", ":::spacer attribute 'spacingCm' is now 'height'.", "Text\n\n:::spacer height=1\n:::\n")]
    [Arguments(":::paragraph leftCm=1 topCm=2 widthCm=3\nText\n:::\n", "attribute 'leftCm' is now 'left'", ":::paragraph left=1 top=2 width=3\nText\n:::\n")]
    public async Task AnOldName_NamesTheNewOne_AndIsFixed(string template, string message, string expected)
    {
        var error = Fails(template);

        await Assert.That(error.Message).Contains(message).And.StartsWith("Markdown template parsing failed at");
        await Assert.That(error.Diagnostic!.Fixes).HasSingleItem(fix => fix.Safe);
        await Assert.That(Fixed(template)).IsEqualTo(expected);
        DocumentTemplate.Parse(expected);
    }

    [Test]
    public async Task OldMarginsThatAreNotAList_HaveNoFix()
    {
        await Assert.That(Fails("---\npage:\n  marginsCm: 2\n---\nText\n").Diagnostic!.Fixes).IsEmpty();
    }

    [Test]
    public async Task TheFixer_RenamesEveryOldName()
    {
        var old = string.Concat(Enumerable.Repeat("Text\n\n:::spacer spacingCm=1\n:::\n\n", 40));

        var result = Templating.Diagnostics.TemplateFixer.Apply(old, includeUnsafe: false, text => Templating.Diagnostics.TemplateFixer.Diagnose(text, "t.md", new InMemoryAssetProvider(new Dictionary<string, byte[]>())));

        await Assert.That(result.HasErrors).IsFalse();
        await Assert.That(result.Text).IsEqualTo(old.Replace("spacingCm", "height", StringComparison.Ordinal));
    }

    // The safe fixes, one parse after the other, as 'template fix' applies them.
    private static string Fixed(string template)
    {
        for (var round = 0; round < 10; round++)
        {
            try
            {
                DocumentTemplate.Parse(template);
                return template;
            }
            catch (DocumentTemplateException error)
            {
                var edit = error.Diagnostic!.Fixes.Single().Edits.Single();
                var lines = template.Split('\n');
                lines[edit.Line - 1] = lines[edit.Line - 1][..(edit.Column - 1)] + edit.NewText + lines[edit.Line - 1][(edit.EndColumn - 1)..];
                template = string.Join('\n', lines);
            }
        }

        return template;
    }

    [Test]
    [Arguments("---\ntitle: Report\n---\nText\n", "Did you mean 'documentTitle'?")]
    [Arguments("---\nlanguage: nl\n---\nText\n", "Did you mean 'culture'?")]
    [Arguments("---\ntheme:\n  font: Times\n---\nText\n", "theme takes fontName, codeFontName")]
    [Arguments("---\ntheme:\n  font: Times\n---\nText\n", "Did you mean 'fontName'?")]
    [Arguments("---\ntheme:\n  footnotes: true\n---\nText\n", "Did you mean 'page.footnotes'?")]
    [Arguments(":::image src=\"a.png\"\n:::\n", "Did you mean 'path'?")]
    [Arguments(":::toc depth=2\n:::\n\n# A\n", "Did you mean 'levels'?")]
    public async Task AGuessedName_NamesTheRightOne(string template, string message)
    {
        await Assert.That(Fails(template).Message).Contains(message);
    }

    // --- Text properties on :::paragraph -------------------------------------------------------------------------

    [Test]
    public async Task AParagraphDirective_TakesTheTextProperties()
    {
        const string Fixed = "---\nstyles:\n  paragraph: { spaceAfter: 0 }\n---\nOne\n\n";
        var plain = await Layout(Fixed + "Two\n\nThree\n");
        var styled = await Layout(Fixed + ":::paragraph spaceBefore=1 spaceAfter=0.5 lineHeight=2 fontSize=20 bold=true\nTwo\n:::\n\nThree\n");
        double Y(LayoutReport report, int block) => report.Pages[0].Blocks[block].Box.Y;

        var run = styled.Pages[0].Blocks[1].Runs[0];
        await Assert.That((run.FontSize, run.Bold)).IsEqualTo((20d, true));
        await Assert.That(run.Box.Height).IsEqualTo(40).Within(0.01);
        await Assert.That(Y(styled, 1)).IsEqualTo(Y(plain, 1) + Cm).Within(0.01);
        await Assert.That(Y(styled, 2)).IsEqualTo(Y(styled, 1) + 40 + (0.5 * Cm)).Within(0.01);
    }

    [Test]
    public async Task AParagraphDirective_HasItsColorAndFont()
    {
        var cancellationToken = TestContext.Current!.Execution.CancellationToken;
        var svg = (await DocumentTemplate.Parse("One\n\n:::paragraph color=#B3264A fontName=\"Times\"\nTwo\n:::\n").RenderSvgPagesAsync(new { }, cancellationToken: cancellationToken))[0];
        var pdf = DocumentTemplate.Parse("One\n\n:::paragraph fontName=\"Times\"\nTwo\n:::\n").Render(new { });

        await Assert.That(svg).Contains("#B3264A", StringComparison.OrdinalIgnoreCase);
        await Assert.That(System.Text.Encoding.Latin1.GetString(pdf)).Contains("/Times-Roman").And.Contains("/Helvetica");
    }

    [Test]
    [Arguments("color=red", "paragraph.color must be in #RRGGBB format")]
    [Arguments("fontName=\"Nope\"", "paragraph.fontName 'Nope' is neither a font family")]
    [Arguments("lineHeight=9", "from 1 to 3")]
    [Arguments("bold=maybe", "'bold'")]
    [Arguments("spaceAfter=-1", "paragraph.spaceAfter can't be negative")]
    [Arguments("left=1 top=1 width=5 spaceBefore=1", "'spaceBefore' is for the flow")]
    public async Task AParagraphDirective_ChecksItsTextProperties(string attributes, string message)
    {
        var error = Fails($"One\n\n:::paragraph {attributes}\nTwo\n:::\n");

        await Assert.That(error.Message).Contains(message);
        await Assert.That(error.Line).IsEqualTo(3);
    }

    [Test]
    public async Task AParagraphDirective_WithAStandardFont_IsNotPdfA()
    {
        var error = Assert.ThrowsExactly<DocumentTemplateException>(() =>
            DocumentTemplate.Parse("---\nconformance: pdfa-2b\n---\n:::paragraph fontName=\"Times\"\nTwo\n:::\n"));

        await Assert.That(error.Message).Contains("paragraph.fontName 'Times' is the standard font Times").And.Contains("at line 4");
    }

    [Test]
    public async Task AParagraphDirective_HyphenatesOnlyWithALanguage()
    {
        var template = DocumentTemplate.Parse(":::paragraph hyphenate=true\nTwo\n:::\n");
        var result = template.Validate([new { }]);

        await Assert.That(result.Errors.Single()).Contains("hyphenate: true hyphenates in the language of 'culture', but no culture is set");
        await Assert.That(template.Validate([new { }], new RenderSettings { Culture = System.Globalization.CultureInfo.GetCultureInfo("nl-BE") }).IsValid).IsTrue();
    }

    // --- Captions ------------------------------------------------------------------------------------------------

    [Test]
    public async Task TheBodyOfAnImage_IsItsCaption()
    {
        var report = await Layout($"---\npage:\n  footnotes: true\n---\n:::image path=\"{Rule}\"\n*Figure 1.* Growth of {{{{ x | default:\"all\" }}}}[^1]\n:::\n\n[^1]: Source\n".Replace("{{ x | default:\"all\" }}", "all", StringComparison.Ordinal));

        var blocks = report.Pages[0].Blocks;
        await Assert.That(blocks.Take(3).Select(block => block.Kind)).IsEquivalentTo([LayoutBlockKind.Image, LayoutBlockKind.Paragraph, LayoutBlockKind.Footnote], CollectionOrdering.Matching);
        await Assert.That(blocks[1].Text).IsEqualTo("Figure 1. Growth of all1");
        await Assert.That(blocks[1].Runs[0].Italic).IsTrue();
        await Assert.That(blocks[1].Runs[0].FontSize).IsLessThan(10);
    }

    [Test]
    public async Task ACaption_BindsData_AndLeavesNothingWhenEmpty()
    {
        var template = DocumentTemplate.Parse($":::image path=\"{Rule}\"\n{{{{ caption }}}}\n:::\n");
        var cancellationToken = TestContext.Current!.Execution.CancellationToken;

        await Assert.That((await template.LayoutAsync(new { caption = "Shown" }, cancellationToken: cancellationToken)).Pages[0].Blocks[1].Text).IsEqualTo("Shown");
        await Assert.That((await template.LayoutAsync(new { caption = "" }, cancellationToken: cancellationToken)).Pages[0].Blocks).DoesNotContain(block => block.Kind == LayoutBlockKind.Paragraph);
    }

    [Test]
    public async Task APositionedImage_TakesNoCaption()
    {
        await Assert.That(Fails($":::image path=\"{Rule}\" left=1 top=1 width=2\nCaption\n:::\n").Message).Contains("only in the flow");
    }

    // --- Level 6 -------------------------------------------------------------------------------------------------

    [Test]
    public async Task ALevel6Heading_HasItsStyle_AndIsInTheContents()
    {
        var report = await Layout("---\nstyles:\n  h6: { italic: true }\n---\n:::toc levels=6\n:::\n\n###### Detail\n");
        var heading = report.Pages[0].Blocks.Single(block => block.Kind == LayoutBlockKind.Heading);

        await Assert.That((heading.Runs[0].Bold, heading.Runs[0].Italic, heading.Runs[0].FontSize)).IsEqualTo((true, true, 10d));
        await Assert.That(report.Pages[0].Blocks.Single(block => block.Kind == LayoutBlockKind.TableOfContents).Text).Contains("Detail");
    }

    // --- API -----------------------------------------------------------------------------------------------------

    [Test]
    public async Task Validate_GivesDiagnosticsWithLines()
    {
        var result = DocumentTemplate.Parse("One\n\n{{ missing }}\n").Validate([new { }]);

        await Assert.That(result.IsValid).IsFalse();
        await Assert.That(result.Diagnostics.Select(diagnostic => diagnostic.Message)).IsEquivalentTo(result.Errors, CollectionOrdering.Matching);
        await Assert.That(result.Diagnostics[0].Line).IsEqualTo(3);
        await Assert.That(result.Diagnostics[0].Severity).IsEqualTo(TemplateDiagnosticSeverity.Error);
    }

    [Test]
    public async Task ResultTypes_HaveNoPublicConstructor()
    {
        Type[] made = [typeof(LayoutReport), typeof(LayoutReportPage), typeof(LayoutReportBlock), typeof(LayoutTextRun), typeof(SourceSegment), typeof(LayoutBox),
            typeof(LayoutEvent), typeof(RenderedDocument), typeof(CheckReport), typeof(CheckResult), typeof(CheckFailure), typeof(TemplateDiagnostic),
            typeof(TemplateWarning), typeof(TemplateFix), typeof(TextEdit), typeof(ValidationResult)];

        await Assert.That(made.Where(type => type.GetConstructors(BindingFlags.Public | BindingFlags.Instance).Length != 0)).IsEmpty();
    }
}
