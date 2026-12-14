using System.Globalization;
using System.Text.Json;
using Net.Code.Pdf.Templating;
using Net.Code.Pdf.Templating.Abstractions;
using Net.Code.Pdf.Templating.Assets;
using Net.Code.Pdf.Templating.Models;
using Net.Code.Pdf.Templating.Rendering.Fonts;
using Net.Code.Pdf.Templating.Rendering.Images;
using Net.Code.Pdf.Templating.Rendering.Layout;
using Net.Code.Pdf.Templating.Services;
using UglyToad.PdfPig;

namespace Net.Code.Pdf.UnitTests;

/// <summary>
/// Scenarios of specs/template-formatting/spec.md: placeholder filters, culture, table header and borders, and
/// translatable page numbering. Texts with non-ASCII characters (€, é, £) are rendered with the embedded Lato font,
/// because the standard PDF fonts only write ASCII.
/// </summary>
public sealed class TemplateFormattingTests
{
    private const string LatoFrontMatter = """
        fonts:
          Lato:
            regular: fonts/Lato-Regular.ttf
        theme:
          fontName: Lato
        """;

    [Theory]
    [InlineData("nl-BE", "EUR", "1234.5", "€ 1.234,50")]
    [InlineData("fr-BE", "EUR", "1234.5", "1 234,50 €")]
    [InlineData("en-GB", "GBP", "1234.5", "£1,234.50")]
    [InlineData("en-GB", "EUR", "1234.5", "€1,234.50")]
    public void Currency_UsesTheCultureAndTheCurrencySymbol(string culture, string currency, string amount, string expected)
    {
        var text = RenderLato(culture, $"Total: {{{{ total | currency:{currency} }}}}", $$"""{ "total": {{amount}} }""");

        Assert.Contains($"Total: {expected}", text);
    }

    [Theory]
    [InlineData("fr-BE", "10 février 2026")]
    [InlineData("nl-BE", "10 februari 2026")]
    [InlineData("en-GB", "10 February 2026")]
    public void Date_WithFormat_UsesTheCulturesMonthNames(string culture, string expected)
    {
        var text = RenderLato(culture, "Date: {{ issueDate | date:d MMMM yyyy }}", """{ "issueDate": "2026-02-10" }""");

        Assert.Contains($"Date: {expected}", text);
    }

    [Theory]
    [InlineData("nl-BE")]
    [InlineData("fr-BE")]
    [InlineData("en-GB")]
    public void Date_WithoutFormat_UsesTheCulturesShortDate(string culture)
    {
        var expected = new DateTime(2026, 2, 10).ToString("d", CultureInfo.GetCultureInfo(culture));

        var text = RenderLato(culture, "Date: {{ issueDate | date }}", """{ "issueDate": "2026-02-10T14:30:00" }""");

        Assert.Contains($"Date: {expected}", text);
    }

    [Fact]
    public void Date_WithOffset_IsPrintedAsWritten()
    {
        var text = RenderAscii("Time: {{ at | date:yyyy-MM-dd HH:mm }}", """{ "at": "2026-02-10T23:30:00+05:00" }""");

        Assert.Contains("Time: 2026-02-10 23:30", text);
    }

    [Theory]
    [InlineData("yyyy-MM-dd HH:mm zzz")]
    [InlineData("HH:mm z")]
    [InlineData("HH:mmK")]
    public void Date_OffsetSpecifierWithoutAnOffsetInTheValue_FailsNamingLineAndRecord(string format)
    {
        var template = DocumentTemplate.Parse($"Intro\n\nTime: {{{{ at | date:{format} }}}}", new TemplateOptions { Name = "doc.md" });

        var exception = Assert.Throws<DocumentTemplateException>(() => template.Render(Record("""{ "at": "2026-02-10T23:30:00" }""")));

        Assert.Contains("offset", exception.Message);
        Assert.Contains("'at'", exception.Message);
        Assert.Equal(3, exception.Line);
        Assert.Equal("1", exception.Record);
    }

