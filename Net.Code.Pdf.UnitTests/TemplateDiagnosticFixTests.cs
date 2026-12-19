using Net.Code.Pdf.Templating;
using Net.Code.Pdf.Templating.Abstractions;
using Net.Code.Pdf.Templating.Assets;
using Net.Code.Pdf.Templating.Diagnostics;

namespace Net.Code.Pdf.UnitTests;

/// <summary>
/// Diagnostic ranges and fixes (openspec/changes/add-diagnostic-fixes, requirements "Diagnostic ranges", "Fixes on
/// diagnostics" and the fix loop of "Fix command").
/// </summary>
public sealed class TemplateDiagnosticFixTests
{
    private const string Declaration = "---\ndata:\n  total: number\n  customer:\n    name: string\n---\n";

    // ---- Ranges ----

    [Fact]
    public void MisspeltPlaceholder_RangeCoversThePath_AndTheSafeFixReplacesTheName()
    {
        var error = ParseFails(Declaration + "{{ total }}\n\nDear {{ customer.nmae }},\n");

        var diagnostic = error.Diagnostic!;
        Assert.Equal(TemplateDiagnosticSeverity.Error, diagnostic.Severity);
        Assert.Equal("TEMPLATE", diagnostic.Code);
        Assert.Equal((9, 9, 9, 22), (diagnostic.Line, diagnostic.Column, diagnostic.EndLine, diagnostic.EndColumn));
        Assert.Equal(error.Line, diagnostic.Line);
        Assert.DoesNotContain("line 9", diagnostic.Message, StringComparison.Ordinal);
        var fix = Assert.Single(diagnostic.Fixes);
        Assert.True(fix.Safe);
        Assert.Equal(new TextEdit(9, 18, 9, 22, "name"), Assert.Single(fix.Edits));
    }

    [Fact]
    public void MisspeltFilter_HasOneSafeFixReplacingTheFilterName()
    {
        var error = ParseFails("Total: {{ total | currncy:EUR }}\n");

        var diagnostic = Assert.Single(error.Diagnostics);
        Assert.Same(diagnostic, error.Diagnostic);
        Assert.Equal((1, 19, 1, 26), (diagnostic.Line, diagnostic.Column, diagnostic.EndLine, diagnostic.EndColumn));
        var fix = Assert.Single(diagnostic.Fixes);
        Assert.True(fix.Safe);
        Assert.Equal("Replace 'currncy' with 'currency'", fix.Title);
        Assert.Equal(new TextEdit(1, 19, 1, 26, "currency"), Assert.Single(fix.Edits));
    }

    [Fact]
    public void ErrorWithoutAName_RangeIsTheLinesText_WithoutFixes()
    {
        var diagnostic = ParseFails("Text\n\n  <div>x</div>\n").Diagnostic!;

        Assert.Equal((3, 3, 3, 15), (diagnostic.Line, diagnostic.Column, diagnostic.EndLine, diagnostic.EndColumn));
        Assert.Empty(diagnostic.Fixes);
    }

    [Fact]
    public void Columns_CountUtf16CodeUnits_WithTabsAndNonBmpText()
    {
        // U+1F600 is two UTF-16 code units; a tab is one.
        var diagnostic = ParseFails("\t\U0001F600 {{ total | currncy }}\n").Diagnostic!;

        Assert.Equal(16, diagnostic.Column);
        Assert.Equal(23, diagnostic.EndColumn);
        Assert.Equal("currency", Fix("\t\U0001F600 {{ total | currncy }}\n").Text[15..23]);
    }

    [Fact]
    public void CrlfSource_KeepsItsLineBreaks_WhenFixed()
    {
        var result = Fix("Intro\r\n\r\n{{ total | currncy }}\r\nEnd\r\n");

        Assert.Equal("Intro\r\n\r\n{{ total | currency }}\r\nEnd\r\n", result.Text);
    }

    [Fact]
    public void SeveralErrors_EachHasItsDiagnostic()
    {
        var error = ParseFails("---\npage:\n  marginTopCm: -1\n  marginBottomCm: -2\n---\nBody\n");

        Assert.True(error.Errors.Count >= 2, string.Join(" | ", error.Errors));
        Assert.Equal(error.Errors.Count, error.Diagnostics.Count);
        Assert.All(error.Diagnostics, diagnostic => Assert.True(diagnostic.Line >= 1));
    }

