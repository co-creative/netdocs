using System.Text.Json;
using Net.Code.Pdf.Templating;
using Net.Code.Pdf.Templating.Services;

namespace Net.Code.Pdf.UnitTests;

/// <summary><c>:::each from=path</c>: blocks repeated for every item of an array, with nested item scopes.</summary>
public sealed class EachDirectiveTests
{
    private static JsonElement Json(string json) => JsonDocument.Parse(json).RootElement.Clone();

    private static string Text(DocumentTemplate template, string json) =>
        string.Concat(DocumentTemplateTests.PdfText(template.Render(Json(json))).Where(c => !char.IsWhiteSpace(c)));

    [Fact]
    public void ListAlone_RepeatsItsItems_AsOneList()
    {
        var template = DocumentTemplate.Parse("Intro\n\n:::each from=items\n1. {{ name }}\n:::\n");

        var text = Text(template, """{ "items": [{ "name": "Alpha" }, { "name": "Beta" }, { "name": "Gamma" }] }""");

        Assert.Contains("1.Alpha2.Beta3.Gamma", text, StringComparison.Ordinal);
    }

    [Fact]
    public void HeadingsAndParagraphs_RepeatPerItem_InOrder()
    {
        var template = DocumentTemplate.Parse("Intro\n\n:::each from=sections\n## {{ title }}\n\n{{ body }}\n:::\n\nOutro\n");

        var text = Text(template, """{ "sections": [{ "title": "One", "body": "First." }, { "title": "Two", "body": "Second." }] }""");

        Assert.StartsWith("IntroOneFirst.TwoSecond.Outro", text, StringComparison.Ordinal);
    }

    [Fact]
    public void NestedScopes_ResolveInTheItem_ThenTheEnclosingItems_ThenTheRecord()
    {
        const string Template = """
            Intro

            :::each from=orders
            ## Order {{ number }}

            :::table rowsFrom=lines
            | Item | Order | Currency |
            |---|---|---|
            | {{ name }} | {{ number }} | {{ currency }} |
            :::
            :::
            """;
        var template = DocumentTemplate.Parse(Template);

        var text = Text(template, """
            { "currency": "EUR", "orders": [
              { "number": "A1", "lines": [{ "name": "Pen" }, { "name": "Ink" }] },
              { "number": "B2", "lines": [{ "name": "Pad" }] } ] }
            """);

        Assert.Contains("OrderA1ItemOrderCurrencyPenA1EURInkA1EUR", text, StringComparison.Ordinal);
        Assert.Contains("OrderB2ItemOrderCurrencyPadB2EUR", text, StringComparison.Ordinal);
    }

    [Fact]
    public void ConditionInside_TestsTheItem()
    {
        var template = DocumentTemplate.Parse("Intro\n\n:::each from=items\n:::if condition=\"paid\"\n{{ name }} paid.\n:::\n:::\n");

        var text = Text(template, """{ "items": [{ "name": "A", "paid": true }, { "name": "B", "paid": false }] }""");

        Assert.Contains("Apaid.", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Bpaid.", text, StringComparison.Ordinal);
    }

    [Fact]
    public void EmptyArray_GivesNothing()
    {
        var template = DocumentTemplate.Parse("Intro\n\n:::each from=items\n- {{ name }}\n:::\n\nOutro\n");

        Assert.StartsWith("IntroOutro", Text(template, """{ "items": [] }"""), StringComparison.Ordinal);
    }

    [Fact]
    public void MissingOptionalArray_GivesNothing()
    {
        var template = DocumentTemplate.Parse("---\ndata:\n  items[]?:\n    name: string\n---\nIntro\n\n:::each from=items\n- {{ name }}\n:::\n\nOutro\n");

        Assert.StartsWith("IntroOutro", Text(template, "{}"), StringComparison.Ordinal);
    }

    [Fact]
    public void NotAnArray_FailsNamingTheFieldAndLine()
    {
        var template = DocumentTemplate.Parse("Intro\n\n:::each from=items\n- {{ name }}\n:::\n");

        var exception = Assert.Throws<DocumentTemplateException>(() => template.Render(Json("""{ "items": "x" }""")));

        Assert.Contains("'items' must resolve to a JSON array", exception.Message, StringComparison.Ordinal);
        Assert.Equal(3, exception.Line);
    }

    [Theory]
    [InlineData(":::each\n- x\n:::\n", "requires a from attribute")]
    [InlineData(":::each from={{items}}\n- x\n:::\n", "not a placeholder")]
    [InlineData(":::each from=items when=x\n- x\n:::\n", "when")]
    public void BadAttributes_FailParsing(string body, string message)
    {
        var exception = Assert.Throws<DocumentTemplateException>(() => DocumentTemplate.Parse("Intro\n\n" + body));

        Assert.Contains(message, exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void DeclaredData_FromMustBeAnArray()
    {
        var exception = Assert.Throws<DocumentTemplateException>(
            () => DocumentTemplate.Parse("---\ndata:\n  items: string\n---\nIntro\n\n:::each from=items\n- x\n:::\n"));

        Assert.Contains("Repeated blocks source 'items' must be an array", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void DeclaredData_NestedPathsResolveThroughTheItems()
    {
        const string Template = """
            ---
            data:
              currency: string
              orders[]:
                number: string
                lines[]:
                  name: string
            ---
            Intro

            :::each from=orders
            :::table rowsFrom=lines
            | Item | Order | Currency |
            |---|---|---|
            | {{ name }} | {{ number }} | {{ currency }} |
            :::
            :::
            """;

        var template = DocumentTemplate.Parse(Template);

        Assert.NotNull(template);
    }

    [Fact]
    public void InferredShape_NestsTheArrays()
    {
        var template = DocumentTemplate.Parse("Intro\n\n:::each from=orders\n:::table rowsFrom=lines\n| Item |\n|---|\n| {{ name }} |\n:::\n:::\n");

        var orders = Assert.Single(template.DataShape.Fields, field => field.Name == "orders");
        Assert.Equal(DataFieldKind.Array, orders.Kind);
        var lines = Assert.Single(orders.Children, field => field.Name == "lines");
        Assert.Equal(DataFieldKind.Array, lines.Kind);
        Assert.Contains(lines.Children, field => field.Name == "name");
    }
}