    [Theory]
    [InlineData("HH:mm 'z'", "Time: 23:30 z")]
    [InlineData("HH:mm \\z", "Time: 23:30 z")]
    public void Date_QuotedOrEscapedZ_IsALiteral(string format, string expected)
    {
        var text = RenderAscii($"Time: {{{{ at | date:\"{format}\" }}}}", """{ "at": "2026-02-10T23:30:00" }""");

        Assert.Contains(expected, text);
    }

    [Fact]
    public void Date_UniversalFullFormat_FailsWhenParsing()
    {
        var exception = Assert.Throws<DocumentTemplateException>(
            () => DocumentTemplate.Parse("Intro\n\nTime: {{ at | date:U }}", new TemplateOptions { Name = "doc.md" }));

        Assert.Contains("format 'U'", exception.Message);
        Assert.Equal(3, exception.Line);
    }

    [Fact]
    public void Date_OffsetSpecifierWithAnOffsetInTheValue_PrintsThatOffset()
    {
        var text = RenderAscii("Time: {{ at | date:yyyy-MM-dd HH:mm zzz }}", """{ "at": "2026-02-10T23:30:00+05:00" }""");

        Assert.Contains("Time: 2026-02-10 23:30 +05:00", text);
    }

    [Theory]
    [InlineData("nl-BE", "1.234,57")]
    [InlineData("en-GB", "1,234.57")]
    public void Number_WithDecimals_UsesTheCulturesSeparators(string culture, string expected)
    {
        var text = RenderLato(culture, "Value: {{ value | number:2 }}", """{ "value": 1234.567 }""");

        Assert.Contains($"Value: {expected}", text);
    }

    [Fact]
    public void Number_InFrenchBelgium_GroupsWithASpace()
    {
        var text = RenderLato("fr-BE", "Value: {{ value | number:2 }}", """{ "value": 1234.5 }""");

        Assert.Contains("Value: 1 234,50", text);
    }

    [Fact]
    public void Number_WithoutDecimals_KeepsTheValuesOwnDecimals()
    {
        var text = RenderAscii("A {{ a | number }} B {{ b | number }}", """{ "a": 3, "b": 1234.50 }""");

        Assert.Contains("A 3 B 1,234.50", text);
    }

    [Fact]
    public void Number_FromANumericString_IsFormatted()
    {
        Assert.Contains("Value: 19.00", RenderAscii("Value: {{ value | number:2 }}", """{ "value": "19" }"""));
    }

    [Fact]
    public void Number_IsReadAsDecimal_WithoutBinaryRounding()
    {
        Assert.Contains("Value: 0.30", RenderAscii("Value: {{ value | number:2 }}", """{ "value": 0.295 }"""));
        Assert.Contains("Value: 1.01", RenderAscii("Value: {{ value | number:2 }}", """{ "value": 1.005 }"""));
    }

    [Theory]
    [InlineData("nl-BE", "0.21", null)]
    [InlineData("fr-BE", "0.21", null)]
    [InlineData("en-GB", "0.21", null)]
    [InlineData("nl-BE", "0.0625", 2)]
    public void Percent_MultipliesByAHundred_InTheCulture(string culture, string value, int? decimals)
    {
        var number = decimal.Parse(value, CultureInfo.InvariantCulture);
        var format = "P" + (decimals ?? 0).ToString(CultureInfo.InvariantCulture);
        var expected = SpacesOnly(number.ToString(format, CultureInfo.GetCultureInfo(culture)));
        var filter = decimals is null ? "percent" : $"percent:{decimals}";

        var text = RenderLato(culture, $"Rate: {{{{ rate | {filter} }}}}", $$"""{ "rate": {{value}} }""");

        Assert.Contains($"Rate: {expected}", text);
        Assert.Contains(decimals is null ? "21" : (culture == "nl-BE" ? "6,25" : "6.25"), expected);
    }

    [Fact]
    public void Percent_WithoutCulture_IsInvariant()
    {
        Assert.Contains("Rate: 21 %", RenderAscii("Rate: {{ rate | percent }}", """{ "rate": 0.21 }"""));
    }

