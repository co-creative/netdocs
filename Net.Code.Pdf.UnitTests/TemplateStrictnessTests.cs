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

    // ---- A data-driven table over an empty array shows its header only ----

    private const string EmptyRowsTemplate = """
        :::table rowsFrom=items
        | Item | Amount |
        |------|--------|
        | {{ name }} | {{ amount }} |
        :::

        After the table.
        """;

    [Fact]
    public void RowsFrom_EmptyArray_RendersTheHeaderOnly()
    {
        var text = DocumentTemplateTests.PdfText(DocumentTemplate.Parse(EmptyRowsTemplate).Render(Json("""{ "items": [] }""")));

        Assert.Contains("Item", text, StringComparison.Ordinal);
        Assert.Contains("After the table.", text, StringComparison.Ordinal);
    }

    [Fact]
    public void RowsFrom_EmptyArray_WithoutHeaderRow_RendersNoTableText()
    {
        var template = DocumentTemplate.Parse(EmptyRowsTemplate.Replace(":::table rowsFrom=items", ":::table rowsFrom=items header=false", StringComparison.Ordinal));

        var text = DocumentTemplateTests.PdfText(template.Render(Json("""{ "items": [] }""")));

        Assert.DoesNotContain("Item", text, StringComparison.Ordinal);
        Assert.Contains("After the table.", text, StringComparison.Ordinal);
    }

    [Fact]
    public void RowsFrom_EmptyDeclaredRequiredArray_RendersTheHeaderOnly()
    {
        var template = DocumentTemplate.Parse("---\ndata:\n  items[]:\n    name: string\n    amount: number\n---\n\n" + EmptyRowsTemplate);

        var text = DocumentTemplateTests.PdfText(template.Render(Json("""{ "items": [] }""")));

        Assert.Contains("Amount", text, StringComparison.Ordinal);
        Assert.Contains("After the table.", text, StringComparison.Ordinal);
    }

    [Fact]
    public void StaticTable_WithoutRows_StillFails()
    {
        var exception = Assert.Throws<DocumentTemplateException>(() => DocumentTemplate.Parse("| Item |\n|------|\n"));

        Assert.Contains("at least one row", exception.Message, StringComparison.Ordinal);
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
    [InlineData("\"yes\"", true)]
    [InlineData("\"\"", false)]
    [InlineData("\"false\"", false)]
    [InlineData("{ \"amount\": 1 }", true)]
    [InlineData("{}", true)]
    public void Condition_StringsAndObjects_HaveATruthValue(string value, bool shown)
    {
        var template = DocumentTemplate.Parse(ConditionTemplate);

        var text = DocumentTemplateTests.PdfText(template.Render(Json($$"""{ "discount": {{value}} }""")));

        Assert.Equal(shown, text.Contains("Discount applies.", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("status == 'paid'", "\"paid\"", true)]
    [InlineData("status == \"paid\"", "\"open\"", false)]
    [InlineData("status != 'paid'", "\"open\"", true)]
    [InlineData("status == 3", "3.0", true)]
    [InlineData("status == true", "\"true\"", false)]
    [InlineData("status == null", "null", true)]
    [InlineData("status != null", "\"x\"", true)]
    public void Condition_ComparesWithALiteral(string condition, string value, bool shown)
    {
        var template = DocumentTemplate.Parse($"Intro\n\n:::if condition=\"{condition.Replace("\"", "'", StringComparison.Ordinal)}\"\nShown.\n:::\n");

        var text = DocumentTemplateTests.PdfText(template.Render(Json($$"""{ "status": {{value}} }""")));

        Assert.Equal(shown, text.Contains("Shown.", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("status == paid")]
    [InlineData("status ==")]
    [InlineData("a b")]
    public void Condition_NotAnExpression_FailsParsingAtItsLine(string condition)
    {
        var exception = Assert.Throws<DocumentTemplateException>(
            () => DocumentTemplate.Parse($"Intro\n\n:::if condition=\"{condition}\"\nShown.\n:::\n"));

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

    // ---- literal braces ----

    [Fact]
    public void EscapedBraces_InTextHeadingsAndTableCells_WriteLiteralBraces()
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

        Assert.Contains("Heading {{ h }}", text, StringComparison.Ordinal);
        Assert.Contains("Use {{ name }} to print Ada.", text, StringComparison.Ordinal);
        Assert.Contains("Directive {{body}}", text, StringComparison.Ordinal);
        Assert.Contains("Head {{x}}", text, StringComparison.Ordinal);
        Assert.Contains("Cell {{ item }} A1", text, StringComparison.Ordinal);
        using var pdf = PdfDocument.Open(bytes);
        Assert.True(pdf.Information.Title is "Title {{ raw }} Ada", pdf.Information.Title);
    }

    [Fact]
    public void EscapedBraces_InAnImagePath_AreLiteral()
    {
        var png = TestPng.Build(4, 4, 8, 0, (x, y) => x * 60);
        var assets = new InMemoryAssetProvider([new KeyValuePair<string, byte[]>("{{logo}}.png", png)]);
        var template = DocumentTemplate.Parse(
            "Intro\n\n:::image path=\"\\{{logo\\}}.png\" width=2\n:::\n",
            new TemplateOptions { Assets = assets });

        using var pdf = PdfDocument.Open(template.Render(Json("{}")));

        Assert.Single(pdf.GetPage(1).GetImages());
    }

    [Fact]
    public void EscapedBraces_AreNotMalformedPlaceholders_ButUnescapedLeftoversStillAre()
    {
        _ = DocumentTemplate.Parse("Only \\{{ and \\}} here, and \\{{ not a path \\}} too.");

        var stray = Assert.Throws<DocumentTemplateException>(() => DocumentTemplate.Parse("Text\n\nBad }} here"));
        Assert.Contains("Malformed placeholder", stray.Message, StringComparison.Ordinal);
        Assert.Equal(3, stray.Line);

        // Both braces of a literal pair need the backslash.
        var halfEscaped = Assert.Throws<DocumentTemplateException>(() => DocumentTemplate.Parse("Write \\{{ name }} here"));
        Assert.Contains("Malformed placeholder", halfEscaped.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void DoubleBackslash_BeforeBraces_WritesOneBackslashAndKeepsThePlaceholder()
    {
        var template = DocumentTemplate.Parse(
            "Path C:\\out\\\\{{ file }} and \\\\\\{{ literal \\}} and a\\\\b end",
            new TemplateOptions { Name = "t.md" });

        var text = DocumentTemplateTests.PdfText(template.Render(Json("""{ "file": "x.pdf" }""")));

        // \\{{ file }} -> \ + value; \\\{{ -> \ + literal {{; \\ elsewhere is CommonMark's escaped backslash.
        Assert.Contains(@"Path C:\out\x.pdf and \{{ literal }} and a\b end", text, StringComparison.Ordinal);
    }

    [Fact]
    public void DoubleBackslash_BeforeBraces_WorksInTitleTableCellsAndImagePaths()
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

        Assert.Contains(@"C:\x", DocumentTemplateTests.PdfText(bytes), StringComparison.Ordinal);
        using var pdf = PdfDocument.Open(bytes);
        Assert.True(pdf.Information.Title is @"Dir \Ada", pdf.Information.Title);
        Assert.Single(pdf.GetPage(1).GetImages());
    }

    [Fact]
    public void DoubleBackslash_BeforeAStrayClosingBrace_StillFailsAsMalformed()
    {
        var exception = Assert.Throws<DocumentTemplateException>(() => DocumentTemplate.Parse("Bad \\\\}} here"));

        Assert.Contains("Malformed placeholder", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void RecordValues_WithBraces_RenderVerbatim()
    {
        var template = DocumentTemplate.Parse("Note: {{ note }}");

        var text = DocumentTemplateTests.PdfText(template.Render(Json("""{ "note": "a {{ b }} \\{{ c \\}} d" }""")));

        Assert.Contains(@"Note: a {{ b }} \{{ c \}} d", text, StringComparison.Ordinal);
    }

    // ---- template-level validation ----

    [Fact]
    public void Parse_InvalidTheme_FailsOnceWithoutARecord()
    {
        const string markdown = """
            ---
            theme:
              accentColor: "red"
            ---

            Hello
            """;

        var exception = Assert.Throws<DocumentTemplateException>(
            () => DocumentTemplate.Parse(markdown, new TemplateOptions { Name = "t.md" }));

        Assert.Null(exception.Record);
        Assert.Equal(3, exception.Line);
        var error = Assert.Single(exception.Errors);
        Assert.Contains("theme.accentColor", error, StringComparison.Ordinal);
        Assert.DoesNotContain("record", error, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Parse_InvalidThemeAndMissingFontFile_ReportsBoth()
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

        var exception = Assert.Throws<DocumentTemplateException>(() => DocumentTemplate.Parse(markdown));

        Assert.Equal(2, exception.Errors.Count);
        Assert.Contains(exception.Errors, error => error.Contains("theme.accentColor", StringComparison.Ordinal));
        Assert.Contains(exception.Errors, error => error.Contains("fonts.Body.regular", StringComparison.Ordinal));
    }

    private static object Json(string json)
    {
        using var document = JsonDocument.Parse(json);
        return document.RootElement.Clone();
    }
}
