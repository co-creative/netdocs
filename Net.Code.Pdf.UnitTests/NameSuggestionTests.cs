using System.Text.Json;
using Net.Code.Pdf.Templating;
using Net.Code.Pdf.Templating.Services;

namespace Net.Code.Pdf.UnitTests;

/// <summary>
/// Suggestions in errors (openspec/changes/template-diagnostics, requirement "Suggestions in errors"): an unknown
/// name gets the known name it probably meant, when one is close.
/// </summary>
public sealed class NameSuggestionTests
{
    // ---- The helper ----

    [Test]
    [Arguments("rowsfrom", "rowsFrom")]
    [Arguments("ROWSFROM", "rowsFrom")]
    [Arguments("currncy", "currency")]
    [Arguments("custmer", "customer")]
    [Arguments("tabel", "table")]
    [Arguments("nubmer", "number")]
    [Arguments("dat", "date")]
    public async Task Find_ReturnsTheCandidate_SameLettersOrAtMostTwoEditsAway(string name, string expected)
    {
        await Assert.That(NameSuggestion.Find(name, ["rowsFrom", "currency", "customer", "table", "number", "date", "default"])).IsEqualTo(expected);
    }

    [Test]
    [Arguments("banner")]
    [Arguments("rowsFrom")]
    [Arguments("x")]
    [Arguments("")]
    [Arguments("completelydifferent")]
    public void Find_ReturnsNull_WhenNothingIsCloseOrTheNameIsKnown(string name)
    {
        Assert.Null(NameSuggestion.Find(name, ["rowsFrom", "table", "id", "paragraph", "image", "spacer", "pageBreak", "if"]));
    }

    [Test]
    public void Find_ReturnsNull_OnATie()
    {
        Assert.Null(NameSuggestion.Find("cat", ["bat", "hat"]));
    }

    [Test]
    public async Task Find_PrefersSameLetters_OverACloserEdit()
    {
        await Assert.That(NameSuggestion.Find("name", ["Name", "names"])).IsEqualTo("Name");
    }

    [Test]
    [Arguments("abc", "abc", 0)]
    [Arguments("abc", "acb", 1)]
    [Arguments("abc", "ab", 1)]
    [Arguments("abc", "xbc", 1)]
    [Arguments("kitten", "sitting", 3)]
    [Arguments("", "abc", 3)]
    public async Task Distance_CountsInsertionsDeletionsSubstitutionsAndTranspositions(string a, string b, int expected)
    {
        await Assert.That(NameSuggestion.Distance(a, b)).IsEqualTo(expected);
    }

    [Test]
    public async Task DidYouMean_IsEmptyWithoutASuggestion()
    {
        await Assert.That(NameSuggestion.DidYouMean("tabel", ["table"])).IsEqualTo(" Did you mean 'table'?");
        await Assert.That(NameSuggestion.DidYouMean("banner", ["table"])).IsEqualTo(string.Empty);
    }

    // ---- Directive attributes ----

    [Test]
    public async Task MisspeltAttribute_ByCase_FailsSuggestingTheAttribute()
    {
        var error = ParseError(":::table rowsfrom=lines\n| A |\n|---|\n| {{ a }} |\n:::\n");

        await Assert.That(error.Message).Contains("'rowsfrom'", StringComparison.Ordinal);
        await Assert.That(error.Message).EndsWith("Did you mean 'rowsFrom'?", StringComparison.Ordinal);
        await Assert.That(error.Line).IsEqualTo(1);
    }

    [Test]
    [Arguments(":::paragraph fontsize=12\nText\n:::\n", "fontSize")]
    [Arguments(":::image pth=logo.png\n:::\n", "path")]
    [Arguments(":::spacer Height=1\n:::\n", "height")]
    [Arguments(":::if conditon=a\nText\n:::\n", "condition")]
    public async Task MisspeltAttribute_OfEveryDirective_IsSuggested(string body, string expected)
    {
        await Assert.That(ParseError(body).Message).Contains($"Did you mean '{expected}'?", StringComparison.Ordinal);
    }

    [Test]
    public async Task UnknownAttribute_NothingClose_ListsTheAllowedOnes()
    {
        var error = ParseError(":::spacer colour=red\n:::\n");

        await Assert.That(error.Message).Contains("Allowed: height.", StringComparison.Ordinal);
        await Assert.That(error.Message).DoesNotContain("Did you mean", StringComparison.Ordinal);
    }

    // ---- Directive names ----

    [Test]
    public async Task MisspeltDirective_IsSuggested()
    {
        var error = ParseError(":::tabel\n| A |\n|---|\n| a |\n:::\n");

        await Assert.That(error.Message).Contains("'tabel'", StringComparison.Ordinal);
        await Assert.That(error.Message).EndsWith("Did you mean 'table'?", StringComparison.Ordinal);
    }

    [Test]
    public async Task MisspeltPageBreak_SuggestsItsWrittenName()
    {
        await Assert.That(ParseError(":::pagebrake\n:::\n").Message).EndsWith("Did you mean 'pageBreak'?", StringComparison.Ordinal);
    }

    [Test]
    public async Task UnknownDirective_NothingClose_ListsTheDirectives_AndSuggestsNone()
    {
        var error = ParseError(":::banner\nText\n:::\n");

        await Assert.That(error.Message).Contains("Supported directives: paragraph, image, spacer, pageBreak, page, table, group, columns, column, heading, divider, if, each, toc, footnotes.", StringComparison.Ordinal);
        await Assert.That(error.Message).DoesNotContain("Did you mean", StringComparison.Ordinal);
    }

    // ---- Filters ----

