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

    [Theory]
    [InlineData("rowsfrom", "rowsFrom")]
    [InlineData("ROWSFROM", "rowsFrom")]
    [InlineData("currncy", "currency")]
    [InlineData("custmer", "customer")]
    [InlineData("tabel", "table")]
    [InlineData("nubmer", "number")]
    [InlineData("dat", "date")]
    public void Find_ReturnsTheCandidate_SameLettersOrAtMostTwoEditsAway(string name, string expected)
    {
        Assert.Equal(expected, NameSuggestion.Find(name, ["rowsFrom", "currency", "customer", "table", "number", "date", "default"]));
    }

    [Theory]
    [InlineData("banner")]
    [InlineData("rowsFrom")]
    [InlineData("x")]
    [InlineData("")]
    [InlineData("completelydifferent")]
    public void Find_ReturnsNull_WhenNothingIsCloseOrTheNameIsKnown(string name)
    {
        Assert.Null(NameSuggestion.Find(name, ["rowsFrom", "table", "id", "paragraph", "image", "spacer", "pageBreak", "if"]));
    }

    [Fact]
    public void Find_ReturnsNull_OnATie()
    {
        Assert.Null(NameSuggestion.Find("cat", ["bat", "hat"]));
    }

    [Fact]
    public void Find_PrefersSameLetters_OverACloserEdit()
    {
        Assert.Equal("Name", NameSuggestion.Find("name", ["Name", "names"]));
    }

    [Theory]
    [InlineData("abc", "abc", 0)]
    [InlineData("abc", "acb", 1)]
    [InlineData("abc", "ab", 1)]
    [InlineData("abc", "xbc", 1)]
    [InlineData("kitten", "sitting", 3)]
    [InlineData("", "abc", 3)]
    public void Distance_CountsInsertionsDeletionsSubstitutionsAndTranspositions(string a, string b, int expected)
    {
        Assert.Equal(expected, NameSuggestion.Distance(a, b));
    }

    [Fact]
    public void DidYouMean_IsEmptyWithoutASuggestion()
    {
        Assert.Equal(" Did you mean 'table'?", NameSuggestion.DidYouMean("tabel", ["table"]));
        Assert.Equal(string.Empty, NameSuggestion.DidYouMean("banner", ["table"]));
    }

    // ---- Directive attributes ----

    [Fact]
    public void MisspeltAttribute_ByCase_FailsSuggestingTheAttribute()
    {
        var error = ParseError(":::table rowsfrom=lines\n| A |\n|---|\n| {{ a }} |\n:::\n");

        Assert.Contains("'rowsfrom'", error.Message, StringComparison.Ordinal);
        Assert.EndsWith("Did you mean 'rowsFrom'?", error.Message, StringComparison.Ordinal);
        Assert.Equal(1, error.Line);
    }

    [Theory]
    [InlineData(":::paragraph fontsize=12\nText\n:::\n", "fontSize")]
    [InlineData(":::image pth=logo.png\n:::\n", "path")]
    [InlineData(":::spacer spacingcm=1\n:::\n", "spacingCm")]
    [InlineData(":::if conditon=a\nText\n:::\n", "condition")]
    public void MisspeltAttribute_OfEveryDirective_IsSuggested(string body, string expected)
    {
        Assert.Contains($"Did you mean '{expected}'?", ParseError(body).Message, StringComparison.Ordinal);
    }

    [Fact]
    public void UnknownAttribute_NothingClose_ListsTheAllowedOnes()
    {
        var error = ParseError(":::spacer colour=red\n:::\n");

        Assert.Contains("Allowed: spacingCm, spacing.", error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("Did you mean", error.Message, StringComparison.Ordinal);
    }

    // ---- Directive names ----

    [Fact]
    public void MisspeltDirective_IsSuggested()
    {
        var error = ParseError(":::tabel\n| A |\n|---|\n| a |\n:::\n");

        Assert.Contains("'tabel'", error.Message, StringComparison.Ordinal);
        Assert.EndsWith("Did you mean 'table'?", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void MisspeltPageBreak_SuggestsItsWrittenName()
    {
        Assert.EndsWith("Did you mean 'pageBreak'?", ParseError(":::pagebrake\n:::\n").Message, StringComparison.Ordinal);
    }

    [Fact]
    public void UnknownDirective_NothingClose_ListsTheDirectives_AndSuggestsNone()
    {
        var error = ParseError(":::banner\nText\n:::\n");

        Assert.Contains("Supported directives: paragraph, image, spacer, pageBreak, table, if, each.", error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("Did you mean", error.Message, StringComparison.Ordinal);
    }

    // ---- Filters ----

    [Fact]
    public void MisspeltFilter_IsSuggested()
    {
        var error = ParseError("Total: {{ total | currncy:EUR }}\n");

        Assert.Contains("'currncy'", error.Message, StringComparison.Ordinal);
        Assert.EndsWith("Did you mean 'currency'?", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void UnknownFilter_NothingClose_SuggestsNone()
    {
        Assert.DoesNotContain("Did you mean", ParseError("{{ total | uppercase }}\n").Message, StringComparison.Ordinal);
    }

    // ---- Front matter keys ----

    [Theory]
    [InlineData("cultre: nl-BE\n", "culture")]
    [InlineData("page:\n  sise: A4\n", "size")]
    [InlineData("theme:\n  fontname: Times\n", null)]
    [InlineData("theme:\n  fontSise: 10\n", "fontSize")]
    [InlineData("thme:\n  fontSize: 10\n", "theme")]
    [InlineData("markdown:\n  brakes: false\n", "breaks")]
    [InlineData("defaults:\n  paragraph:\n    alignmnt: left\n", "alignment")]
    [InlineData("fonts:\n  Lato:\n    reguler: Lato.ttf\n", "regular")]
    public void MisspeltFrontMatterKey_IsSuggestedFromItsLevel(string frontMatter, string? expected)
    {
        if (expected is null)
        {
            // Keys are matched ignoring case: a key in another case is no error.
            _ = DocumentTemplate.Parse($"---\n{frontMatter}---\nBody\n");
            return;
        }

        Assert.EndsWith($"Did you mean '{expected}'?", ParseError($"---\n{frontMatter}---\nBody\n").Message, StringComparison.Ordinal);
    }

    [Fact]
    public void UnknownFrontMatterKey_NothingClose_SuggestsNone()
    {
        Assert.DoesNotContain("Did you mean", ParseError("---\nlayout: wide\n---\nBody\n").Message, StringComparison.Ordinal);
    }

    // ---- Record fields ----

    [Fact]
    public void MisspeltField_IsSuggestedForThatRecord()
    {
        var template = DocumentTemplate.Parse("Dear {{ custmer.name }},\n");

        var error = Assert.Throws<DocumentTemplateException>(() => template.Render(new { Customer = new { Name = "Ada" } }));

        Assert.Contains("'custmer.name'", error.Message, StringComparison.Ordinal);
        Assert.Contains("Did you mean 'customer'?", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void MisspeltNestedField_IsSuggestedFromTheObjectWalked()
    {
        var template = DocumentTemplate.Parse("Dear {{ customer.nmae }},\n");

        var error = Assert.Throws<DocumentTemplateException>(() => template.Render(new { customer = new { name = "Ada" } }));

        Assert.Contains("Did you mean 'name'?", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Suggestion_DependsOnTheRecord()
    {
        var template = DocumentTemplate.Parse("Dear {{ custmer }},\n");
        var records = JsonDocument.Parse("""[{ "customer": "Ada" }, { "other": "Bob" }]""").RootElement.EnumerateArray().Cast<object>();

        var result = template.Validate(records.ToList());

        Assert.Equal(2, result.Errors.Count);
        Assert.Contains("Did you mean 'customer'?", result.Errors[0], StringComparison.Ordinal);
        Assert.DoesNotContain("Did you mean", result.Errors[1], StringComparison.Ordinal);
    }

    [Fact]
    public void MisspeltConditionPath_IsSuggested()
    {
        var template = DocumentTemplate.Parse(":::if condition=discnt\nDiscount\n:::\n");

        var error = Assert.Throws<DocumentTemplateException>(() => template.Render(new { discount = true }));

        Assert.Contains("Did you mean 'discount'?", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void MisspeltRowsSource_IsSuggested()
    {
        var template = DocumentTemplate.Parse(":::table rowsFrom=lnes\n| A |\n|---|\n| {{ a }} |\n:::\n");

        var error = Assert.Throws<DocumentTemplateException>(() => template.Render(new { lines = new[] { new { a = 1 } } }));

        Assert.Contains("Did you mean 'lines'?", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void MisspeltFieldInATableRow_IsSuggestedFromTheRow()
    {
        var template = DocumentTemplate.Parse(":::table rowsFrom=lines\n| A |\n|---|\n| {{ amout }} |\n:::\n");

        var error = Assert.Throws<DocumentTemplateException>(() => template.Render(new { lines = new[] { new { amount = 1 } } }));

        Assert.Contains("Did you mean 'amount'?", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void MissingField_NothingClose_SuggestsNone()
    {
        var template = DocumentTemplate.Parse("{{ reference }}\n");

        var error = Assert.Throws<DocumentTemplateException>(() => template.Render(new { total = 1 }));

        Assert.DoesNotContain("Did you mean", error.Message, StringComparison.Ordinal);
    }

    private static DocumentTemplateException ParseError(string markdown) =>
        Assert.Throws<DocumentTemplateException>(() => DocumentTemplate.Parse(markdown));
}