    [Fact]
    public void RenderErrors_HaveNoDiagnostic()
    {
        var template = DocumentTemplate.Parse("Dear {{ custmer.name }},\n");

        var error = Assert.Throws<DocumentTemplateException>(() => template.Render(new { customer = new { name = "Ada" } }));

        Assert.Null(error.Diagnostic);
        Assert.Empty(error.Diagnostics);
    }

    // ---- Safe fixes: a single did-you-mean; the fixed template renders like the corrected one ----

    [Theory]
    [InlineData("Total: {{ total | currncy:EUR }}\n", "Total: {{ total | currency:EUR }}\n")]
    [InlineData(":::table rowsfrom=lines\n| A |\n|---|\n| {{ a }} |\n:::\n", ":::table rowsFrom=lines\n| A |\n|---|\n| {{ a }} |\n:::\n")]
    [InlineData(":::tabel\n| A |\n|---|\n| a |\n:::\n", ":::table\n| A |\n|---|\n| a |\n:::\n")]
    [InlineData("---\npage:\n  sise: A4\n---\nBody\n", "---\npage:\n  size: A4\n---\nBody\n")]
    [InlineData("---\nthme:\n  fontSize: 10\n---\nBody\n", "---\ntheme:\n  fontSize: 10\n---\nBody\n")]
    [InlineData("---\nmarkdown:\n  brakes: false\n---\nBody\n", "---\nmarkdown:\n  breaks: false\n---\nBody\n")]
    [InlineData("---\ndata:\n  total: nubmer\n---\n{{ total }}\n", "---\ndata:\n  total: number\n---\n{{ total }}\n")]
    [InlineData("---\ndata:\n  total: number\nchecks:\n  - shown: [totl]\n---\n{{ total }}\n", "---\ndata:\n  total: number\nchecks:\n  - shown: [total]\n---\n{{ total }}\n")]
    [InlineData("---\ndata:\n  total: number\nchecks:\n  - onpage: { field: total, page: 1 }\n---\n{{ total }}\n", "---\ndata:\n  total: number\nchecks:\n  - onPage: { field: total, page: 1 }\n---\n{{ total }}\n")]
    [InlineData("---\ndata:\n  total: number\nchecks:\n  - noEvents: [OVERFLW]\n---\n{{ total }}\n", "---\ndata:\n  total: number\nchecks:\n  - noEvents: [OVERFLOW]\n---\n{{ total }}\n")]
    public void SafeFix_GivesTheCorrectedTemplate_WhichRendersTheSame(string written, string corrected)
    {
        var diagnostic = ParseFails(written).Diagnostic!;
        Assert.True(Assert.Single(diagnostic.Fixes).Safe);

        var result = Fix(written);

        Assert.Equal(corrected, result.Text);
        Assert.False(result.HasErrors);
        Assert.Equal(Render(corrected), Render(result.Text));
    }

    [Fact]
    public void TiedCandidates_GiveOneUnsafeFixEach_AndTheMessageSuggestsNone()
    {
        var diagnostic = ParseFails("---\ndata:\n  cat: string\n  car: string\n---\n{{ cax }}\n").Diagnostic!;

        Assert.DoesNotContain("Did you mean", diagnostic.Message, StringComparison.Ordinal);
        Assert.Equal(["Replace 'cax' with 'cat'", "Replace 'cax' with 'car'"], diagnostic.Fixes.Select(fix => fix.Title));
        Assert.All(diagnostic.Fixes, fix => Assert.False(fix.Safe));
    }

    [Fact]
    public void NothingClose_GivesNoFix()
    {
        Assert.Empty(ParseFails("{{ total | uppercase }}\n").Diagnostic!.Fixes);
    }

    // ---- Warning fixes: all unsafe ----