    [Test]
    public async Task MisspeltFilter_IsSuggested()
    {
        var error = ParseError("Total: {{ total | currncy:EUR }}\n");

        await Assert.That(error.Message).Contains("'currncy'", StringComparison.Ordinal);
        await Assert.That(error.Message).EndsWith("Did you mean 'currency'?", StringComparison.Ordinal);
    }

    [Test]
    public async Task UnknownFilter_NothingClose_SuggestsNone()
    {
        await Assert.That(ParseError("{{ total | uppercase }}\n").Message).DoesNotContain("Did you mean", StringComparison.Ordinal);
    }

    // ---- Front matter keys ----

    [Test]
    [Arguments("cultre: nl-BE\n", "culture")]
    [Arguments("page:\n  sise: A4\n", "size")]
    [Arguments("theme:\n  fontname: Times\n", null)]
    [Arguments("theme:\n  fontSise: 10\n", "fontSize")]
    [Arguments("thme:\n  fontSize: 10\n", "theme")]
    [Arguments("markdown:\n  brakes: false\n", "breaks")]
    [Arguments("styles:\n  paragraph:\n    alignmnt: left\n", "alignment")]
    [Arguments("fonts:\n  Lato:\n    reguler: Lato.ttf\n", "regular")]
    public async Task MisspeltFrontMatterKey_IsSuggestedFromItsLevel(string frontMatter, string? expected)
    {
        if (expected is null)
        {
            // Keys are matched ignoring case: a key in another case is no error.
            _ = DocumentTemplate.Parse($"---\n{frontMatter}---\nBody\n");
            return;
        }

        await Assert.That(ParseError($"---\n{frontMatter}---\nBody\n").Message).EndsWith($"Did you mean '{expected}'?", StringComparison.Ordinal);
    }

    [Test]
    public async Task UnknownFrontMatterKey_NothingClose_SuggestsNone()
    {
        await Assert.That(ParseError("---\nlayout: wide\n---\nBody\n").Message).DoesNotContain("Did you mean", StringComparison.Ordinal);
    }

    // ---- Record fields ----

    [Test]
    public async Task MisspeltField_IsSuggestedForThatRecord()
    {
        var template = DocumentTemplate.Parse("Dear {{ custmer.name }},\n");

        var error = Assert.ThrowsExactly<DocumentTemplateException>(() => template.Render(new { Customer = new { Name = "Ada" } }));

        await Assert.That(error.Message).Contains("'custmer.name'", StringComparison.Ordinal);
        await Assert.That(error.Message).Contains("Did you mean 'customer'?", StringComparison.Ordinal);
    }

    [Test]
    public async Task MisspeltNestedField_IsSuggestedFromTheObjectWalked()
    {
        var template = DocumentTemplate.Parse("Dear {{ customer.nmae }},\n");

        var error = Assert.ThrowsExactly<DocumentTemplateException>(() => template.Render(new { customer = new { name = "Ada" } }));

        await Assert.That(error.Message).Contains("Did you mean 'name'?", StringComparison.Ordinal);
    }

    [Test]
    public async Task Suggestion_DependsOnTheRecord()
    {
        var template = DocumentTemplate.Parse("Dear {{ custmer }},\n");
        var records = JsonDocument.Parse("""[{ "customer": "Ada" }, { "other": "Bob" }]""").RootElement.EnumerateArray().Cast<object>();

        var result = template.Validate(records.ToList());

        await Assert.That(result.Errors.Count).IsEqualTo(2);
        await Assert.That(result.Errors[0]).Contains("Did you mean 'customer'?", StringComparison.Ordinal);
        await Assert.That(result.Errors[1]).DoesNotContain("Did you mean", StringComparison.Ordinal);
    }

    [Test]
    public async Task MisspeltConditionPath_IsSuggested()
    {
        var template = DocumentTemplate.Parse(":::if condition=discnt\nDiscount\n:::\n");

        var error = Assert.ThrowsExactly<DocumentTemplateException>(() => template.Render(new { discount = true }));

        await Assert.That(error.Message).Contains("Did you mean 'discount'?", StringComparison.Ordinal);
    }

    [Test]
    public async Task MisspeltRowsSource_IsSuggested()
    {
        var template = DocumentTemplate.Parse(":::table rowsFrom=lnes\n| A |\n|---|\n| {{ a }} |\n:::\n");

        var error = Assert.ThrowsExactly<DocumentTemplateException>(() => template.Render(new { lines = new[] { new { a = 1 } } }));

        await Assert.That(error.Message).Contains("Did you mean 'lines'?", StringComparison.Ordinal);
    }

    [Test]
    public async Task MisspeltFieldInATableRow_IsSuggestedFromTheRow()
    {
        var template = DocumentTemplate.Parse(":::table rowsFrom=lines\n| A |\n|---|\n| {{ amout }} |\n:::\n");

        var error = Assert.ThrowsExactly<DocumentTemplateException>(() => template.Render(new { lines = new[] { new { amount = 1 } } }));

        await Assert.That(error.Message).Contains("Did you mean 'amount'?", StringComparison.Ordinal);
    }

    [Test]
    public async Task MissingField_NothingClose_SuggestsNone()
    {
        var template = DocumentTemplate.Parse("{{ reference }}\n");

        var error = Assert.ThrowsExactly<DocumentTemplateException>(() => template.Render(new { total = 1 }));

        await Assert.That(error.Message).DoesNotContain("Did you mean", StringComparison.Ordinal);
    }

    private static DocumentTemplateException ParseError(string markdown) =>
        Assert.ThrowsExactly<DocumentTemplateException>(() => DocumentTemplate.Parse(markdown));
}
