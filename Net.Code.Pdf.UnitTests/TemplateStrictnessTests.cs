using System.Text.Json;
using Net.Code.Pdf.Templating;
using Net.Code.Pdf.Templating.Abstractions;

namespace Net.Code.Pdf.UnitTests;

/// <summary>The requirements of openspec/changes/strict-templates/specs/template-strictness/spec.md.</summary>
public sealed class TemplateStrictnessTests
{
    // ---- Requirement: Conditions on missing fields fail ----

    private const string ConditionTemplate = """
        Intro

        :::if condition="discount"
        Discount applies.
        :::
        """;

    private const string ItemsTemplate = """
        Intro

        :::if condition="items"
        Has items.
        :::

        :::if condition="not items"
        No items.
        :::
        """;

    [Fact]
    public void Condition_MissingField_FailsNamingTemplateLineRecordAndField()
    {
        var template = DocumentTemplate.Parse(ConditionTemplate, new TemplateOptions { Name = "quote.md" });

        var exception = Assert.Throws<DocumentTemplateException>(() => template.Render(Json("""{ "number": "Q-1" }""")));

        Assert.Equal("quote.md", exception.TemplateName);
        Assert.Equal(3, exception.Line);
        Assert.Equal("1", exception.Record);
        Assert.Contains("'quote.md'", exception.Message, StringComparison.Ordinal);
        Assert.Contains("line 3", exception.Message, StringComparison.Ordinal);
        Assert.Contains("record 1", exception.Message, StringComparison.Ordinal);
        Assert.Contains("'discount'", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Condition_EmptyArray_IsFalse()
    {
        var template = DocumentTemplate.Parse(ItemsTemplate);

        var text = DocumentTemplateTests.PdfText(template.Render(Json("""{ "items": [] }""")));

        Assert.DoesNotContain("Has items.", text, StringComparison.Ordinal);
        Assert.Contains("No items.", text, StringComparison.Ordinal);
    }

    [Fact]
    public void Condition_NonEmptyArray_IsTrue()
    {
        var template = DocumentTemplate.Parse(ItemsTemplate);

        var text = DocumentTemplateTests.PdfText(template.Render(Json("""{ "items": [{ "name": "A" }] }""")));

        Assert.Contains("Has items.", text, StringComparison.Ordinal);
        Assert.DoesNotContain("No items.", text, StringComparison.Ordinal);
    }

    [Fact]
    public void Condition_Null_IsFalse()
    {
        var template = DocumentTemplate.Parse(ConditionTemplate);

        var text = DocumentTemplateTests.PdfText(template.Render(Json("""{ "discount": null }""")));

        Assert.DoesNotContain("Discount applies.", text, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("\"yes\"")]
    [InlineData("\"\"")]
    [InlineData("{ \"amount\": 1 }")]
    public void Condition_OtherValues_StayErrors(string value)
    {
        var template = DocumentTemplate.Parse(ConditionTemplate);

        var exception = Assert.Throws<DocumentTemplateException>(
            () => template.Render(Json($$"""{ "discount": {{value}} }""")));

        Assert.Contains("'discount'", exception.Message, StringComparison.Ordinal);
        Assert.Equal(3, exception.Line);
    }

    [Fact]
    public void Validate_ConditionOnMissingField_ReportsTheField()
    {
        var template = DocumentTemplate.Parse(ConditionTemplate, new TemplateOptions { Name = "quote.md" });

        var result = template.Validate([Json("""{ "discount": true }"""), Json("{}")]);

        var error = Assert.Single(result.Errors);
        Assert.Contains("record 2", error, StringComparison.Ordinal);
        Assert.Contains("'discount'", error, StringComparison.Ordinal);
    }

    // ---- default filter ----

    private const string DefaultTemplate = """
        Reference: [{{ reference | default:"-" }}]
        """;

    [Theory]
    [InlineData("""{ "reference": null }""", "Reference: [-]")]
    [InlineData("{}", "Reference: [-]")]
    [InlineData("""{ "reference": "" }""", "Reference: [-]")]
    [InlineData("""{ "reference": "R-1" }""", "Reference: [R-1]")]
    [InlineData("""{ "reference": 0 }""", "Reference: [0]")]
    [InlineData("""{ "reference": false }""", "Reference: [false]")]
    public void Default_AppliesToNullMissingAndEmptyText(string record, string expected)
    {
        var template = DocumentTemplate.Parse(DefaultTemplate);

        var text = DocumentTemplateTests.PdfText(template.Render(Json(record)));

        Assert.Contains(expected, text, StringComparison.Ordinal);
    }

    [Fact]
    public void Default_DoesNotApplyToWhitespace()
    {
        var template = DocumentTemplate.Parse(DefaultTemplate);

        var text = DocumentTemplateTests.PdfText(template.Render(Json("""{ "reference": "   " }""")));

        Assert.DoesNotContain("[-]", text, StringComparison.Ordinal);
    }

    private static object Json(string json)
    {
        using var document = JsonDocument.Parse(json);
        return document.RootElement.Clone();
    }
}