    [Theory]
    [InlineData("""{ "reference": null }""")]
    [InlineData("""{ }""")]
    public void Default_ReplacesAMissingOrNullValue(string record)
    {
        Assert.Contains("Reference: -", RenderAscii("Reference: {{ reference | default:\"-\" }}", record));
    }

    [Fact]
    public void Default_ReplacesAnEmptyText()
    {
        Assert.Contains("Reference: -", RenderAscii("Reference: {{ reference | default:\"-\" }}", """{ "reference": "" }"""));
    }

    [Fact]
    public void Default_KeepsAPresentValue()
    {
        Assert.Contains("Reference: R-7", RenderAscii("Reference: {{ reference | default:\"-\" }}", """{ "reference": "R-7" }"""));
    }

    [Fact]
    public void FormattingFilter_OnAMissingValue_FailsNamingTheField()
    {
        var template = DocumentTemplate.Parse("Intro\n\nTotal: {{ total | number:2 }}\n", new TemplateOptions { Name = "doc.md" });

        var exception = Assert.Throws<DocumentTemplateException>(() => template.Render(new { other = 1 }));

        Assert.Contains("total", exception.Message);
        Assert.Contains("'doc.md' at line 3", exception.Message);
    }

    [Theory]
    [InlineData("number:2", """{ "total": "abc" }""", "Filter 'number'")]
    [InlineData("currency:EUR", """{ "total": true }""", "Filter 'currency'")]
    [InlineData("percent", """{ "total": { "a": 1 } }""", "Filter 'percent'")]
    [InlineData("date", """{ "total": 20260210 }""", "Filter 'date'")]
    [InlineData("date", """{ "total": "10/02/2026" }""", "Filter 'date'")]
    public void Filter_OnAValueOfTheWrongType_FailsNamingTheFilterFieldAndLine(string filter, string record, string expected)
    {
        var template = DocumentTemplate.Parse($"Intro\n\nTotal: {{{{ total | {filter} }}}}\n", new TemplateOptions { Name = "doc.md" });
        using var json = JsonDocument.Parse(record);

        var exception = Assert.Throws<DocumentTemplateException>(() => template.Render(json.RootElement));

        Assert.Contains(expected, exception.Message);
        Assert.Contains("field 'total'", exception.Message);
        Assert.Contains("'doc.md' at line 3", exception.Message);
        Assert.Contains("record 1", exception.Message);
    }

    [Fact]
    public void UnknownFilter_FailsAtParseTime_NamingTheFilterAndLine()
    {
        var exception = Assert.Throws<DocumentTemplateException>(
            () => DocumentTemplate.Parse("Intro\n\nTotal: {{ total | money }}\n", new TemplateOptions { Name = "doc.md" }));

        Assert.Contains("money", exception.Message);
        Assert.Contains("line 3", exception.Message);
        Assert.Equal(3, exception.Line);
    }

    [Theory]
    [InlineData("currency")]
    [InlineData("currency:EURO")]
    [InlineData("number:x")]
    [InlineData("number:-1")]
    [InlineData("percent:16")]
    [InlineData("default")]
    [InlineData("")]
    public void InvalidFilterArgument_FailsAtParseTime(string filter)
    {
        var exception = Assert.Throws<DocumentTemplateException>(
            () => DocumentTemplate.Parse($"Total: {{{{ total | {filter} }}}}", new TemplateOptions { Name = "doc.md" }));

        Assert.Contains("line 1", exception.Message);
    }

    [Fact]
    public void Filters_WorkInTableCellsAndTheDocumentTitle()
    {
        const string template = """
            ---
            documentTitle: "Invoice {{ total | number:2 }}"
            ---

            :::table rowsFrom=lines
            columns:
              - header: "Item"
              - header: "Amount"
            cells:
              - "{{ description }}"
              - "{{ amount | number:2 }}"
            :::
            """;

        var bytes = DocumentTemplate.Parse(template).Render(new
        {
            total = 1234.5m,
            lines = new[] { new { description = "Widget", amount = 7m } }
        });

        using var pdf = PdfDocument.Open(bytes);
        Assert.Equal("Invoice 1,234.50", pdf.Information.Title);
        Assert.Contains("7.00", Words(pdf));
    }