    [Fact]
    public void SetextHeading_HasTwoUnsafeFixes_AHeadingAndABlankLine()
    {
        const string Template = "Intro\n\nTotal due\n---\n\nAfter\n";
        var warning = Assert.Single(DocumentTemplate.Parse(Template).Warnings);

        Assert.Equal((4, 1, 4, 4), (warning.Line, warning.Column, warning.EndLine, warning.EndColumn));
        Assert.Equal(2, warning.Fixes.Count);
        Assert.All(warning.Fixes, fix => Assert.False(fix.Safe));
        Assert.Equal("Intro\n\n## Total due\n\nAfter\n", ApplyFix(Template, warning.Fixes[0]));
        Assert.Equal("Intro\n\nTotal due\n\n---\n\nAfter\n", ApplyFix(Template, warning.Fixes[1]));
        Assert.Empty(DocumentTemplate.Parse(ApplyFix(Template, warning.Fixes[0])).Warnings);
        Assert.Empty(DocumentTemplate.Parse(ApplyFix(Template, warning.Fixes[1])).Warnings);
    }

    [Fact]
    public void SetextHeading_InAQuote_KeepsTheQuoteMarkers()
    {
        const string Template = "> Line one\n> line two\n> ===\n";
        var warning = Assert.Single(DocumentTemplate.Parse(Template).Warnings);

        Assert.Equal("> # Line one line two\n", ApplyFix(Template, warning.Fixes[0]));
        Assert.Equal("> Line one\n> line two\n>\n> ===\n", ApplyFix(Template, warning.Fixes[1]));
        Assert.Empty(DocumentTemplate.Parse(ApplyFix(Template, warning.Fixes[1])).Warnings);
    }

    [Fact]
    public void IndentedCode_HasTwoUnsafeFixes_UnindentAndFence()
    {
        const string Template = "Intro\n\n    Indented text\n    more\n\nAfter\n";
        var warning = Assert.Single(DocumentTemplate.Parse(Template).Warnings);

        Assert.Equal("INDENTED_CODE", warning.Code);
        Assert.Equal((3, 5, 4, 9), (warning.Line, warning.Column, warning.EndLine, warning.EndColumn));
        Assert.All(warning.Fixes, fix => Assert.False(fix.Safe));
        Assert.Equal("Intro\n\nIndented text\nmore\n\nAfter\n", ApplyFix(Template, warning.Fixes[0]));
        var fenced = ApplyFix(Template, warning.Fixes[1]);
        Assert.Equal("Intro\n\n```\nIndented text\nmore\n```\n\nAfter\n", fenced);
        Assert.Empty(DocumentTemplate.Parse(fenced).Warnings);
        Assert.Equal(PdfText(Template), PdfText(fenced));
    }

    [Fact]
    public void IndentedCode_WithATab_RemovesTheTab()
    {
        const string Template = "Intro\n\n\tcode\n";
        var warning = Assert.Single(DocumentTemplate.Parse(Template).Warnings);

        Assert.Equal("Intro\n\ncode\n", ApplyFix(Template, warning.Fixes[0]));
    }

    [Fact]
    public void OrderedListStart_IsFixedByEscapingTheNumber()
    {
        const string Template = "2026. A good year\n";
        var warning = Assert.Single(DocumentTemplate.Parse(Template).Warnings);

        Assert.Equal((1, 1, 1, 6), (warning.Line, warning.Column, warning.EndLine, warning.EndColumn));
        Assert.Equal("2026\\. A good year\n", ApplyFix(Template, Assert.Single(warning.Fixes)));
    }

    [Fact]
    public void UndefinedReference_IsFixedByEscapingTheBracket_OnItsOwnLine()
    {
        const string Template = "First line\nsee [note] here\n";
        var warning = Assert.Single(DocumentTemplate.Parse(Template).Warnings);

        Assert.Equal((2, 5, 2, 11), (warning.Line, warning.Column, warning.EndLine, warning.EndColumn));
        var fixedText = ApplyFix(Template, Assert.Single(warning.Fixes));
        Assert.Equal("First line\nsee \\[note] here\n", fixedText);
        Assert.Empty(DocumentTemplate.Parse(fixedText).Warnings);
    }

    [Fact]
    public void CollapsedBlankLines_IsFixedByRemovingTheExtraLines()
    {
        const string Template = "---\nmarkdown:\n  blankLines: collapse\n---\nA\n\n\n\nB\n";
        var warning = Assert.Single(DocumentTemplate.Parse(Template).Warnings);

        Assert.Equal((7, 1, 8, 1), (warning.Line, warning.Column, warning.EndLine, warning.EndColumn));
        Assert.Equal("---\nmarkdown:\n  blankLines: collapse\n---\nA\n\nB\n", ApplyFix(Template, Assert.Single(warning.Fixes)));
    }

