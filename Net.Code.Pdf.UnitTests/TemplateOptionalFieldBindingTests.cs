using System.Text.Json;
using Net.Code.Pdf.Templating;
using Net.Code.Pdf.Templating.Abstractions;
using UglyToad.PdfPig;

namespace Net.Code.Pdf.UnitTests;

/// <summary>
/// Fields declared optional in a <c>data:</c> section bind as <c>null</c> when they are missing or <c>null</c>
/// (openspec/changes/template-data-schema, requirement "Optional fields bind as null").
/// </summary>
public sealed class TemplateOptionalFieldBindingTests
{
    private const string Declaration = """
        ---
        data:
          name: string
          note: string?
          discount: number?
          paid: boolean?
          contact?:
            email: string
            phone: string?
          lines[]?:
            text: string
            extra: string?
          meta: any
        ---

        """;

    private const string Minimal = """{ "name": "Ada", "meta": { "a": 1 } }""";

    [Test]
    [Arguments("""{ "name": "Ada", "meta": 1 }""")]
    [Arguments("""{ "name": "Ada", "meta": 1, "note": null }""")]
    public async Task MissingOrNullOptionalField_PrintsEmptyText(string record)
    {
        await Assert.That(Text("[{{ note }}] [{{ discount | number:2 }}] [{{ contact.email }}]\n", record)).IsEqualTo("[][][]");
    }

    [Test]
    public async Task DefaultFilter_StillAppliesToAMissingOptionalField()
    {
        await Assert.That(Text("{{ note | default:\"none\" }}, {{ contact.phone | default:\"-\" }}\n", Minimal)).IsEqualTo("none,-");
    }

    [Test]
    [Arguments(Minimal)]
    [Arguments("""{ "name": "Ada", "meta": 1, "paid": null, "lines": null, "contact": null }""")]
    public async Task ConditionOnAMissingOrNullOptionalField_IsFalse(string record)
    {
        const string Body = """
            :::if condition="paid"
            Paid
            :::

            :::if condition="lines"
            Lines
            :::

            :::if condition="contact.phone"
            Phone
            :::

            :::if condition="not note"
            No note
            :::
            """;

        await Assert.That(Text(Body + "\n", record)).IsEqualTo("Nonote");
    }

    [Test]
    [Arguments(Minimal)]
    [Arguments("""{ "name": "Ada", "meta": 1, "lines": null }""")]
    public async Task TableOverAMissingOrNullOptionalArray_HasNoRows(string record)
    {
        const string Body = """
            :::table rowsFrom=lines
            | Text |
            |------|
            | {{ text }} |
            :::

            End
            """;

        await Assert.That(Text(Body + "\n", record)).IsEqualTo("TextEnd");
    }

    [Test]
    public async Task OptionalFieldOfARowItem_PrintsEmptyText()
    {
        const string Body = """
            :::table rowsFrom=lines
            | Text | Extra |
            |------|-------|
            | {{ text }} | [{{ extra }}] |
            :::
            """;

        await Assert.That(Text(Body + "\n", """{ "name": "Ada", "meta": 1, "lines": [ { "text": "A", "extra": "x" }, { "text": "B" } ] }""")).IsEqualTo("TextExtraA[x]B[]");
    }

    [Test]
    public async Task OptionalFieldOfARowItem_UnderAnIndexedRowsFrom_PrintsEmptyText()
    {
        const string Template = """
            ---
            data:
              groups[]:
                lines[]:
                  text: string
                  extra: string?
            ---
            :::table rowsFrom=groups.0.lines
            | Text | Extra |
            |------|-------|
            | {{ text }} | [{{ extra }}] |
            :::
            """;

        var pdf = DocumentTemplate.Parse(Template).Render(Json("""{ "groups": [ { "lines": [ { "text": "A" } ] } ] }"""));

        await Assert.That(DocumentTemplateTests.PdfText(pdf)).Contains("[]", StringComparison.Ordinal);
    }

    [Test]
    public async Task RecordPrefixedOptionalField_InARow_PrintsEmptyText()
    {
        const string Body = """
            :::table rowsFrom=lines
            | Text | Note |
            |------|------|
            | {{ text }} | [{{ record.note }}] |
            :::
            """;

        await Assert.That(Text(Body + "\n", """{ "name": "Ada", "meta": 1, "lines": [ { "text": "A", "note": "item" } ] }""")).IsEqualTo("TextNoteA[]");
    }

    [Test]
    public async Task PresentOptionalField_PrintsItsValue()
    {
        await Assert.That(Text(
            "{{ note }} {{ discount | number:2 }} {{ contact.email }}\n",
            """{ "name": "Ada", "meta": 1, "note": "Hi", "discount": 0.5, "contact": { "email": "a@b.example" } }""")).IsEqualTo("Hi0.50a@b.example");
    }

    [Test]
    public async Task MissingPathBelowAnAnyField_StillFails()
    {
        var template = DocumentTemplate.Parse(Declaration + "{{ meta.nothing }}\n");

        var exception = Assert.ThrowsExactly<DocumentTemplateException>(() => template.Render(Json(Minimal)));

        await Assert.That(exception.Message).Contains("'meta.nothing' could not be resolved", StringComparison.Ordinal);
    }

    [Test]
    public async Task WithoutDeclaration_AMissingField_StillFails()
    {
        var template = DocumentTemplate.Parse("{{ note }}\n");

        var exception = Assert.ThrowsExactly<DocumentTemplateException>(() => template.Render(Json("""{ "name": "Ada" }""")));

        await Assert.That(exception.Message).Contains("'note' could not be resolved", StringComparison.Ordinal);
    }

    [Test]
    public async Task WithoutDeclaration_AFieldInferredOptional_StillFailsWhenMissing()
    {
        // 'note' is inferred optional (only used under an :::if), but an inferred shape is never enforced or applied.
        var template = DocumentTemplate.Parse(":::if condition=\"note\"\n{{ note }}\n:::\n");

        var exception = Assert.ThrowsExactly<DocumentTemplateException>(() => template.Render(Json("""{ "name": "Ada" }""")));

        await Assert.That(exception.Message).Contains("'note' could not be resolved", StringComparison.Ordinal);
    }

    [Test]
    public async Task RequiredField_StillFailsTheRecordCheck()
    {
        var template = DocumentTemplate.Parse(Declaration + "{{ name }}\n");

        var exception = Assert.ThrowsExactly<DocumentTemplateException>(() => template.Render(Json("""{ "meta": 1 }""")));

        await Assert.That(exception.Message).Contains("'name' is missing", StringComparison.Ordinal);
    }

    // The page's text without spaces (table cells extract without them) and without the page number footer.
    private static string Text(string body, string record)
    {
        var template = DocumentTemplate.Parse(Declaration + body, new TemplateOptions { Name = "t.md" });
        using var pdf = PdfDocument.Open(template.Render(Json(record)));
        var text = string.Concat(pdf.GetPages().Select(page => page.Text)).Replace(" ", string.Empty, StringComparison.Ordinal);
        return text.EndsWith("1/1", StringComparison.Ordinal) ? text[..^3] : text;
    }

    private static JsonElement Json(string json) => JsonDocument.Parse(json).RootElement;
}
