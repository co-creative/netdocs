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

    [Test]
    [Arguments("nl-BE", "EUR", "1234.5", "€ 1.234,50")]
    [Arguments("fr-BE", "EUR", "1234.5", "1 234,50 €")]
    [Arguments("en-GB", "GBP", "1234.5", "£1,234.50")]
    [Arguments("en-GB", "EUR", "1234.5", "€1,234.50")]
    public async Task Currency_UsesTheCultureAndTheCurrencySymbol(string culture, string currency, string amount, string expected)
    {
        var text = RenderLato(culture, $"Total: {{{{ total | currency:{currency} }}}}", $$"""{ "total": {{amount}} }""");

        await Assert.That(text).Contains($"Total: {expected}");
    }

    [Test]
    [Arguments("fr-BE", "10 février 2026")]
    [Arguments("nl-BE", "10 februari 2026")]
    [Arguments("en-GB", "10 February 2026")]
    public async Task Date_WithFormat_UsesTheCulturesMonthNames(string culture, string expected)
    {
        var text = RenderLato(culture, "Date: {{ issueDate | date:d MMMM yyyy }}", """{ "issueDate": "2026-02-10" }""");

        await Assert.That(text).Contains($"Date: {expected}");
    }

    [Test]
    [Arguments("nl-BE")]
    [Arguments("fr-BE")]
    [Arguments("en-GB")]
    public async Task Date_WithoutFormat_UsesTheCulturesShortDate(string culture)
    {
        var expected = new DateTime(2026, 2, 10).ToString("d", CultureInfo.GetCultureInfo(culture));

        var text = RenderLato(culture, "Date: {{ issueDate | date }}", """{ "issueDate": "2026-02-10T14:30:00" }""");

        await Assert.That(text).Contains($"Date: {expected}");
    }

    [Test]
    public async Task Date_WithOffset_IsPrintedAsWritten()
    {
        var text = RenderAscii("Time: {{ at | date:yyyy-MM-dd HH:mm }}", """{ "at": "2026-02-10T23:30:00+05:00" }""");

        await Assert.That(text).Contains("Time: 2026-02-10 23:30");
    }

    [Test]
    [Arguments("yyyy-MM-dd HH:mm zzz")]
    [Arguments("HH:mm z")]
    [Arguments("HH:mmK")]
    public async Task Date_OffsetSpecifierWithoutAnOffsetInTheValue_FailsNamingLineAndRecord(string format)
    {
        var template = DocumentTemplate.Parse($"Intro\n\nTime: {{{{ at | date:{format} }}}}", new TemplateOptions { Name = "doc.md" });

        var exception = Assert.ThrowsExactly<DocumentTemplateException>(() => template.Render(Record("""{ "at": "2026-02-10T23:30:00" }""")));

        await Assert.That(exception.Message).Contains("offset");
        await Assert.That(exception.Message).Contains("'at'");
        await Assert.That(exception.Line).IsEqualTo(3);
        await Assert.That(exception.Record).IsEqualTo("1");
    }

    [Test]
    [Arguments("HH:mm 'z'", "Time: 23:30 z")]
    [Arguments("HH:mm \\z", "Time: 23:30 z")]
    public async Task Date_QuotedOrEscapedZ_IsALiteral(string format, string expected)
    {
        var text = RenderAscii($"Time: {{{{ at | date:\"{format}\" }}}}", """{ "at": "2026-02-10T23:30:00" }""");

        await Assert.That(text).Contains(expected);
    }

    [Test]
    public async Task Date_UniversalFullFormat_FailsWhenParsing()
    {
        var exception = Assert.ThrowsExactly<DocumentTemplateException>(() => DocumentTemplate.Parse("Intro\n\nTime: {{ at | date:U }}", new TemplateOptions { Name = "doc.md" }));

        await Assert.That(exception.Message).Contains("format 'U'");
        await Assert.That(exception.Line).IsEqualTo(3);
    }

    [Test]
    public async Task Date_OffsetSpecifierWithAnOffsetInTheValue_PrintsThatOffset()
    {
        var text = RenderAscii("Time: {{ at | date:yyyy-MM-dd HH:mm zzz }}", """{ "at": "2026-02-10T23:30:00+05:00" }""");

        await Assert.That(text).Contains("Time: 2026-02-10 23:30 +05:00");
    }

    [Test]
    [Arguments("nl-BE", "1.234,57")]
    [Arguments("en-GB", "1,234.57")]
    public async Task Number_WithDecimals_UsesTheCulturesSeparators(string culture, string expected)
    {
        var text = RenderLato(culture, "Value: {{ value | number:2 }}", """{ "value": 1234.567 }""");

        await Assert.That(text).Contains($"Value: {expected}");
    }

    [Test]
    public async Task Number_InFrenchBelgium_GroupsWithASpace()
    {
        var text = RenderLato("fr-BE", "Value: {{ value | number:2 }}", """{ "value": 1234.5 }""");

        await Assert.That(text).Contains("Value: 1 234,50");
    }

    [Test]
    public async Task Number_WithoutDecimals_KeepsTheValuesOwnDecimals()
    {
        var text = RenderAscii("A {{ a | number }} B {{ b | number }}", """{ "a": 3, "b": 1234.50 }""");

        await Assert.That(text).Contains("A 3 B 1,234.50");
    }

    [Test]
    public async Task Number_FromANumericString_IsFormatted()
    {
        await Assert.That(RenderAscii("Value: {{ value | number:2 }}", """{ "value": "19" }""")).Contains("Value: 19.00");
    }

    [Test]
    public async Task Number_IsReadAsDecimal_WithoutBinaryRounding()
    {
        await Assert.That(RenderAscii("Value: {{ value | number:2 }}", """{ "value": 0.295 }""")).Contains("Value: 0.30");
        await Assert.That(RenderAscii("Value: {{ value | number:2 }}", """{ "value": 1.005 }""")).Contains("Value: 1.01");
    }

    [Test]
    [Arguments("nl-BE", "0.21", null)]
    [Arguments("fr-BE", "0.21", null)]
    [Arguments("en-GB", "0.21", null)]
    [Arguments("nl-BE", "0.0625", 2)]
    public async Task Percent_MultipliesByAHundred_InTheCulture(string culture, string value, int? decimals)
    {
        var number = decimal.Parse(value, CultureInfo.InvariantCulture);
        var format = "P" + (decimals ?? 0).ToString(CultureInfo.InvariantCulture);
        var expected = SpacesOnly(number.ToString(format, CultureInfo.GetCultureInfo(culture)));
        var filter = decimals is null ? "percent" : $"percent:{decimals}";

        var text = RenderLato(culture, $"Rate: {{{{ rate | {filter} }}}}", $$"""{ "rate": {{value}} }""");

        await Assert.That(text).Contains($"Rate: {expected}");
        await Assert.That(expected).Contains(decimals is null ? "21" : (culture == "nl-BE" ? "6,25" : "6.25"));
    }

    [Test]
    public async Task Percent_WithoutCulture_IsInvariant()
    {
        await Assert.That(RenderAscii("Rate: {{ rate | percent }}", """{ "rate": 0.21 }""")).Contains("Rate: 21 %");
    }

    [Test]
    [Arguments("""{ "reference": null }""")]
    [Arguments("""{ }""")]
    public async Task Default_ReplacesAMissingOrNullValue(string record)
    {
        await Assert.That(RenderAscii("Reference: {{ reference | default:\"-\" }}", record)).Contains("Reference: -");
    }

    [Test]
    public async Task Default_ReplacesAnEmptyText()
    {
        await Assert.That(RenderAscii("Reference: {{ reference | default:\"-\" }}", """{ "reference": "" }""")).Contains("Reference: -");
    }

    [Test]
    public async Task Default_KeepsAPresentValue()
    {
        await Assert.That(RenderAscii("Reference: {{ reference | default:\"-\" }}", """{ "reference": "R-7" }""")).Contains("Reference: R-7");
    }

    [Test]
    public async Task FormattingFilter_OnAMissingValue_FailsNamingTheField()
    {
        var template = DocumentTemplate.Parse("Intro\n\nTotal: {{ total | number:2 }}\n", new TemplateOptions { Name = "doc.md" });

        var exception = Assert.ThrowsExactly<DocumentTemplateException>(() => template.Render(new { other = 1 }));

        await Assert.That(exception.Message).Contains("total");
        await Assert.That(exception.Message).Contains("'doc.md' at line 3");
    }

    [Test]
    [Arguments("number:2", """{ "total": "abc" }""", "Filter 'number'")]
    [Arguments("currency:EUR", """{ "total": true }""", "Filter 'currency'")]
    [Arguments("percent", """{ "total": { "a": 1 } }""", "Filter 'percent'")]
    [Arguments("date", """{ "total": 20260210 }""", "Filter 'date'")]
    [Arguments("date", """{ "total": "10/02/2026" }""", "Filter 'date'")]
    public async Task Filter_OnAValueOfTheWrongType_FailsNamingTheFilterFieldAndLine(string filter, string record, string expected)
    {
        var template = DocumentTemplate.Parse($"Intro\n\nTotal: {{{{ total | {filter} }}}}\n", new TemplateOptions { Name = "doc.md" });
        using var json = JsonDocument.Parse(record);

        var exception = Assert.ThrowsExactly<DocumentTemplateException>(() => template.Render(json.RootElement));

        await Assert.That(exception.Message).Contains(expected);
        await Assert.That(exception.Message).Contains("field 'total'");
        await Assert.That(exception.Message).Contains("'doc.md' at line 3");
        await Assert.That(exception.Message).Contains("record 1");
    }

    [Test]
    public async Task UnknownFilter_FailsAtParseTime_NamingTheFilterAndLine()
    {
        var exception = Assert.ThrowsExactly<DocumentTemplateException>(() => DocumentTemplate.Parse("Intro\n\nTotal: {{ total | money }}\n", new TemplateOptions { Name = "doc.md" }));

        await Assert.That(exception.Message).Contains("money");
        await Assert.That(exception.Message).Contains("line 3");
        await Assert.That(exception.Line).IsEqualTo(3);
    }

    [Test]
    [Arguments("currency")]
    [Arguments("currency:EURO")]
    [Arguments("number:x")]
    [Arguments("number:-1")]
    [Arguments("percent:16")]
    [Arguments("default")]
    [Arguments("")]
    public async Task InvalidFilterArgument_FailsAtParseTime(string filter)
    {
        var exception = Assert.ThrowsExactly<DocumentTemplateException>(() => DocumentTemplate.Parse($"Total: {{{{ total | {filter} }}}}", new TemplateOptions { Name = "doc.md" }));

        await Assert.That(exception.Message).Contains("line 1");
    }

    [Test]
    public async Task Filters_WorkInTableCellsAndTheDocumentTitle()
    {
        const string template = """
            ---
            documentTitle: "Invoice {{ total | number:2 }}"
            ---

            :::table rowsFrom=lines
            | Item | Amount |
            |---|---|
            | {{ description }} | {{ amount | number:2 }} |
            :::
            """;

        var bytes = DocumentTemplate.Parse(template).Render(new
        {
            total = 1234.5m,
            lines = new[] { new { description = "Widget", amount = 7m } }
        });

        using var pdf = PdfDocument.Open(bytes);
        await Assert.That(pdf.Information.Title).IsEqualTo("Invoice 1,234.50");
        await Assert.That(Words(pdf)).Contains("7.00");
    }

    [Test]
    public async Task NoCultureDeclared_NumberUsesTheInvariantCulture()
    {
        var template = DocumentTemplate.Parse("Total: {{ total | number:2 }}");

        await Assert.That(template.Culture).IsSameReferenceAs(CultureInfo.InvariantCulture);
        await Assert.That(Text(template.Render(new { total = 19 }))).Contains("Total: 19.00");
    }

    [Test]
    public async Task NoCultureDeclared_RawValuesPrintAsBefore()
    {
        var text = RenderAscii("Price {{ price }} on {{ date }}", """{ "price": 19.00, "date": "2026-02-10" }""");

        await Assert.That(text).Contains("Price 19.00 on 2026-02-10");
    }

    [Test]
    public async Task FrontMatterCulture_IsUsed()
    {
        await Assert.That(RenderLato("nl-BE", "Total: {{ total | number:2 }}", """{ "total": 1234.5 }""")).Contains("Total: 1.234,50");
    }

    [Test]
    public async Task SettingsCulture_OverridesTheFrontMatterCulture()
    {
        var template = LatoTemplate("nl-BE", "Date: {{ issueDate | date:d MMMM yyyy }} Total: {{ total | currency:EUR }}");
        var record = new { issueDate = "2026-02-10", total = 1234.5m };

        var dutch = Text(template.Render(record));
        var french = Text(template.Render(record, new RenderSettings { Culture = CultureInfo.GetCultureInfo("fr-BE") }));

        await Assert.That(dutch).Contains("Date: 10 februari 2026 Total: € 1.234,50");
        await Assert.That(french).Contains("Date: 10 février 2026 Total: 1 234,50 €");
    }

    [Test]
    public async Task Currency_WithACustomisedCulture_DoesNotLeakIntoLaterRendersWithTheStockCulture()
    {
        var template = DocumentTemplate.Parse("Total: {{ total | currency:USD }}");
        var record = new { total = 5m };
        var custom = (CultureInfo)CultureInfo.GetCultureInfo("en-US").Clone();
        custom.NumberFormat.CurrencySymbol = "USD$";
        custom.NumberFormat.CurrencyDecimalDigits = 0;

        var customised = Text(template.Render(record, new RenderSettings { Culture = custom }));
        var stock = Text(template.Render(record, new RenderSettings { Culture = CultureInfo.GetCultureInfo("en-US") }));
        var customisedAgain = Text(template.Render(record, new RenderSettings { Culture = custom }));

        await Assert.That(customised).Contains("Total: USD$5");
        await Assert.That(stock).Contains("Total: $5.00");
        await Assert.That(customisedAgain).Contains("Total: USD$5");
        await Assert.That(customisedAgain).DoesNotContain("USD$5.");
    }

    [Test]
    public async Task SettingsCulture_AppliesToATemplateWithoutCulture()
    {
        var template = DocumentTemplate.Parse("Total: {{ total | number:2 }}");

        var text = Text(template.Render(new { total = 1234.5m }, new RenderSettings { Culture = CultureInfo.GetCultureInfo("en-GB") }));

        await Assert.That(text).Contains("Total: 1,234.50");
    }

    [Test]
    [Arguments("culture: xx-NOPE")]
    [Arguments("culture: \"\"")]
    public async Task UnknownCulture_FailsAtParseTime(string line)
    {
        var exception = Assert.ThrowsExactly<DocumentTemplateException>(() => DocumentTemplate.Parse($"---\n{line}\n---\n\nHello", new TemplateOptions { Name = "doc.md" }));

        await Assert.That(exception.Message).Contains("culture");
        await Assert.That(exception.Message).Contains("line 2");
    }

    [Test]
    public async Task TotalsBlock_HeaderFalseBordersNone_HasNoHeaderRowAndNoBorders()
    {
        const string template = """
            :::table rowsFrom=totals header=false borders=none widths="4 3"
            |  |  |
            |---|---:|
            | {{ label }} | {{ amount | number:2 }} |
            :::
            """;
        var record = Record("""
            { "totals": [
                { "label": "Subtotal", "amount": 100 },
                { "label": "VAT", "amount": 21 },
                { "label": "Total", "amount": 121 } ] }
            """);

        var layout = Layout(template, record);

        var page = await Assert.That(layout.Pages).HasSingleItem();
        await Assert.That(page.Items.OfType<LineItem>()).IsEmpty();
        await Assert.That(page.Items.OfType<RectangleItem>()).IsEmpty();
        var texts = page.Items.OfType<TextRun>().Where(run => run.Color != RgbColor.Gray).Select(run => run.Text);
        await Assert.That(texts).IsEquivalentTo(["Subtotal", "100.00", "VAT", "21.00", "Total", "121.00"], CollectionOrdering.Matching);

        var words = Words(DocumentTemplate.Parse(template).Render(record));
        await Assert.That(words[..6]).IsEquivalentTo(["Subtotal", "100.00", "VAT", "21.00", "Total", "121.00"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task Table_BordersRows_DrawsRulesBetweenRowsWithoutCellBoxes()
    {
        const string template = """
            :::table rowsFrom=rows borders=rows
            | A | B |
            |---|---|
            | {{ a }} | {{ b }} |
            :::
            """;

        var layout = Layout(template, Record("""{ "rows": [ { "a": "1", "b": "2" }, { "a": "3", "b": "4" } ] }"""));

        var items = (await Assert.That(layout.Pages).HasSingleItem()).Items;
        await Assert.That(items.OfType<RectangleItem>()).DoesNotContain(rect => rect.Stroke is not null);
        await Assert.That(items.OfType<LineItem>().Count()).IsEqualTo(4); // above the header, under the header and under each row
        await Assert.That(items.OfType<TextRun>()).Contains(run => run.Text == "A" && run.Color == RgbColor.White);
    }

    [Test]
    public async Task Table_DefaultBorders_IsAGrid()
    {
        const string template = """
            :::table rowsFrom=rows
            | A | B |
            |---|---|
            | {{ a }} | {{ b }} |
            :::
            """;

        var layout = Layout(template, Record("""{ "rows": [ { "a": "1", "b": "2" } ] }"""));

        var items = (await Assert.That(layout.Pages).HasSingleItem()).Items;
        await Assert.That(items.OfType<RectangleItem>().Count(rect => rect.Stroke is not null)).IsEqualTo(4);
        await Assert.That(items.OfType<LineItem>()).IsEmpty();
    }

    [Test]
    public async Task Table_HeaderFalse_ParsesIntoTheModel_AndColumnHeadersAreOptional()
    {
        var bound = Bind(
            ":::table rowsFrom=rows header=false borders=rows\n|  |\n|---:|\n| {{ a }} |\n:::\n",
            Record("""{ "rows": [ { "a": "1" } ] }"""));

        var table = await Assert.That(bound.Spec.Blocks).HasSingleItem();
        await Assert.That(table.HeaderRow).IsFalse();
        await Assert.That(table.Borders).IsEqualTo("rows");
    }

    [Test]
    [Arguments("header=maybe")]
    [Arguments("borders=dotted")]
    public async Task Table_InvalidOption_Fails(string option)
    {
        var template = $":::table rowsFrom=rows {option}\n| A |\n|---|\n| {{{{ a }}}} |\n:::\n";

        var exception = Catch(() => DocumentTemplate.Parse(template, new TemplateOptions { Name = "doc.md" })
            .Render(new { rows = new[] { new { a = "1" } } }));

        Assert.NotNull(exception);
        await Assert.That(exception.Message).Contains("line 1");
    }

    [Test]
    public async Task Table_WithHeaderRow_RequiresColumnHeaders()
    {
        var template = ":::table rowsFrom=rows\n|  |\n|---:|\n| {{ a }} |\n:::\n";

        var exception = Catch(() => DocumentTemplate.Parse(template).Render(new { rows = new[] { new { a = "1" } } }));

        Assert.NotNull(exception);
        await Assert.That(exception.Message).Contains("header", StringComparison.OrdinalIgnoreCase);
    }

    [Test]
    public async Task DutchPageNumbering_ReadsPaginaXVanY()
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

        await Assert.That(pdf.NumberOfPages).IsEqualTo(2);
        await Assert.That(string.Join(' ', pdf.GetPage(1).GetWords().Select(word => word.Text))).Contains("Pagina 1 van 2");
        await Assert.That(string.Join(' ', pdf.GetPage(2).GetWords().Select(word => word.Text))).Contains("Pagina 2 van 2");
    }

    [Test]
    public async Task PageNumbering_DefaultsToPageSlashPages()
    {
        using var pdf = PdfDocument.Open(DocumentTemplate.Parse("One").Render(new { }));

        await Assert.That(string.Join(' ', pdf.GetPage(1).GetWords().Select(word => word.Text))).Contains("1 / 1");
    }

    [Test]
    public async Task PageNumbering_EmptyText_HidesThePageNumber()
    {
        var document = Layout("---\ntheme:\n  pageNumberText: \"\"\n---\n\nOne", Record("{}"));

        await Assert.That(document.Pages[0].Items.OfType<TextRun>()).DoesNotContain(run => run.Text.Contains('/', StringComparison.Ordinal));
    }

    [Test]
    [Arguments("Page {page} of {pages}", 2, 5, "Page 2 of 5")]
    [Arguments("{page}", 3, 4, "3")]
    [Arguments("Total {pages}", 1, 4, "Total 4")]
    public async Task FormatPageNumber_ReplacesBothTokens(string text, int page, int pages, string expected)
    {
        await Assert.That(LayoutEngine.FormatPageNumber(text, page, pages)).IsEqualTo(expected);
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

    private static Exception? Catch(Action action)
    {
        try
        {
            action();
            return null;
        }
        catch (Exception e)
        {
            return e;
        }
    }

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