    [Fact]
    public void NoCultureDeclared_NumberUsesTheInvariantCulture()
    {
        var template = DocumentTemplate.Parse("Total: {{ total | number:2 }}");

        Assert.Same(CultureInfo.InvariantCulture, template.Culture);
        Assert.Contains("Total: 19.00", Text(template.Render(new { total = 19 })));
    }

    [Fact]
    public void NoCultureDeclared_RawValuesPrintAsBefore()
    {
        var text = RenderAscii("Price {{ price }} on {{ date }}", """{ "price": 19.00, "date": "2026-02-10" }""");

        Assert.Contains("Price 19.00 on 2026-02-10", text);
    }

    [Fact]
    public void FrontMatterCulture_IsUsed()
    {
        Assert.Contains("Total: 1.234,50", RenderLato("nl-BE", "Total: {{ total | number:2 }}", """{ "total": 1234.5 }"""));
    }

    [Fact]
    public void SettingsCulture_OverridesTheFrontMatterCulture()
    {
        var template = LatoTemplate("nl-BE", "Date: {{ issueDate | date:d MMMM yyyy }} Total: {{ total | currency:EUR }}");
        var record = new { issueDate = "2026-02-10", total = 1234.5m };

        var dutch = Text(template.Render(record));
        var french = Text(template.Render(record, new RenderSettings { Culture = CultureInfo.GetCultureInfo("fr-BE") }));

        Assert.Contains("Date: 10 februari 2026 Total: € 1.234,50", dutch);
        Assert.Contains("Date: 10 février 2026 Total: 1 234,50 €", french);
    }

    [Fact]
    public void Currency_WithACustomisedCulture_DoesNotLeakIntoLaterRendersWithTheStockCulture()
    {
        var template = DocumentTemplate.Parse("Total: {{ total | currency:USD }}");
        var record = new { total = 5m };
        var custom = (CultureInfo)CultureInfo.GetCultureInfo("en-US").Clone();
        custom.NumberFormat.CurrencySymbol = "USD$";
        custom.NumberFormat.CurrencyDecimalDigits = 0;

        var customised = Text(template.Render(record, new RenderSettings { Culture = custom }));
        var stock = Text(template.Render(record, new RenderSettings { Culture = CultureInfo.GetCultureInfo("en-US") }));
        var customisedAgain = Text(template.Render(record, new RenderSettings { Culture = custom }));

        Assert.Contains("Total: USD$5", customised);
        Assert.Contains("Total: $5.00", stock);
        Assert.Contains("Total: USD$5", customisedAgain);
        Assert.DoesNotContain("USD$5.", customisedAgain);
    }

    [Fact]
    public void SettingsCulture_AppliesToATemplateWithoutCulture()
    {
        var template = DocumentTemplate.Parse("Total: {{ total | number:2 }}");

        var text = Text(template.Render(new { total = 1234.5m }, new RenderSettings { Culture = CultureInfo.GetCultureInfo("en-GB") }));

        Assert.Contains("Total: 1,234.50", text);
    }

    [Theory]
    [InlineData("culture: xx-NOPE")]
    [InlineData("culture: \"\"")]
    public void UnknownCulture_FailsAtParseTime(string line)
    {
        var exception = Assert.Throws<DocumentTemplateException>(
            () => DocumentTemplate.Parse($"---\n{line}\n---\n\nHello", new TemplateOptions { Name = "doc.md" }));

        Assert.Contains("culture", exception.Message);
        Assert.Contains("line 2", exception.Message);
    }

