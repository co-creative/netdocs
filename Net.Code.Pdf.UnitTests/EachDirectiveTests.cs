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

    [Test]
    public async Task ListAlone_RepeatsItsItems_AsOneList()
    {
        var template = DocumentTemplate.Parse("Intro\n\n:::each from=items\n1. {{ name }}\n:::\n");

        var text = Text(template, """{ "items": [{ "name": "Alpha" }, { "name": "Beta" }, { "name": "Gamma" }] }""");

        await Assert.That(text).Contains("1.Alpha2.Beta3.Gamma", StringComparison.Ordinal);
    }

    [Test]
    public async Task HeadingsAndParagraphs_RepeatPerItem_InOrder()
    {
        var template = DocumentTemplate.Parse("Intro\n\n:::each from=sections\n## {{ title }}\n\n{{ body }}\n:::\n\nOutro\n");

        var text = Text(template, """{ "sections": [{ "title": "One", "body": "First." }, { "title": "Two", "body": "Second." }] }""");

        await Assert.That(text).StartsWith("IntroOneFirst.TwoSecond.Outro", StringComparison.Ordinal);
    }

    [Test]
    public async Task NestedScopes_ResolveInTheItem_ThenTheEnclosingItems_ThenTheRecord()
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

        await Assert.That(text).Contains("OrderA1ItemOrderCurrencyPenA1EURInkA1EUR", StringComparison.Ordinal);
        await Assert.That(text).Contains("OrderB2ItemOrderCurrencyPadB2EUR", StringComparison.Ordinal);
    }

    [Test]
    public async Task ConditionInside_TestsTheItem()
    {
        var template = DocumentTemplate.Parse("Intro\n\n:::each from=items\n:::if condition=\"paid\"\n{{ name }} paid.\n:::\n:::\n");

        var text = Text(template, """{ "items": [{ "name": "A", "paid": true }, { "name": "B", "paid": false }] }""");

        await Assert.That(text).Contains("Apaid.", StringComparison.Ordinal);
        await Assert.That(text).DoesNotContain("Bpaid.", StringComparison.Ordinal);
    }

    [Test]
    public async Task EmptyArray_GivesNothing()
    {
        var template = DocumentTemplate.Parse("Intro\n\n:::each from=items\n- {{ name }}\n:::\n\nOutro\n");

        await Assert.That(Text(template, """{ "items": [] }""")).StartsWith("IntroOutro", StringComparison.Ordinal);
    }

    [Test]
    public async Task MissingOptionalArray_GivesNothing()
    {
        var template = DocumentTemplate.Parse("---\ndata:\n  items[]?:\n    name: string\n---\nIntro\n\n:::each from=items\n- {{ name }}\n:::\n\nOutro\n");

        await Assert.That(Text(template, "{}")).StartsWith("IntroOutro", StringComparison.Ordinal);
    }

    [Test]
    public async Task NotAnArray_FailsNamingTheFieldAndLine()
    {
        var template = DocumentTemplate.Parse("Intro\n\n:::each from=items\n- {{ name }}\n:::\n");

        var exception = Assert.ThrowsExactly<DocumentTemplateException>(() => template.Render(Json("""{ "items": "x" }""")));

        await Assert.That(exception.Message).Contains("'items' must resolve to a JSON array", StringComparison.Ordinal);
        await Assert.That(exception.Line).IsEqualTo(3);
    }

    [Test]
    [Arguments(":::each\n- x\n:::\n", "requires a from attribute")]
    [Arguments(":::each from={{items}}\n- x\n:::\n", "not a placeholder")]
    [Arguments(":::each from=items when=x\n- x\n:::\n", "when")]
    public async Task BadAttributes_FailParsing(string body, string message)
    {
        var exception = Assert.ThrowsExactly<DocumentTemplateException>(() => DocumentTemplate.Parse("Intro\n\n" + body));

        await Assert.That(exception.Message).Contains(message, StringComparison.Ordinal);
    }

    [Test]
    public async Task DeclaredData_FromMustBeAnArray()
    {
        var exception = Assert.ThrowsExactly<DocumentTemplateException>(() => DocumentTemplate.Parse("---\ndata:\n  items: string\n---\nIntro\n\n:::each from=items\n- x\n:::\n"));

        await Assert.That(exception.Message).Contains("Repeated blocks source 'items' must be an array", StringComparison.Ordinal);
    }

    [Test]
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

    [Test]
    public async Task InferredShape_NestsTheArrays()
    {
        var template = DocumentTemplate.Parse("Intro\n\n:::each from=orders\n:::table rowsFrom=lines\n| Item |\n|---|\n| {{ name }} |\n:::\n:::\n");

        var orders = await Assert.That(template.DataShape.Fields).HasSingleItem(field => field.Name == "orders");
        await Assert.That(orders.Kind).IsEqualTo(DataFieldKind.Array);
        var lines = await Assert.That(orders.Children).HasSingleItem(field => field.Name == "lines");
        await Assert.That(lines.Kind).IsEqualTo(DataFieldKind.Array);
        await Assert.That(lines.Children).Contains(field => field.Name == "name");
    }
}
