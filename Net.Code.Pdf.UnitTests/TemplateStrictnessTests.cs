using System.Text.Json;
using Net.Code.Pdf.Templating;
using Net.Code.Pdf.Templating.Abstractions;
using Net.Code.Pdf.Templating.Assets;
using UglyToad.PdfPig;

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

    [Test]
    public async Task Condition_MissingField_FailsNamingTemplateLineRecordAndField()
    {
        var template = DocumentTemplate.Parse(ConditionTemplate, new TemplateOptions { Name = "quote.md" });

        var exception = Assert.ThrowsExactly<DocumentTemplateException>(() => template.Render(Json("""{ "number": "Q-1" }""")));

        await Assert.That(exception.TemplateName).IsEqualTo("quote.md");
        await Assert.That(exception.Line).IsEqualTo(3);
        await Assert.That(exception.Record).IsEqualTo("1");
        await Assert.That(exception.Message).Contains("'quote.md'", StringComparison.Ordinal);
        await Assert.That(exception.Message).Contains("line 3", StringComparison.Ordinal);
        await Assert.That(exception.Message).Contains("record 1", StringComparison.Ordinal);
        await Assert.That(exception.Message).Contains("'discount'", StringComparison.Ordinal);
    }

    [Test]
    public async Task Condition_EmptyArray_IsFalse()
    {
        var template = DocumentTemplate.Parse(ItemsTemplate);

        var text = DocumentTemplateTests.PdfText(template.Render(Json("""{ "items": [] }""")));

        await Assert.That(text).DoesNotContain("Has items.", StringComparison.Ordinal);
        await Assert.That(text).Contains("No items.", StringComparison.Ordinal);
    }

    // ---- A data-driven table over an empty array shows its header only ----

    private const string EmptyRowsTemplate = """
        :::table rowsFrom=items
        | Item | Amount |
        |------|--------|
        | {{ name }} | {{ amount }} |
        :::

        After the table.
        """;

    [Test]
    public async Task RowsFrom_EmptyArray_RendersTheHeaderOnly()
    {
        var text = DocumentTemplateTests.PdfText(DocumentTemplate.Parse(EmptyRowsTemplate).Render(Json("""{ "items": [] }""")));

        await Assert.That(text).Contains("Item", StringComparison.Ordinal);
        await Assert.That(text).Contains("After the table.", StringComparison.Ordinal);
    }

    [Test]
    public async Task RowsFrom_EmptyArray_WithoutHeaderRow_RendersNoTableText()
    {
        var template = DocumentTemplate.Parse(EmptyRowsTemplate.Replace(":::table rowsFrom=items", ":::table rowsFrom=items header=false", StringComparison.Ordinal));

        var text = DocumentTemplateTests.PdfText(template.Render(Json("""{ "items": [] }""")));

        await Assert.That(text).DoesNotContain("Item", StringComparison.Ordinal);
        await Assert.That(text).Contains("After the table.", StringComparison.Ordinal);
    }

    [Test]
    public async Task RowsFrom_EmptyDeclaredRequiredArray_RendersTheHeaderOnly()
    {
        var template = DocumentTemplate.Parse("---\ndata:\n  items[]:\n    name: string\n    amount: number\n---\n\n" + EmptyRowsTemplate);

        var text = DocumentTemplateTests.PdfText(template.Render(Json("""{ "items": [] }""")));

        await Assert.That(text).Contains("Amount", StringComparison.Ordinal);
        await Assert.That(text).Contains("After the table.", StringComparison.Ordinal);
    }

    [Test]
    public async Task StaticTable_WithoutRows_StillFails()
    {
        var exception = Assert.ThrowsExactly<DocumentTemplateException>(() => DocumentTemplate.Parse("| Item |\n|------|\n"));

        await Assert.That(exception.Message).Contains("at least one row", StringComparison.Ordinal);
    }

    [Test]
    public async Task Condition_NonEmptyArray_IsTrue()
    {
        var template = DocumentTemplate.Parse(ItemsTemplate);

        var text = DocumentTemplateTests.PdfText(template.Render(Json("""{ "items": [{ "name": "A" }] }""")));

        await Assert.That(text).Contains("Has items.", StringComparison.Ordinal);
        await Assert.That(text).DoesNotContain("No items.", StringComparison.Ordinal);
    }

    [Test]
    public async Task Condition_Null_IsFalse()
    {
        var template = DocumentTemplate.Parse(ConditionTemplate);

        var text = DocumentTemplateTests.PdfText(template.Render(Json("""{ "discount": null }""")));

        await Assert.That(text).DoesNotContain("Discount applies.", StringComparison.Ordinal);
    }

    [Test]
    [Arguments("\"yes\"", true)]
    [Arguments("\"\"", false)]
    [Arguments("\"false\"", false)]
    [Arguments("{ \"amount\": 1 }", true)]
    [Arguments("{}", true)]
    public async Task Condition_StringsAndObjects_HaveATruthValue(string value, bool shown)
    {
        var template = DocumentTemplate.Parse(ConditionTemplate);

        var text = DocumentTemplateTests.PdfText(template.Render(Json($$"""{ "discount": {{value}} }""")));

        await Assert.That(text.Contains("Discount applies.", StringComparison.Ordinal)).IsEqualTo(shown);
    }

    [Test]
    [Arguments("status == 'paid'", "\"paid\"", true)]
    [Arguments("status == \"paid\"", "\"open\"", false)]
    [Arguments("status != 'paid'", "\"open\"", true)]
    [Arguments("status == 3", "3.0", true)]
    [Arguments("status == true", "\"true\"", false)]
    [Arguments("status == null", "null", true)]
    [Arguments("status != null", "\"x\"", true)]
    public async Task Condition_ComparesWithALiteral(string condition, string value, bool shown)
    {
        var template = DocumentTemplate.Parse($"Intro\n\n:::if condition=\"{condition.Replace("\"", "'", StringComparison.Ordinal)}\"\nShown.\n:::\n");

        var text = DocumentTemplateTests.PdfText(template.Render(Json($$"""{ "status": {{value}} }""")));

        await Assert.That(text.Contains("Shown.", StringComparison.Ordinal)).IsEqualTo(shown);
    }

    [Test]
    [Arguments("status == paid")]
    [Arguments("status ==")]
    [Arguments("a b")]
    public async Task Condition_NotAnExpression_FailsParsingAtItsLine(string condition)
    {
        var exception = Assert.ThrowsExactly<DocumentTemplateException>(() => DocumentTemplate.Parse($"Intro\n\n:::if condition=\"{condition}\"\nShown.\n:::\n"));

        await Assert.That(exception.Line).IsEqualTo(3);
    }

    [Test]
    public async Task Validate_ConditionOnMissingField_ReportsTheField()
    {
        var template = DocumentTemplate.Parse(ConditionTemplate, new TemplateOptions { Name = "quote.md" });

        var result = template.Validate([Json("""{ "discount": true }"""), Json("{}")]);

        var error = await Assert.That(result.Errors).HasSingleItem();
        await Assert.That(error).Contains("record 2", StringComparison.Ordinal);
        await Assert.That(error).Contains("'discount'", StringComparison.Ordinal);
    }

    // ---- default filter ----

    private const string DefaultTemplate = """
        Reference: [{{ reference | default:"-" }}]
        """;

    [Test]
    [Arguments("""{ "reference": null }""", "Reference: [-]")]
    [Arguments("{}", "Reference: [-]")]
    [Arguments("""{ "reference": "" }""", "Reference: [-]")]
    [Arguments("""{ "reference": "R-1" }""", "Reference: [R-1]")]
    [Arguments("""{ "reference": 0 }""", "Reference: [0]")]
    [Arguments("""{ "reference": false }""", "Reference: [false]")]
    public async Task Default_AppliesToNullMissingAndEmptyText(string record, string expected)
    {
        var template = DocumentTemplate.Parse(DefaultTemplate);

        var text = DocumentTemplateTests.PdfText(template.Render(Json(record)));

        await Assert.That(text).Contains(expected, StringComparison.Ordinal);
    }

    [Test]
    public async Task Default_DoesNotApplyToWhitespace()
    {
        var template = DocumentTemplate.Parse(DefaultTemplate);

        var text = DocumentTemplateTests.PdfText(template.Render(Json("""{ "reference": "   " }""")));

        await Assert.That(text).DoesNotContain("[-]", StringComparison.Ordinal);
    }

    // ---- literal braces ----

    [Test]
    public async Task EscapedBraces_InTextHeadingsAndTableCells_WriteLiteralBraces()
    {
        const string markdown = """
            ---
            documentTitle: "Title \{{ raw \}} {{ name }}"
            ---

            # Heading \{{ h \}}

            Use \{{ name \}} to print {{ name }}.

            :::paragraph
            Directive \{{body\}}
            :::

            :::table rowsFrom=lines
            | Head \{{x\}} |
            |---|
            | Cell \{{ item \}} {{ item }} |
            :::
            """;
        var template = DocumentTemplate.Parse(markdown);

        var bytes = template.Render(Json("""{ "name": "Ada", "lines": [{ "item": "A1" }] }"""));
        var text = DocumentTemplateTests.PdfText(bytes);

        await Assert.That(text).Contains("Heading {{ h }}", StringComparison.Ordinal);
        await Assert.That(text).Contains("Use {{ name }} to print Ada.", StringComparison.Ordinal);
        await Assert.That(text).Contains("Directive {{body}}", StringComparison.Ordinal);
        await Assert.That(text).Contains("Head {{x}}", StringComparison.Ordinal);
        await Assert.That(text).Contains("Cell {{ item }} A1", StringComparison.Ordinal);
        using var pdf = PdfDocument.Open(bytes);
        await Assert.That(pdf.Information.Title is "Title {{ raw }} Ada").IsTrue().Because(pdf.Information.Title ?? string.Empty);
    }

    [Test]
    public async Task EscapedBraces_InAnImagePath_AreLiteral()
    {
        var png = TestPng.Build(4, 4, 8, 0, (x, y) => x * 60);
        var assets = new InMemoryAssetProvider([new KeyValuePair<string, byte[]>("{{logo}}.png", png)]);
        var template = DocumentTemplate.Parse(
            "Intro\n\n:::image path=\"\\{{logo\\}}.png\" width=2\n:::\n",
            new TemplateOptions { Assets = assets });

        using var pdf = PdfDocument.Open(template.Render(Json("{}")));

        await Assert.That(pdf.GetPage(1).GetImages()).HasSingleItem();
    }

    [Test]
    public async Task EscapedBraces_AreNotMalformedPlaceholders_ButUnescapedLeftoversStillAre()
    {
        _ = DocumentTemplate.Parse("Only \\{{ and \\}} here, and \\{{ not a path \\}} too.");

        var stray = Assert.ThrowsExactly<DocumentTemplateException>(() => DocumentTemplate.Parse("Text\n\nBad }} here"));
        await Assert.That(stray.Message).Contains("Malformed placeholder", StringComparison.Ordinal);
        await Assert.That(stray.Line).IsEqualTo(3);

        // Both braces of a literal pair need the backslash.
        var halfEscaped = Assert.ThrowsExactly<DocumentTemplateException>(() => DocumentTemplate.Parse("Write \\{{ name }} here"));
        await Assert.That(halfEscaped.Message).Contains("Malformed placeholder", StringComparison.Ordinal);
    }

    [Test]
    public async Task DoubleBackslash_BeforeBraces_WritesOneBackslashAndKeepsThePlaceholder()
    {
        var template = DocumentTemplate.Parse(
            "Path C:\\out\\\\{{ file }} and \\\\\\{{ literal \\}} and a\\\\b end",
            new TemplateOptions { Name = "t.md" });

        var text = DocumentTemplateTests.PdfText(template.Render(Json("""{ "file": "x.pdf" }""")));

        // \\{{ file }} -> \ + value; \\\{{ -> \ + literal {{; \\ elsewhere is CommonMark's escaped backslash.
        await Assert.That(text).Contains(@"Path C:\out\x.pdf and \{{ literal }} and a\b end", StringComparison.Ordinal);
    }

    [Test]
    public async Task DoubleBackslash_BeforeBraces_WorksInTitleTableCellsAndImagePaths()
    {
        // A quoted front matter or attribute value already reads \\ as one backslash, so it needs \\\\ there; in a
        // table cell (Markdown) \\ is an escaped backslash, as in a paragraph.
        const string markdown = """
            ---
            documentTitle: "Dir \\\\{{ name }}"
            ---

            Intro

            :::table rowsFrom=lines
            | Item |
            |---|
            | C:\\{{ item }} |
            :::

            :::image path="img\\\\{{ logo }}" width=2
            :::
            """;
        var png = TestPng.Build(4, 4, 8, 0, (x, y) => x * 60);
        var assets = new InMemoryAssetProvider([new KeyValuePair<string, byte[]>("img\\a.png", png)]);
        var template = DocumentTemplate.Parse(markdown, new TemplateOptions { Assets = assets });

        var bytes = template.Render(Json("""{ "name": "Ada", "logo": "a.png", "lines": [{ "item": "x" }] }"""));

        await Assert.That(DocumentTemplateTests.PdfText(bytes)).Contains(@"C:\x", StringComparison.Ordinal);
        using var pdf = PdfDocument.Open(bytes);
        await Assert.That(pdf.Information.Title is @"Dir \Ada").IsTrue().Because(pdf.Information.Title ?? string.Empty);
        await Assert.That(pdf.GetPage(1).GetImages()).HasSingleItem();
    }

    [Test]
    public async Task DoubleBackslash_BeforeAStrayClosingBrace_StillFailsAsMalformed()
    {
        var exception = Assert.ThrowsExactly<DocumentTemplateException>(() => DocumentTemplate.Parse("Bad \\\\}} here"));

        await Assert.That(exception.Message).Contains("Malformed placeholder", StringComparison.Ordinal);
    }

    [Test]
    public async Task RecordValues_WithBraces_RenderVerbatim()
    {
        var template = DocumentTemplate.Parse("Note: {{ note }}");

        var text = DocumentTemplateTests.PdfText(template.Render(Json("""{ "note": "a {{ b }} \\{{ c \\}} d" }""")));

        await Assert.That(text).Contains(@"Note: a {{ b }} \{{ c \}} d", StringComparison.Ordinal);
    }

    // ---- template-level validation ----

    [Test]
    public async Task Parse_InvalidTheme_FailsOnceWithoutARecord()
    {
        const string markdown = """
            ---
            theme:
              accentColor: "red"
            ---

            Hello
            """;

        var exception = Assert.ThrowsExactly<DocumentTemplateException>(() => DocumentTemplate.Parse(markdown, new TemplateOptions { Name = "t.md" }));

        Assert.Null(exception.Record);
        await Assert.That(exception.Line).IsEqualTo(3);
        var error = await Assert.That(exception.Errors).HasSingleItem();
        await Assert.That(error).Contains("theme.accentColor", StringComparison.Ordinal);
        await Assert.That(error).DoesNotContain("record", StringComparison.OrdinalIgnoreCase);
    }

    [Test]
    public async Task Parse_InvalidThemeAndMissingFontFile_ReportsBoth()
    {
        const string markdown = """
            ---
            fonts:
              Body:
                regular: fonts/Missing.ttf
            theme:
              fontName: Body
              accentColor: "red"
            ---

            Hello
            """;

        var exception = Assert.ThrowsExactly<DocumentTemplateException>(() => DocumentTemplate.Parse(markdown));

        await Assert.That(exception.Errors.Count).IsEqualTo(2);
        await Assert.That(exception.Errors).Contains(error => error.Contains("theme.accentColor", StringComparison.Ordinal));
        await Assert.That(exception.Errors).Contains(error => error.Contains("fonts.Body.regular", StringComparison.Ordinal));
    }

    private static object Json(string json)
    {
        using var document = JsonDocument.Parse(json);
        return document.RootElement.Clone();
    }
}