    [Fact]
    public void TotalsBlock_HeaderFalseBordersNone_HasNoHeaderRowAndNoBorders()
    {
        const string template = """
            :::table rowsFrom=totals header=false borders=none
            columns:
              - widthCm: 4
              - widthCm: 3
                align: right
            cells:
              - "{{ label }}"
              - "{{ amount | number:2 }}"
            :::
            """;
        var record = Record("""
            { "totals": [
                { "label": "Subtotal", "amount": 100 },
                { "label": "VAT", "amount": 21 },
                { "label": "Total", "amount": 121 } ] }
            """);

        var layout = Layout(template, record);

        var page = Assert.Single(layout.Pages);
        Assert.Empty(page.Items.OfType<LineItem>());
        Assert.Empty(page.Items.OfType<RectangleItem>());
        var texts = page.Items.OfType<TextRun>().Where(run => run.Color != RgbColor.Gray).Select(run => run.Text);
        Assert.Equal(["Subtotal", "100.00", "VAT", "21.00", "Total", "121.00"], texts);

        var words = Words(DocumentTemplate.Parse(template).Render(record));
        Assert.Equal(["Subtotal", "100.00", "VAT", "21.00", "Total", "121.00"], words[..6]);
    }

    [Fact]
    public void Table_BordersRows_DrawsRulesBetweenRowsWithoutCellBoxes()
    {
        const string template = """
            :::table rowsFrom=rows borders=rows
            columns:
              - header: "A"
              - header: "B"
            cells:
              - "{{ a }}"
              - "{{ b }}"
            :::
            """;

        var layout = Layout(template, Record("""{ "rows": [ { "a": "1", "b": "2" }, { "a": "3", "b": "4" } ] }"""));

        var items = Assert.Single(layout.Pages).Items;
        Assert.DoesNotContain(items.OfType<RectangleItem>(), rect => rect.Stroke is not null);
        Assert.Equal(4, items.OfType<LineItem>().Count()); // above the header, under the header and under each row
        Assert.Contains(items.OfType<TextRun>(), run => run.Text == "A" && run.Color == RgbColor.White);
    }

    [Fact]
    public void Table_DefaultBorders_IsAGrid()
    {
        const string template = """
            :::table rowsFrom=rows
            columns:
              - header: "A"
              - header: "B"
            cells:
              - "{{ a }}"
              - "{{ b }}"
            :::
            """;

        var layout = Layout(template, Record("""{ "rows": [ { "a": "1", "b": "2" } ] }"""));

        var items = Assert.Single(layout.Pages).Items;
        Assert.Equal(4, items.OfType<RectangleItem>().Count(rect => rect.Stroke is not null));
        Assert.Empty(items.OfType<LineItem>());
    }

    [Fact]
    public void Table_HeaderFalse_ParsesIntoTheModel_AndColumnHeadersAreOptional()
    {
        var bound = Bind(
            ":::table rowsFrom=rows header=false borders=rows\ncolumns:\n  - align: right\ncells:\n  - \"{{ a }}\"\n:::\n",
            Record("""{ "rows": [ { "a": "1" } ] }"""));

        var table = Assert.Single(bound.Spec.Blocks);
        Assert.False(table.HeaderRow);
        Assert.Equal("rows", table.Borders);
    }

    [Theory]
    [InlineData("header=maybe")]
    [InlineData("borders=dotted")]
    public void Table_InvalidOption_Fails(string option)
    {
        var template = $":::table rowsFrom=rows {option}\ncolumns:\n  - header: \"A\"\ncells:\n  - \"{{{{ a }}}}\"\n:::\n";

        var exception = Catch(() => DocumentTemplate.Parse(template, new TemplateOptions { Name = "doc.md" })
            .Render(new { rows = new[] { new { a = "1" } } }));

        Assert.NotNull(exception);
        Assert.Contains("line 1", exception.Message);
    }

