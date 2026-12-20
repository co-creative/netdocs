using Net.Code.Pdf.Playground;
using Net.Code.Pdf.Templating;
using Net.Code.Pdf.Templating.Abstractions;
using Net.Code.Pdf.Templating.LanguageService;

namespace Net.Code.Pdf.UnitTests;

/// <summary>
/// The playground's language service (openspec/changes/playground-editor): diagnostics with lines for the template
/// and the data, the completion context on half-typed text, completions, and the snippet catalogue.
/// </summary>
public sealed class TemplateLanguageServiceTests
{
    private const string Cursor = "|^|";

    // ---- 1.1 Diagnose ----

    [Fact]
    public void Diagnose_ValidTemplateAndData_GivesNothing()
    {
        var diagnostics = new TemplateLanguageService().Diagnose("# Hello {{ name }}\n", """[{ "name": "World" }]""");

        Assert.Empty(diagnostics);
    }

    [Fact]
    public void Diagnose_MisspeltDirectiveAttribute_MarksItsLine_AndSuggestsTheName()
    {
        const string template = "# Quote\n\n:::table rowsfrom=lines\n| A |\n|---|\n| {{ a }} |\n:::\n";

        var diagnostic = Assert.Single(new TemplateLanguageService().Diagnose(template, null));

        Assert.Equal(DiagnosticTarget.Template, diagnostic.Target);
        Assert.Equal(DiagnosticSeverity.Error, diagnostic.Severity);
        Assert.Equal(EditorDiagnostic.TemplateError, diagnostic.Code);
        Assert.Equal(3, diagnostic.Line);
        Assert.Contains("Did you mean 'rowsFrom'?", diagnostic.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("failed", diagnostic.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Diagnose_SeveralErrors_GivesEachAtItsOwnLine()
    {
        const string template = "---\npage:\n  size: B5\ntheme:\n  accentColor: blue-ish\n---\n# Quote\n";

        var diagnostics = new TemplateLanguageService().Diagnose(template, null);

        Assert.Equal(2, diagnostics.Count);
        Assert.All(diagnostics, diagnostic => Assert.Equal(DiagnosticSeverity.Error, diagnostic.Severity));
        Assert.Contains(diagnostics, diagnostic => diagnostic.Line == 3 && diagnostic.Message.Contains("page.size", StringComparison.Ordinal));
        Assert.Contains(diagnostics, diagnostic => diagnostic.Line == 5 && diagnostic.Message.Contains("accentColor", StringComparison.Ordinal));
    }

    [Fact]
    public void Diagnose_Warning_IsAWarningAtItsLine()
    {
        var diagnostic = Assert.Single(new TemplateLanguageService().Diagnose("# Quote\n\nTotal due\n---\n\nThanks.\n", null));

        Assert.Equal(DiagnosticSeverity.Warning, diagnostic.Severity);
        Assert.Equal("SETEXT_HEADING", diagnostic.Code);
        Assert.Equal(4, diagnostic.Line);
    }

    [Fact]
    public void Diagnose_DataWithoutClosingBracket_MarksTheLineWhereTheJsonStopsBeingValid()
    {
        var diagnostic = Assert.Single(new TemplateLanguageService().Diagnose("# {{ name }}\n", "[\n  { \"name\": \"a\" },\n  { \"name\": \"b\" }\n"));

        Assert.Equal(DiagnosticTarget.Data, diagnostic.Target);
        Assert.Equal(EditorDiagnostic.JsonError, diagnostic.Code);
        Assert.Equal(4, diagnostic.Line);
        Assert.StartsWith("The data stops being valid JSON at line 4", diagnostic.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("LineNumber", diagnostic.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Diagnose_InvalidValue_MarksItsLine()
    {
        var diagnostic = Assert.Single(new TemplateLanguageService().Diagnose("# {{ name }}\n", "[\n  { \"name\": nope }\n]"));

        Assert.Equal(DiagnosticTarget.Data, diagnostic.Target);
        Assert.Equal(2, diagnostic.Line);
    }

    [Theory]
    [InlineData("42")]
    [InlineData("[\n  { \"a\": 1 },\n  7\n]")]
    public void Diagnose_DataThatIsNotRecords_IsAnError(string data)
    {
        var diagnostic = Assert.Single(new TemplateLanguageService().Diagnose("# Hi\n", data));

        Assert.Equal(DiagnosticTarget.Data, diagnostic.Target);
        Assert.Equal(data.StartsWith('[') ? 3 : 1, diagnostic.Line);
    }

    [Fact]
    public void Diagnose_RecordsThatFailTheDeclaration_AreMarkedAtTheLinesOfTheirValues()
    {
        const string template = "---\ndata:\n  invoiceNo: string\n  items[]:\n    amount: number\n---\n# {{ invoiceNo }}\n";
        const string data = """
            [
              { "invoiceNo": "A-1", "items": [] },
              {
                "invoiceNo": "A-2",
                "items": [
                  { "amount": 1 },
                  { "amount": "ten" }
                ]
              },
              {
                "items": []
              }
            ]
            """;

        var diagnostics = new TemplateLanguageService().Diagnose(template, data.ReplaceLineEndings("\n"));

        Assert.Equal(2, diagnostics.Count);
        Assert.All(diagnostics, diagnostic => Assert.Equal((DiagnosticTarget.Data, EditorDiagnostic.DataError), (diagnostic.Target, diagnostic.Code)));
        var wrongType = diagnostics[0];
        Assert.Equal(7, wrongType.Line);
        Assert.StartsWith("Record 2: 'items[1].amount' should be a number", wrongType.Message, StringComparison.Ordinal);
        Assert.Contains("template line 5", wrongType.Message, StringComparison.Ordinal);
        var missing = diagnostics[1];
        Assert.Equal(10, missing.Line);
        Assert.StartsWith("Record 3: 'invoiceNo' is missing", missing.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Diagnose_OneObject_IsOneRecord_AndBlankDataIsAnEmptyRecord()
    {
        var service = new TemplateLanguageService();
        const string template = "---\ndata:\n  name: string\n---\n# {{ name }}\n";

        var missing = Assert.Single(service.Diagnose(template, "{\n  \"other\": 1\n}"));
        Assert.Equal(1, missing.Line);
        Assert.Contains("'name' is missing", missing.Message, StringComparison.Ordinal);

        Assert.Single(service.Diagnose(template, "   "));
    }

    [Fact]
    public void Diagnose_EveryPlaygroundSample_HasNoErrors()
    {
        var service = new TemplateLanguageService(new TemplateOptions { Name = PlaygroundRenderer.TemplateName, Assets = PlaygroundTestAssets.All });

        Assert.All(Samples.All, sample =>
            Assert.DoesNotContain(service.Diagnose(sample.Template, sample.Data), diagnostic => diagnostic.Severity == DiagnosticSeverity.Error));
    }

    // ---- 1.2 Completion context ----

    [Theory]
    [InlineData("---\ntheme:\n  font|^|", nameof(CompletionContextKind.FrontMatterKey), "font")]
    [InlineData("---\nconformance: pd|^|\n---\n# Hi\n", nameof(CompletionContextKind.FrontMatterValue), "pd")]
    [InlineData("---\npage:\n  size: \"A|^|", nameof(CompletionContextKind.FrontMatterValue), "A")]
    [InlineData("---\ndocumentTitle: \"Invoice {{ inv|^|", nameof(CompletionContextKind.Path), "inv")]
    [InlineData("---\n# a comment|^|\n---\n", nameof(CompletionContextKind.None), "")]
    [InlineData("---|^|\n", nameof(CompletionContextKind.None), "")]
    [InlineData("---\nculture: nl-BE\n---|^|\n", nameof(CompletionContextKind.None), "")]
    [InlineData("# Hi\n\n:::|^|", nameof(CompletionContextKind.DirectiveName), "")]
    [InlineData("# Hi\n\n:::ta|^|\n", nameof(CompletionContextKind.DirectiveName), "ta")]
    [InlineData(":::spacer spacingCm=1\n:::\n\n:::|^|", nameof(CompletionContextKind.DirectiveName), "")]
    [InlineData(":::table\n| a |\n|---|\n| b |\n:::|^|", nameof(CompletionContextKind.None), "")]
    [InlineData(":::if condition=x\n:::spacer spacingCm=1\n:::\nText\n:::|^|", nameof(CompletionContextKind.None), "")]
    [InlineData(":::if condition=x\nText\n:::ta|^|", nameof(CompletionContextKind.DirectiveName), "ta")]
    [InlineData(":::table zeb|^|", nameof(CompletionContextKind.DirectiveAttribute), "zeb")]
    [InlineData(":::table zebra=true bor|^|", nameof(CompletionContextKind.DirectiveAttribute), "bor")]
    [InlineData(":::table borders=r|^|", nameof(CompletionContextKind.DirectiveAttributeValue), "r")]
    [InlineData(":::paragraph alignment=\"ju|^|", nameof(CompletionContextKind.DirectiveAttributeValue), "ju")]
    [InlineData(":::table rowsFrom=li|^|", nameof(CompletionContextKind.Path), "li")]
    [InlineData(":::if condition=\"not cust|^|", nameof(CompletionContextKind.Path), "cust")]
    [InlineData(":::if condition=!cust|^|", nameof(CompletionContextKind.Path), "cust")]
    [InlineData("Dear {{ customer.na|^|", nameof(CompletionContextKind.Path), "na")]
    [InlineData("Dear {{ cu|^|}}", nameof(CompletionContextKind.Path), "cu")]
    [InlineData("Total {{ total | cur|^|", nameof(CompletionContextKind.Filter), "cur")]
    [InlineData("Total {{ total | |^|", nameof(CompletionContextKind.Filter), "")]
    [InlineData("Total {{ total | currency:E|^|", nameof(CompletionContextKind.FilterArgument), "E")]
    [InlineData("Total {{ total | default:\"|^|", nameof(CompletionContextKind.FilterArgument), "")]
    [InlineData("Total {{ total }} and |^|", nameof(CompletionContextKind.None), "")]
    [InlineData("Dear {{ customer name|^|", nameof(CompletionContextKind.None), "")]
    [InlineData("# Hi\n\nTab|^|", nameof(CompletionContextKind.BodyLineStart), "Tab")]
    [InlineData("# Hi\n\n|^|", nameof(CompletionContextKind.BodyLineStart), "")]
    public void Find_HalfTypedText_GivesTheContextAndThePrefix(string marked, string kind, string prefix)
    {
        var (text, offset) = Split(marked);

        var context = CompletionContextFinder.Find(text, offset);

        Assert.Equal(Enum.Parse<CompletionContextKind>(kind), context.Kind);
        Assert.Equal(prefix, context.Prefix);
        Assert.Equal(offset, context.To);
        Assert.Equal(offset - prefix.Length, context.From);
    }

    [Theory]
    [InlineData(":::table\n| a |\n|---|\n| b |\n:::|^|")]
    [InlineData(":::if condition=x\nText\n:::|^|\n\nMore")]
    public void BareClosingLine_OffersTheDirectiveNamesOnRequestOnly(string marked)
    {
        var (text, offset) = Split(marked);
        var service = new TemplateLanguageService();

        // While typing, the ':::' closes the open directive: no list, so Enter ends the line.
        Assert.Equal(CompletionContextKind.None, CompletionContextFinder.Find(text, offset).Kind);
        Assert.Empty(service.Complete(text, offset, null));

        // On request (Ctrl+Space), the directive names, inserted after the ':::'.
        Assert.Equal(CompletionContextKind.DirectiveName, CompletionContextFinder.Find(text, offset, requested: true).Kind);
        var completions = service.Complete(text, offset, null, requested: true);
        Assert.Equal(["paragraph", "image", "spacer", "pageBreak", "table", "if", "each"], completions.Select(completion => completion.Label));
        Assert.All(completions, completion => Assert.Equal((offset, offset), (completion.From, completion.To)));
    }

    [Fact]
    public void Find_GivesTheSectionsTheNamesAndTheSegments()
    {
        var (text, offset) = Split("---\ndata:\n  customer:\n    name: str|^|\n");
        var value = CompletionContextFinder.Find(text, offset);
        Assert.Equal(["data", "customer"], value.Section);
        Assert.Equal("name", value.Name);
        Assert.True(value.InFrontMatter);

        (text, offset) = Split(":::table zebra=true rowsFrom=items borders=|^|");
        var attribute = CompletionContextFinder.Find(text, offset);
        Assert.Equal(("table", "borders"), (attribute.Name, attribute.Attribute));
        Assert.Equal(["zebra", "rowsFrom"], attribute.Attributes);

        (text, offset) = Split("{{ order.items.0.am|^|");
        Assert.Equal(["order", "items", "0"], CompletionContextFinder.Find(text, offset).Segments);

        (text, offset) = Split("{{ total | date:d MM|^|");
        var argument = CompletionContextFinder.Find(text, offset);
        Assert.Equal(("date", "d MM"), (argument.Name, argument.Prefix));
    }

    // ---- 1.3 Completions ----

    [Fact]
    public void Complete_AfterThreeColons_OffersTheDirectiveNames()
    {
        var labels = Labels("# Hi\n\n:::|^|");

        Assert.Equal(["paragraph", "image", "spacer", "pageBreak", "table", "if", "each"], labels);
    }

    [Fact]
    public void Complete_DirectiveName_AddsASpaceOnlyBeforeAttributes()
    {
        var completions = Complete("# Hi\n\n:::|^|");

        Assert.Equal("table ", completions.Single(completion => completion.Label == "table").Insert);
        Assert.Equal("pageBreak", completions.Single(completion => completion.Label == "pageBreak").Insert);
    }

    [Fact]
    public void Complete_InAPlaceholder_OffersTheSampleDataFields()
    {
        var labels = Labels("Dear {{ customer.|^|", """[{ "customer": { "name": "Ada" }, "total": 1 }]""");

        Assert.Equal(["name"], labels);
    }

    [Fact]
    public void Complete_InADataDrivenTableRow_OffersTheItemFieldsFirst()
    {
        const string template = "# Quote {{ number }}\n\n:::table rowsFrom=lines\n| Item | Price |\n|---|---:|\n| {{ |^|";
        const string data = """[{ "number": "Q-1", "lines": [{ "description": "Pen", "price": 2 }], "total": 2 }]""";

        var completions = Complete(template, data);

        Assert.Equal(["description", "price", "number", "lines", "total"], completions.Select(completion => completion.Label));
        Assert.EndsWith("row", completions[0].Detail, StringComparison.Ordinal);
    }

    [Fact]
    public void Complete_RecordPrefixInARow_OffersTheRecordFields()
    {
        const string template = ":::table rowsFrom=lines\n| Item |\n|---|\n| {{ record.|^|";

        Assert.Equal(["number", "lines"], Labels(template, """[{ "number": "Q-1", "lines": [{ "description": "Pen" }] }]"""));
    }

    [Fact]
    public void Complete_AfterAClosedTable_OffersTheRecordFieldsOnly()
    {
        const string template = ":::table rowsFrom=lines\n| Item |\n|---|\n| {{ description }} |\n:::\n\n{{ |^|";

        Assert.Equal(["number", "lines"], Labels(template, """[{ "number": "Q-1", "lines": [{ "description": "Pen" }] }]"""));
    }

    [Fact]
    public void Complete_Paths_PreferTheDeclaration_ThenTheSampleData_ThenTheInferredShape()
    {
        const string declared = "---\ndata:\n  invoiceNo: string\n  customer:\n    name: string\n---\n{{ |^|";
        Assert.Equal(["invoiceNo", "customer"], Labels(declared, """[{ "other": 1 }]"""));

        const string undeclared = "# {{ invoiceNo }} {{ total | currency:EUR }}\n\n{{ |^|";
        Assert.Equal(["other"], Labels(undeclared, """[{ "other": 1 }]"""));

        var service = new TemplateLanguageService();
        service.Diagnose("# {{ invoiceNo }} {{ total | currency:EUR }}\n", null);
        var (text, offset) = Split(undeclared);
        Assert.Equal(["invoiceNo", "total"], service.Complete(text, offset, null).Select(completion => completion.Label));
    }

    [Fact]
    public void Complete_HalfTypedDeclaration_UsesTheLastDeclarationThatParsed()
    {
        var service = new TemplateLanguageService();
        service.Diagnose("---\ndata:\n  name: string\n---\n# {{ name }}\n", null);

        // A declaration that parses is read as typed, without a Diagnose.
        var (text, offset) = Split("---\ndata:\n  name: string\n  other: string\n---\n# {{ |^|");
        Assert.Equal(["name", "other"], service.Complete(text, offset, null).Select(completion => completion.Label));

        // One that is being typed (an unknown type) falls back to the last that parsed.
        (text, offset) = Split("---\ndata:\n  name: string\n  other: strin\n---\n# {{ |^|");
        Assert.Equal(["name"], service.Complete(text, offset, null).Select(completion => completion.Label));
    }

    [Fact]
    public void Complete_InsideEach_OffersTheItemsFieldsFirst_ThroughNestedScopes()
    {
        const string data = """[{ "currency": "EUR", "orders": [{ "number": "A1", "lines": [{ "name": "Pen" }] }] }]""";
        const string head = ":::each from=orders\n## {{ number }}\n\n";

        Assert.Equal(["number", "lines", "currency", "orders"], Labels(":::each from=orders\n{{ |^|", data));
        Assert.Equal(["lines"], Labels(head + ":::table rowsFrom=l|^|", data).Where(label => label == "lines"));
        Assert.Equal(
            ["name", "number", "lines", "currency", "orders"],
            Labels(head + ":::table rowsFrom=lines\n| Item |\n|---|\n| {{ |^|", data));
        Assert.Equal(["currency", "orders"], Labels(head + ":::\n:::\n\n{{ |^|", data));
        Assert.Equal(["currency", "orders"], Labels(":::each from=orders\n:::paragraph\nx\n:::\n:::\n{{ |^|", data));
        Assert.Contains("number", Labels(":::each from=orders\n:::paragraph\nx\n:::\n{{ |^|", data));
    }

    [Fact]
    public void Complete_ConditionAndRowsFrom_OfferPaths()
    {
        const string data = """[{ "discount": 1, "lines": [] }]""";

        Assert.Equal(["discount", "lines"], Labels(":::if condition=\"not |^|", data));
        Assert.Equal(["discount", "lines"], Labels(":::table rowsFrom=|^|", data));
        Assert.Equal(["discount", "lines"], Labels(":::each from=|^|", data));
    }

    [Fact]
    public void Complete_AfterAPipe_OffersTheFilters()
    {
        Assert.Equal(["number", "currency", "percent", "date", "default"], Labels("Total {{ total | |^|"));
    }

    [Fact]
    public void Complete_FilterArguments_OfferCurrencyCodesAndDateFormats()
    {
        var currencies = Labels("{{ total | currency:|^|");
        Assert.Contains("EUR", currencies);
        Assert.Contains("USD", currencies);
        Assert.Contains("d MMMM yyyy", Labels("{{ date | date:|^|"));
    }

    [Fact]
    public void Complete_FrontMatter_OffersKeysAndKnownValues()
    {
        var top = Complete("---\n|^|\n---\n# Hi\n");
        Assert.Contains(top, completion => completion is { Label: "culture", Insert: "culture: " });
        Assert.Contains(top, completion => completion is { Label: "theme", Insert: "theme:" });
        Assert.Contains(top, completion => completion is { Label: "data", Kind: CompletionKind.Key, Insert: "data:" });
        Assert.Contains(top, completion => completion is { Label: "Data declaration", Kind: CompletionKind.Snippet });

        Assert.Equal(["fontName", "codeFontName", "fontSize", "textColor", "accentColor", "headerText", "footerText", "firstPageHeaderText", "firstPageFooterText", "pageNumberText"], Labels("---\ntheme:\n  |^|"));
        Assert.Equal(["heading", "h1", "h2", "h3", "h4", "h5", "paragraph", "list", "quote", "code", "table"], Labels("---\nstyles:\n  |^|"));
        Assert.Equal(["header", "body"], Labels("---\nstyles:\n  table:\n    |^|"));
        Assert.Equal(["fontName", "fontSize", "bold", "italic", "color", "alignment", "spaceBefore", "spaceAfter"], Labels("---\nstyles:\n  h2:\n    |^|"));
        Assert.Equal(["fontName", "fontSize", "bold", "italic", "color", "background"], Labels("---\nstyles:\n  table:\n    header:\n      |^|"));
        Assert.Equal(["left", "center", "right", "justify"], Labels("---\nstyles:\n  heading:\n    alignment: |^|"));
        Assert.Equal(["true", "false"], Labels("---\nstyles:\n  quote:\n    italic: |^|"));
        Assert.Contains("Times", Labels("---\nstyles:\n  h1:\n    fontName: |^|"));
        Assert.Equal(["none", "pdfa-2b", "pdfa-3b"], Labels("---\nconformance: |^|"));
        Assert.Equal(["none", "pdfua-1"], Labels("---\naccessibility: |^|"));
        Assert.Equal(["true", "false"], Labels("---\ntagged: |^|"));
        Assert.Contains(top, completion => completion is { Label: "tagged", Insert: "tagged: " });
        Assert.Contains(top, completion => completion is { Label: "accessibility", Insert: "accessibility: " });
        Assert.Equal(["A4", "Letter"], Labels("---\npage:\n  size: |^|"));
        Assert.Equal(["space", "collapse"], Labels("---\nmarkdown:\n  blankLines: |^|"));
        Assert.Contains("nl-BE", Labels("---\nculture: |^|"));
        Assert.Equal(["string", "number", "integer", "boolean", "date", "datetime", "any"], Labels("---\ndata:\n  items[]:\n    amount: |^|"));
        Assert.Empty(Labels("---\ndata:\n  |^|"));
        Assert.Equal(["Lato", "Helvetica", "Times", "Courier"], Labels("---\nfonts:\n  Lato:\n    regular: Lato-Regular.ttf\ntheme:\n  fontName: |^|"));
        Assert.Equal(["regular", "bold", "italic", "boldItalic"], Labels("---\nfonts:\n  Lato:\n    |^|"));
    }

    // ---- checks (openspec template-checks) ----

    private const string ChecksData = "---\ndata:\n  total: number\n  customer:\n    name: string\n  lines[]:\n    amount: number\nchecks:\n";

    [Fact]
    public void Complete_Checks_OffersKindsKeysAndValues()
    {
        Assert.Contains(Complete("---\n|^|\n---\n# Hi\n"), completion => completion is { Label: "checks", Insert: "checks:" });
        Assert.Contains(Complete("---\n|^|\n---\n# Hi\n"), completion => completion is { Label: "Checks", Kind: CompletionKind.Snippet });

        var kinds = Complete(ChecksData + "  - on|^|");
        Assert.Equal(["pages", "onPage", "shown", "noEvents", "allFieldsShown", "name", "when"], kinds.Select(completion => completion.Label));
        Assert.Equal("onPage: ", kinds[1].Insert);
        Assert.Equal(["pages", "onPage", "shown", "noEvents", "allFieldsShown", "name", "when"], Labels(ChecksData + "  - name: x\n    |^|"));
        Assert.Equal(["max", "exactly"], Labels(ChecksData + "  - pages: { |^|"));
        Assert.Equal(["field", "page"], Labels(ChecksData + "  - onPage: { field: total, |^|"));
        Assert.Equal(["count", "max", "min"], Labels(ChecksData + "  - pages: { max: 1 }\n    when: { |^|"));
        Assert.Equal(["first", "last"], Labels(ChecksData + "  - onPage: { field: total, page: |^|"));
        Assert.Equal(["true"], Labels(ChecksData + "  - allFieldsShown: |^|"));
        Assert.Equal(["all", "[OVERFLOW]"], Labels(ChecksData + "  - noEvents: |^|"));
        Assert.Equal(["OVERFLOW", "PAGE_BREAK", "HEADER_REPEATED", "WIDOW", "ORPHAN"], Labels(ChecksData + "  - noEvents: [OVERFLOW, |^|"));
    }

    [Fact]
    public void Complete_CheckFieldPaths_OfferTheDeclaredFields()
    {
        Assert.Equal(["total", "customer", "lines"], Labels(ChecksData + "  - onPage: { field: |^|"));
        Assert.Equal(["name"], Labels(ChecksData + "  - shown: [total, customer.|^|"));
        Assert.Equal(["amount"], Labels(ChecksData + "  - shown: [\"lines[].|^|"));
        Assert.Equal(["total", "customer", "lines"], Labels(ChecksData + "  - pages: { max: 1 }\n    when: not |^|"));
        Assert.Equal(["total", "customer", "lines"], Labels(ChecksData + "  - pages: { max: 1 }\n    when: { count: |^|"));
    }

    [Fact]
    public void Diagnose_MisspeltCheck_MarksItsLine_AndSuggestsTheKind()
    {
        var diagnostic = Assert.Single(new TemplateLanguageService().Diagnose(
            "---\ndata:\n  total: number\nchecks:\n  - onpage: { field: total, page: last }\n---\n# {{ total }}\n", null));

        Assert.Equal(DiagnosticSeverity.Error, diagnostic.Severity);
        Assert.Equal(5, diagnostic.Line);
        Assert.Contains("Did you mean 'onPage'?", diagnostic.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Diagnose_CheckOnAnUndeclaredField_MarksItsLine()
    {
        var diagnostic = Assert.Single(new TemplateLanguageService().Diagnose(
            "---\ndata:\n  total: number\nchecks:\n  - name: total\n    shown: [totl]\n---\n# {{ total }}\n", null));

        Assert.Equal(6, diagnostic.Line);
        Assert.Contains("Did you mean 'total'?", diagnostic.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Diagnose_TemplateWithChecks_IsClean()
    {
        Assert.Empty(new TemplateLanguageService().Diagnose(
            "---\ndata:\n  total: number\nchecks:\n  - onPage: { field: total, page: last }\n---\n# {{ total }}\n",
            """[{ "total": 1 }]"""));
    }

    [Fact]
    public void Complete_DirectiveAttributes_LeaveOutTheOnesOnTheLine_AndOfferKnownValues()
    {
        var attributes = Complete(":::table zebra=true |^|");
        Assert.Equal(["rowsFrom", "header", "borders", "widths"], attributes.Select(completion => completion.Label));
        Assert.Equal("rowsFrom=", attributes[0].Insert);

        Assert.Equal(["condition"], Labels(":::if |^|"));
        Assert.Equal(["grid", "rows", "none"], Labels(":::table borders=|^|"));
        Assert.Equal(["true", "false"], Labels(":::image path=\"a.png\" keepAspectRatio=|^|"));
        Assert.Equal(["left", "center", "right", "justify"], Labels(":::paragraph alignment=|^|"));
        Assert.Equal(["this", "all", "following"], Labels(":::paragraph left=1 top=1 pages=|^|"));
        Assert.Equal(["this", "all", "following"], Labels(":::image path=\"a.png\" left=1 top=1 pages=|^|"));
        Assert.Equal(["from"], Labels(":::each |^|"));
    }

    [Fact]
    public void Complete_ImagePathsAndFontFiles_ComeFromTheAssetNames()
    {
        var service = new TemplateLanguageService(assetNames: ["logo.png", "Lato-Regular.ttf", "mark.svg"]);

        var (text, offset) = Split(":::image path=\"|^|");
        Assert.Equal(["logo.png", "mark.svg"], service.Complete(text, offset, null).Select(completion => completion.Label));
        (text, offset) = Split("---\nfonts:\n  Lato:\n    regular: |^|");
        Assert.Equal(["Lato-Regular.ttf"], service.Complete(text, offset, null).Select(completion => completion.Label));
    }

    [Fact]
    public void Complete_BrandPath_ComesFromTheYamlAssetNames()
    {
        var service = new TemplateLanguageService(assetNames: ["logo.png", "acme.yml", "brands/b.yaml"]);

        var (text, offset) = Split("---\nbrand: |^|");
        Assert.Equal(["acme.yml", "brands/b.yaml"], service.Complete(text, offset, null).Select(completion => completion.Label));
        Assert.Contains(Labels("---\n|^|\n---\n# Hi\n"), label => label == "brand");
    }

    [Fact]
    public void CompleteBrand_OffersOnlyTheLookKeys_AndTheirValues()
    {
        var service = new TemplateLanguageService(assetNames: ["Lato-Regular.ttf"]);

        var top = service.CompleteBrand("", 0, requested: true);
        Assert.Equal(["culture", "page", "theme", "fonts", "styles", "locked"], top.Select(completion => completion.Label));
        Assert.All(top, completion => Assert.Equal((0, 0), (completion.From, completion.To)));

        var (text, offset) = Split("theme:\n  font|^|");
        var theme = service.CompleteBrand(text, offset);
        Assert.Contains(theme, completion => completion is { Label: "fontSize", From: 9, To: 13 });

        (text, offset) = Split("fonts:\n  Lato:\n    regular: |^|");
        Assert.Equal(["Lato-Regular.ttf"], service.CompleteBrand(text, offset).Select(completion => completion.Label));
        (text, offset) = Split("theme:\n  fontName: |^|");
        Assert.Equal(["Helvetica", "Times", "Courier"], service.CompleteBrand(text, offset).Select(completion => completion.Label));
        (text, offset) = Split("locked: |^|");
        Assert.Equal(["true", "false"], service.CompleteBrand(text, offset).Select(completion => completion.Label));
    }

    [Fact]
    public void Complete_ReplacesThePrefix()
    {
        var (text, offset) = Split("Dear {{ customer.na|^| }}");

        var completion = Assert.Single(new TemplateLanguageService().Complete(text, offset, """[{ "customer": { "name": "Ada" } }]"""));

        Assert.Equal(("name", CompletionKind.Field), (completion.Insert, completion.Kind));
        Assert.Equal((offset - 2, offset), (completion.From, completion.To));
        Assert.Equal("string", completion.Detail);
    }

    [Fact]
    public void Complete_TemplateThatDoesNotParse_StillCompletes()
    {
        const string template = "---\nculture: xx-NOPE\n---\n:::table rowsFrom=lines\n| a |\n|---|\n| {{ |^|";

        Assert.Equal(["price", "lines"], Labels(template, """[{ "lines": [{ "price": 1 }] }]"""));
    }

    // ---- 1.4 Snippets ----

    [Fact]
    public void Snippets_CoverTheCatalogue_WithUniqueNames()
    {
        Assert.Equal(
            ["Table from data", "Static table", "If block", "Each block", "Image", "Positioned paragraph", "Spacer", "Page break", "List", "Code block", "Link", "Data declaration", "Checks"],
            TemplateLanguageService.Snippets.Select(snippet => snippet.Label));
        Assert.Equal(TemplateLanguageService.Snippets.Count, TemplateLanguageService.Snippets.Select(snippet => snippet.Name).Distinct().Count());
    }

    public static TheoryData<string> SnippetNames() => [.. TemplateSnippets.All.Select(snippet => snippet.Name)];

    [Theory]
    [MemberData(nameof(SnippetNames))]
    public void Snippet_FilledWithItsDefaults_Parses(string name)
    {
        var snippet = TemplateSnippets.All.Single(item => item.Name == name);
        var filled = TemplateSnippets.Fill(snippet.Text);
        var template = snippet.Placement == SnippetPlacement.FrontMatter
            ? $"---\n{filled}---\n# Title\n"
            : $"# Title\n\n{filled}\n";

        var parsed = DocumentTemplate.Parse(template);

        Assert.DoesNotContain("${", filled, StringComparison.Ordinal);
        Assert.Empty(parsed.Warnings);
    }

    [Fact]
    public void Snippet_TableFromData_SelectsTheArrayNameFirst()
    {
        var snippet = TemplateSnippets.All.Single(item => item.Label == "Table from data");
        var lines = TemplateSnippets.Fill(snippet.Text).Split('\n');

        Assert.StartsWith(":::table rowsFrom=${1:items}", snippet.Text, StringComparison.Ordinal);
        Assert.Equal(":::table rowsFrom=items", lines[0]);
        Assert.Matches(@"^\|.*\|$", lines[1]);
        Assert.Equal("|---|---:|", lines[2]);
        Assert.Matches(@"^\| \{\{ description \}\} \|", lines[3]);
    }

    [Fact]
    public void Complete_AtTheStartOfABodyLine_OffersTheBodySnippets()
    {
        var completions = Complete("# Hi\n\nTa|^|");

        Assert.Equal(TemplateSnippets.All.Where(snippet => snippet.Placement == SnippetPlacement.Body).Select(snippet => snippet.Label), completions.Select(completion => completion.Label));
        Assert.All(completions, completion => Assert.True(completion.IsSnippet));
        Assert.Equal(6, completions[0].From);
    }

    private static List<string> Labels(string marked, string? data = null) =>
        [.. Complete(marked, data).Select(completion => completion.Label)];

    private static IReadOnlyList<TemplateCompletion> Complete(string marked, string? data = null)
    {
        var (text, offset) = Split(marked);
        return new TemplateLanguageService().Complete(text, offset, data);
    }

    private static (string Text, int Offset) Split(string marked)
    {
        var offset = marked.IndexOf(Cursor, StringComparison.Ordinal);
        return (marked.Remove(offset, Cursor.Length), offset);
    }
}