    // ---- The fix loop ----

    [Fact]
    public void Fixer_FixesTwoTyposInTwoRounds()
    {
        const string Template = ":::table rowsfrom=lines\n| A |\n|---|\n| {{ a | currncy:EUR }} |\n:::\n";

        var result = Fix(Template);

        Assert.Equal(":::table rowsFrom=lines\n| A |\n|---|\n| {{ a | currency:EUR }} |\n:::\n", result.Text);
        Assert.Equal([1, 2], result.Applied.Select(applied => applied.Round));
        Assert.Empty(result.Diagnostics.Select(diagnostic => diagnostic.Message));
    }

    [Fact]
    public void Fixer_WithoutUnsafe_LeavesWarnings_WithUnsafe_AppliesTheFirstFix()
    {
        const string Template = "Total due\n---\n";

        Assert.False(Fix(Template).Changed);
        var result = Fix(Template, includeUnsafe: true);
        Assert.Equal("## Total due\n", result.Text);
        Assert.Empty(result.Diagnostics);
    }

    [Fact]
    public void Fixer_LeavesOverlappingEditsToTheNextRound()
    {
        var calls = 0;
        IReadOnlyList<TemplateDiagnostic> Diagnose(string text)
        {
            calls++;
            return text.Contains("ab", StringComparison.Ordinal)
                ?
                [
                    Error(new TemplateFix("one", [new TextEdit(1, 1, 1, 3, "x")], Safe: true)),
                    Error(new TemplateFix("two", [new TextEdit(1, 2, 1, 3, "y")], Safe: true)),
                ]
                : [];
        }

        var result = TemplateFixer.Apply("abc\n", includeUnsafe: false, Diagnose);

        Assert.Equal("xc\n", result.Text);
        Assert.Equal(["one"], result.Applied.Select(applied => applied.Fix.Title));
        Assert.Equal(2, calls);
    }

    [Fact]
    public void Fixer_StopsAfterTenRounds()
    {
        var result = TemplateFixer.Apply("a", includeUnsafe: false, _ => [Error(new TemplateFix("grow", [new TextEdit(1, 1, 1, 1, "a")], Safe: true))]);

        Assert.Equal(TemplateFixer.MaxRounds, result.Applied.Count);
        Assert.Equal(new string('a', TemplateFixer.MaxRounds + 1), result.Text);
    }

    // ---- The public records stay compatible ----

    [Fact]
    public void TemplateWarning_PositionalConstructor_DefaultsTheRange()
    {
        var warning = new TemplateWarning("SETEXT_HEADING", 4, "Message.");

        Assert.Equal((1, 4, 1), (warning.Column, warning.EndLine, warning.EndColumn));
        Assert.Empty(warning.Fixes);
        Assert.Equal("line 4: SETEXT_HEADING Message.", warning.ToString());
    }

    private static TemplateDiagnostic Error(TemplateFix fix) =>
        new(TemplateDiagnosticSeverity.Error, "TEMPLATE", 1, "x") { Fixes = [fix] };

    private static DocumentTemplateException ParseFails(string template) =>
        Assert.Throws<DocumentTemplateException>(() => DocumentTemplate.Parse(template, new TemplateOptions { Name = "t.md" }));

    private static FixResult Fix(string template, bool includeUnsafe = false) =>
        TemplateFixer.Apply(template, includeUnsafe, text => TemplateFixer.Diagnose(text, "t.md", InMemoryAssetProvider.Empty));

    private static string ApplyFix(string template, TemplateFix fix)
    {
        var applied = false;
        return TemplateFixer.Apply(
            template,
            includeUnsafe: true,
            text =>
            {
                if (applied)
                {
                    return [];
                }

                applied = true;
                return [Error(fix)];
            }).Text;
    }

    private static byte[] Render(string template)
    {
        var parsed = DocumentTemplate.Parse(template, new TemplateOptions { Name = "t.md" });
        return parsed.Render(new { total = 12.5, a = 1, lines = new[] { new { a = 1 } }, customer = new { name = "Ada" } });
    }

    private static string PdfText(string template)
    {
        using var pdf = UglyToad.PdfPig.PdfDocument.Open(Render(template));
        return string.Concat(pdf.GetPages().Select(page => page.Text));
    }
}