    [Fact]
    public void Table_WithHeaderRow_RequiresColumnHeaders()
    {
        var template = ":::table rowsFrom=rows\ncolumns:\n  - align: right\ncells:\n  - \"{{ a }}\"\n:::\n";

        var exception = Catch(() => DocumentTemplate.Parse(template).Render(new { rows = new[] { new { a = "1" } } }));

        Assert.NotNull(exception);
        Assert.Contains("header", exception.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void DutchPageNumbering_ReadsPaginaXVanY()
    {
        const string template = """
            ---
            theme:
              pageNumberText: "Pagina {page} van {pages}"
            ---

            One

            :::pagebreak
            :::

            Two
            """;

        using var pdf = PdfDocument.Open(DocumentTemplate.Parse(template).Render(new { }));

        Assert.Equal(2, pdf.NumberOfPages);
        Assert.Contains("Pagina 1 van 2", string.Join(' ', pdf.GetPage(1).GetWords().Select(word => word.Text)));
        Assert.Contains("Pagina 2 van 2", string.Join(' ', pdf.GetPage(2).GetWords().Select(word => word.Text)));
    }

    [Fact]
    public void PageNumbering_DefaultsToPageSlashPages()
    {
        using var pdf = PdfDocument.Open(DocumentTemplate.Parse("One").Render(new { }));

        Assert.Contains("1 / 1", string.Join(' ', pdf.GetPage(1).GetWords().Select(word => word.Text)));
    }

    [Fact]
    public void PageNumbering_EmptyText_HidesThePageNumber()
    {
        var document = Layout("---\ntheme:\n  pageNumberText: \"\"\n---\n\nOne", Record("{}"));

        Assert.DoesNotContain(document.Pages[0].Items.OfType<TextRun>(), run => run.Text.Contains('/', StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("Page {page} of {pages}", 2, 5, "Page 2 of 5")]
    [InlineData("{page}", 3, 4, "3")]
    [InlineData("Total {pages}", 1, 4, "Total 4")]
    public void FormatPageNumber_ReplacesBothTokens(string text, int page, int pages, string expected)
    {
        Assert.Equal(expected, LayoutEngine.FormatPageNumber(text, page, pages));
    }

    private static string RenderAscii(string body, string record)
    {
        return Text(DocumentTemplate.Parse(body).Render(Record(record)));
    }

    private static string RenderLato(string culture, string body, string record)
    {
        return Text(LatoTemplate(culture, body).Render(Record(record)));
    }

    private static DocumentTemplate LatoTemplate(string culture, string body)
    {
        return DocumentTemplate.Parse(
            $"---\nculture: {culture}\n{LatoFrontMatter}\n---\n\n{body}\n",
            new TemplateOptions { Name = "formatting.md", Assets = LatoAssets.Value });
    }

    private static readonly Lazy<IAssetProvider> LatoAssets = new(() =>
        new EmbeddedResourceAssetProvider(typeof(TemplateFormattingTests).Assembly, "Net.Code.Pdf.UnitTests.Resources"));

    private static JsonElement Record(string json)
    {
        using var document = JsonDocument.Parse(json);
        return document.RootElement.Clone();
    }

    private static Exception? Catch(Action action) => Xunit.Record.Exception(action);

    private static BoundDocument Bind(string template, JsonElement record)
    {
        var compiler = new MarkdownTemplateDocumentCompiler(template, "doc.md");
        return compiler.Bind(record, new RecordReference(0, null), CultureInfo.InvariantCulture);
    }

    private static LaidOutDocument Layout(string template, JsonElement record)
    {
        return LayoutEngine.Layout(Bind(template, record).Spec, new FixedResources());
    }

    private static string Text(byte[] pdf)
    {
        using var document = PdfDocument.Open(pdf);
        return SpacesOnly(string.Join("\n", document.GetPages().Select(page => page.Text)));
    }

    private static string[] Words(byte[] pdf)
    {
        using var document = PdfDocument.Open(pdf);
        return Words(document);
    }

    private static string[] Words(PdfDocument document)
    {
        return [.. document.GetPages().SelectMany(page => page.GetWords()).Select(word => word.Text)];
    }

    // Culture data may use no-break spaces (or narrow ones, which the formatter turns into no-break spaces).
    private static string SpacesOnly(string text) => text.Replace(' ', ' ').Replace(' ', ' ');

    private sealed class FixedResources : ILayoutResources
    {
        public IFontMetrics GetFont(FontStyle style) => new FixedFont();

        public ImageInfo GetImage(string imagePath) => new(ImageFormat.Png, 10, 10, 3);
    }

    private sealed class FixedFont : IFontMetrics
    {
        public string DisplayName => "Fixed";

        public double Ascent => 0.8;

        public double Descent => -0.2;

        public double LineGap => 0;

        public bool CanRender(int codePoint) => true;

        public double GetAdvanceWidth(int codePoint) => 0.5;
    }
}
