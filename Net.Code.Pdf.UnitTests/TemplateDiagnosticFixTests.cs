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

    [Test]
    public async Task MisspeltPlaceholder_RangeCoversThePath_AndTheSafeFixReplacesTheName()
    {
        var error = ParseFails(Declaration + "{{ total }}\n\nDear {{ customer.nmae }},\n");

        var diagnostic = error.Diagnostic!;
        await Assert.That(diagnostic.Severity).IsEqualTo(TemplateDiagnosticSeverity.Error);
        await Assert.That(diagnostic.Code).IsEqualTo("TEMPLATE");
        await Assert.That((diagnostic.Line, diagnostic.Column, diagnostic.EndLine, diagnostic.EndColumn)).IsEqualTo((9, 9, 9, 22));
        await Assert.That(diagnostic.Line).IsEqualTo(error.Line);
        await Assert.That(diagnostic.Message).DoesNotContain("line 9", StringComparison.Ordinal);
        var fix = await Assert.That(diagnostic.Fixes).HasSingleItem();
        await Assert.That(fix.Safe).IsTrue();
        await Assert.That(await Assert.That(fix.Edits).HasSingleItem()).IsEqualTo(new TextEdit(9, 18, 9, 22, "name"));
    }

    [Test]
    public async Task MisspeltFilter_HasOneSafeFixReplacingTheFilterName()
    {
        var error = ParseFails("Total: {{ total | currncy:EUR }}\n");

        var diagnostic = await Assert.That(error.Diagnostics).HasSingleItem();
        await Assert.That(error.Diagnostic).IsSameReferenceAs(diagnostic);
        await Assert.That((diagnostic.Line, diagnostic.Column, diagnostic.EndLine, diagnostic.EndColumn)).IsEqualTo((1, 19, 1, 26));
        var fix = await Assert.That(diagnostic.Fixes).HasSingleItem();
        await Assert.That(fix.Safe).IsTrue();
        await Assert.That(fix.Title).IsEqualTo("Replace 'currncy' with 'currency'");
        await Assert.That(await Assert.That(fix.Edits).HasSingleItem()).IsEqualTo(new TextEdit(1, 19, 1, 26, "currency"));
    }

    [Test]
    public async Task ErrorWithoutAName_RangeIsTheLinesText_WithoutFixes()
    {
        var diagnostic = ParseFails("Text\n\n  <div>x</div>\n").Diagnostic!;

        await Assert.That((diagnostic.Line, diagnostic.Column, diagnostic.EndLine, diagnostic.EndColumn)).IsEqualTo((3, 3, 3, 15));
        await Assert.That(diagnostic.Fixes).IsEmpty();
    }

    [Test]
    public async Task Columns_CountUtf16CodeUnits_WithTabsAndNonBmpText()
    {
        // U+1F600 is two UTF-16 code units; a tab is one.
        var diagnostic = ParseFails("\t\U0001F600 {{ total | currncy }}\n").Diagnostic!;

        await Assert.That(diagnostic.Column).IsEqualTo(16);
        await Assert.That(diagnostic.EndColumn).IsEqualTo(23);
        await Assert.That(Fix("\t\U0001F600 {{ total | currncy }}\n").Text[15..23]).IsEqualTo("currency");
    }

    [Test]
    public async Task CrlfSource_KeepsItsLineBreaks_WhenFixed()
    {
        var result = Fix("Intro\r\n\r\n{{ total | currncy }}\r\nEnd\r\n");

        await Assert.That(result.Text).IsEqualTo("Intro\r\n\r\n{{ total | currency }}\r\nEnd\r\n");
    }

    [Test]
    public async Task SeveralErrors_EachHasItsDiagnostic()
    {
        var error = ParseFails("---\npage:\n  marginTopCm: -1\n  marginBottomCm: -2\n---\nBody\n");

        await Assert.That(error.Errors.Count >= 2).IsTrue().Because(string.Join(" | ", error.Errors));
        await Assert.That(error.Diagnostics.Count).IsEqualTo(error.Errors.Count);
        foreach (var diagnostic in error.Diagnostics)
        {
            await Assert.That(diagnostic.Line >= 1).IsTrue();
        }
    }

    [Test]
    public async Task RenderErrors_HaveNoDiagnostic()
    {
        var template = DocumentTemplate.Parse("Dear {{ custmer.name }},\n");

        var error = Assert.ThrowsExactly<DocumentTemplateException>(() => template.Render(new { customer = new { name = "Ada" } }));

        Assert.Null(error.Diagnostic);
        await Assert.That(error.Diagnostics).IsEmpty();
    }

    // ---- Safe fixes: a single did-you-mean; the fixed template renders like the corrected one ----

    [Test]
    [Arguments("Total: {{ total | currncy:EUR }}\n", "Total: {{ total | currency:EUR }}\n")]
    [Arguments(":::table rowsfrom=lines\n| A |\n|---|\n| {{ a }} |\n:::\n", ":::table rowsFrom=lines\n| A |\n|---|\n| {{ a }} |\n:::\n")]
    [Arguments(":::tabel\n| A |\n|---|\n| a |\n:::\n", ":::table\n| A |\n|---|\n| a |\n:::\n")]
    [Arguments("---\npage:\n  sise: A4\n---\nBody\n", "---\npage:\n  size: A4\n---\nBody\n")]
    [Arguments("---\nthme:\n  fontSize: 10\n---\nBody\n", "---\ntheme:\n  fontSize: 10\n---\nBody\n")]
    [Arguments("---\nmarkdown:\n  brakes: false\n---\nBody\n", "---\nmarkdown:\n  breaks: false\n---\nBody\n")]
    [Arguments("---\ndata:\n  total: nubmer\n---\n{{ total }}\n", "---\ndata:\n  total: number\n---\n{{ total }}\n")]
    [Arguments("---\ndata:\n  total: number\nchecks:\n  - shown: [totl]\n---\n{{ total }}\n", "---\ndata:\n  total: number\nchecks:\n  - shown: [total]\n---\n{{ total }}\n")]
    [Arguments("---\ndata:\n  total: number\nchecks:\n  - onpage: { field: total, page: 1 }\n---\n{{ total }}\n", "---\ndata:\n  total: number\nchecks:\n  - onPage: { field: total, page: 1 }\n---\n{{ total }}\n")]
    [Arguments("---\ndata:\n  total: number\nchecks:\n  - noEvents: [OVERFLW]\n---\n{{ total }}\n", "---\ndata:\n  total: number\nchecks:\n  - noEvents: [OVERFLOW]\n---\n{{ total }}\n")]
    public async Task SafeFix_GivesTheCorrectedTemplate_WhichRendersTheSame(string written, string corrected)
    {
        var diagnostic = ParseFails(written).Diagnostic!;
        await Assert.That((await Assert.That(diagnostic.Fixes).HasSingleItem()).Safe).IsTrue();

        var result = Fix(written);

        await Assert.That(result.Text).IsEqualTo(corrected);
        await Assert.That(result.HasErrors).IsFalse();
        await Assert.That(Render(result.Text)).IsEquivalentTo(Render(corrected), CollectionOrdering.Matching);
    }

    [Test]
    public async Task TiedCandidates_GiveOneUnsafeFixEach_AndTheMessageSuggestsNone()
    {
        var diagnostic = ParseFails("---\ndata:\n  cat: string\n  car: string\n---\n{{ cax }}\n").Diagnostic!;

        await Assert.That(diagnostic.Message).DoesNotContain("Did you mean", StringComparison.Ordinal);
        await Assert.That(diagnostic.Fixes.Select(fix => fix.Title)).IsEquivalentTo(["Replace 'cax' with 'cat'", "Replace 'cax' with 'car'"], CollectionOrdering.Matching);
        foreach (var fix in diagnostic.Fixes)
        {
            await Assert.That(fix.Safe).IsFalse();
        }
    }

    [Test]
    public async Task NothingClose_GivesNoFix()
    {
        await Assert.That(ParseFails("{{ total | uppercase }}\n").Diagnostic!.Fixes).IsEmpty();
    }

    // ---- Warning fixes: all unsafe ----

    [Test]
    public async Task SetextHeading_HasTwoUnsafeFixes_AHeadingAndABlankLine()
    {
        const string Template = "Intro\n\nTotal due\n---\n\nAfter\n";
        var warning = await Assert.That(DocumentTemplate.Parse(Template).Warnings).HasSingleItem();

        await Assert.That((warning.Line, warning.Column, warning.EndLine, warning.EndColumn)).IsEqualTo((4, 1, 4, 4));
        await Assert.That(warning.Fixes.Count).IsEqualTo(2);
        foreach (var fix in warning.Fixes)
        {
            await Assert.That(fix.Safe).IsFalse();
        }
        await Assert.That(ApplyFix(Template, warning.Fixes[0])).IsEqualTo("Intro\n\n## Total due\n\nAfter\n");
        await Assert.That(ApplyFix(Template, warning.Fixes[1])).IsEqualTo("Intro\n\nTotal due\n\n---\n\nAfter\n");
        await Assert.That(DocumentTemplate.Parse(ApplyFix(Template, warning.Fixes[0])).Warnings).IsEmpty();
        await Assert.That(DocumentTemplate.Parse(ApplyFix(Template, warning.Fixes[1])).Warnings).IsEmpty();
    }

    [Test]
    public async Task SetextHeading_InAQuote_KeepsTheQuoteMarkers()
    {
        const string Template = "> Line one\n> line two\n> ===\n";
        var warning = await Assert.That(DocumentTemplate.Parse(Template).Warnings).HasSingleItem();

        await Assert.That(ApplyFix(Template, warning.Fixes[0])).IsEqualTo("> # Line one line two\n");
        await Assert.That(ApplyFix(Template, warning.Fixes[1])).IsEqualTo("> Line one\n> line two\n>\n> ===\n");
        await Assert.That(DocumentTemplate.Parse(ApplyFix(Template, warning.Fixes[1])).Warnings).IsEmpty();
    }

    [Test]
    public async Task IndentedCode_HasTwoUnsafeFixes_UnindentAndFence()
    {
        const string Template = "Intro\n\n    Indented text\n    more\n\nAfter\n";
        var warning = await Assert.That(DocumentTemplate.Parse(Template).Warnings).HasSingleItem();

        await Assert.That(warning.Code).IsEqualTo("INDENTED_CODE");
        await Assert.That((warning.Line, warning.Column, warning.EndLine, warning.EndColumn)).IsEqualTo((3, 5, 4, 9));
        foreach (var fix in warning.Fixes)
        {
            await Assert.That(fix.Safe).IsFalse();
        }
        await Assert.That(ApplyFix(Template, warning.Fixes[0])).IsEqualTo("Intro\n\nIndented text\nmore\n\nAfter\n");
        var fenced = ApplyFix(Template, warning.Fixes[1]);
        await Assert.That(fenced).IsEqualTo("Intro\n\n```\nIndented text\nmore\n```\n\nAfter\n");
        await Assert.That(DocumentTemplate.Parse(fenced).Warnings).IsEmpty();
        await Assert.That(PdfText(fenced)).IsEqualTo(PdfText(Template));
    }

    [Test]
    public async Task IndentedCode_WithATab_RemovesTheTab()
    {
        const string Template = "Intro\n\n\tcode\n";
        var warning = await Assert.That(DocumentTemplate.Parse(Template).Warnings).HasSingleItem();

        await Assert.That(ApplyFix(Template, warning.Fixes[0])).IsEqualTo("Intro\n\ncode\n");
    }

    [Test]
    public async Task OrderedListStart_IsFixedByEscapingTheNumber()
    {
        const string Template = "2026. A good year\n";
        var warning = await Assert.That(DocumentTemplate.Parse(Template).Warnings).HasSingleItem();

        await Assert.That((warning.Line, warning.Column, warning.EndLine, warning.EndColumn)).IsEqualTo((1, 1, 1, 6));
        await Assert.That(ApplyFix(Template, await Assert.That(warning.Fixes).HasSingleItem())).IsEqualTo("2026\\. A good year\n");
    }

    [Test]
    public async Task UndefinedReference_IsFixedByEscapingTheBracket_OnItsOwnLine()
    {
        const string Template = "First line\nsee [note] here\n";
        var warning = await Assert.That(DocumentTemplate.Parse(Template).Warnings).HasSingleItem();

        await Assert.That((warning.Line, warning.Column, warning.EndLine, warning.EndColumn)).IsEqualTo((2, 5, 2, 11));
        var fixedText = ApplyFix(Template, await Assert.That(warning.Fixes).HasSingleItem());
        await Assert.That(fixedText).IsEqualTo("First line\nsee \\[note] here\n");
        await Assert.That(DocumentTemplate.Parse(fixedText).Warnings).IsEmpty();
    }

    [Test]
    public async Task CollapsedBlankLines_IsFixedByRemovingTheExtraLines()
    {
        const string Template = "---\nmarkdown:\n  blankLines: collapse\n---\nA\n\n\n\nB\n";
        var warning = await Assert.That(DocumentTemplate.Parse(Template).Warnings).HasSingleItem();

        await Assert.That((warning.Line, warning.Column, warning.EndLine, warning.EndColumn)).IsEqualTo((7, 1, 8, 1));
        await Assert.That(ApplyFix(Template, await Assert.That(warning.Fixes).HasSingleItem())).IsEqualTo("---\nmarkdown:\n  blankLines: collapse\n---\nA\n\nB\n");
    }

    // ---- The fix loop ----

    [Test]
    public async Task Fixer_FixesTwoTyposInTwoRounds()
    {
        const string Template = ":::table rowsfrom=lines\n| A |\n|---|\n| {{ a | currncy:EUR }} |\n:::\n";

        var result = Fix(Template);

        await Assert.That(result.Text).IsEqualTo(":::table rowsFrom=lines\n| A |\n|---|\n| {{ a | currency:EUR }} |\n:::\n");
        await Assert.That(result.Applied.Select(applied => applied.Round)).IsEquivalentTo([1, 2], CollectionOrdering.Matching);
        await Assert.That(result.Diagnostics.Select(diagnostic => diagnostic.Message)).IsEmpty();
    }

    [Test]
    public async Task Fixer_WithoutUnsafe_LeavesWarnings_WithUnsafe_AppliesTheFirstFix()
    {
        const string Template = "Total due\n---\n";

        await Assert.That(Fix(Template).Changed).IsFalse();
        var result = Fix(Template, includeUnsafe: true);
        await Assert.That(result.Text).IsEqualTo("## Total due\n");
        await Assert.That(result.Diagnostics).IsEmpty();
    }

    [Test]
    public async Task Fixer_LeavesOverlappingEditsToTheNextRound()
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

        await Assert.That(result.Text).IsEqualTo("xc\n");
        await Assert.That(result.Applied.Select(applied => applied.Fix.Title)).IsEquivalentTo(["one"], CollectionOrdering.Matching);
        await Assert.That(calls).IsEqualTo(2);
    }

    [Test]
    public async Task Fixer_StopsAfterTenRounds()
    {
        var result = TemplateFixer.Apply("a", includeUnsafe: false, _ => [Error(new TemplateFix("grow", [new TextEdit(1, 1, 1, 1, "a")], Safe: true))]);

        await Assert.That(result.Applied.Count).IsEqualTo(TemplateFixer.MaxRounds);
        await Assert.That(result.Text).IsEqualTo(new string('a', TemplateFixer.MaxRounds + 1));
    }

    // ---- The public records stay compatible ----

    [Test]
    public async Task TemplateWarning_PositionalConstructor_DefaultsTheRange()
    {
        var warning = new TemplateWarning("SETEXT_HEADING", 4, "Message.");

        await Assert.That((warning.Column, warning.EndLine, warning.EndColumn)).IsEqualTo((1, 4, 1));
        await Assert.That(warning.Fixes).IsEmpty();
        await Assert.That(warning.ToString()).IsEqualTo("line 4: SETEXT_HEADING Message.");
    }

    private static TemplateDiagnostic Error(TemplateFix fix) =>
        new(TemplateDiagnosticSeverity.Error, "TEMPLATE", 1, "x") { Fixes = [fix] };

    private static DocumentTemplateException ParseFails(string template) =>
        Assert.ThrowsExactly<DocumentTemplateException>(() => DocumentTemplate.Parse(template, new TemplateOptions { Name = "t.md" }));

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
