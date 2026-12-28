using Net.Code.Pdf.Playground;
using Net.Code.Pdf.Templating;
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

    [Test]
    public async Task Diagnose_ValidTemplateAndData_GivesNothing()
    {
        var diagnostics = new TemplateLanguageService().Diagnose("# Hello {{ name }}\n", """[{ "name": "World" }]""");

        await Assert.That(diagnostics).IsEmpty();
    }

    [Test]
    public async Task Diagnose_MisspeltDirectiveAttribute_MarksItsLine_AndSuggestsTheName()
    {
        const string template = "# Quote\n\n:::table rowsfrom=lines\n| A |\n|---|\n| {{ a }} |\n:::\n";

        var diagnostic = await Assert.That(new TemplateLanguageService().Diagnose(template, null)).HasSingleItem();

        await Assert.That(diagnostic.Target).IsEqualTo(DiagnosticTarget.Template);
        await Assert.That(diagnostic.Severity).IsEqualTo(DiagnosticSeverity.Error);
        await Assert.That(diagnostic.Code).IsEqualTo(EditorDiagnostic.TemplateError);
        await Assert.That(diagnostic.Line).IsEqualTo(3);
        await Assert.That(diagnostic.Message).Contains("Did you mean 'rowsFrom'?", StringComparison.Ordinal);
        await Assert.That(diagnostic.Message).DoesNotContain("failed", StringComparison.Ordinal);
    }

    [Test]
    public async Task Diagnose_SeveralErrors_GivesEachAtItsOwnLine()
    {
        const string template = "---\npage:\n  size: B7\ntheme:\n  accentColor: blue-ish\n---\n# Quote\n";

        var diagnostics = new TemplateLanguageService().Diagnose(template, null);

        await Assert.That(diagnostics.Count).IsEqualTo(2);
        foreach (var diagnostic in diagnostics)
        {
            await Assert.That(diagnostic.Severity).IsEqualTo(DiagnosticSeverity.Error);
        }
        await Assert.That(diagnostics).Contains(diagnostic => diagnostic.Line == 3 && diagnostic.Message.Contains("page.size", StringComparison.Ordinal));
        await Assert.That(diagnostics).Contains(diagnostic => diagnostic.Line == 5 && diagnostic.Message.Contains("accentColor", StringComparison.Ordinal));
    }

    [Test]
    public async Task Diagnose_Warning_IsAWarningAtItsLine()
    {
        var diagnostic = await Assert.That(new TemplateLanguageService().Diagnose("# Quote\n\nTotal due\n---\n\nThanks.\n", null)).HasSingleItem();

        await Assert.That(diagnostic.Severity).IsEqualTo(DiagnosticSeverity.Warning);
        await Assert.That(diagnostic.Code).IsEqualTo("SETEXT_HEADING");
        await Assert.That(diagnostic.Line).IsEqualTo(4);
    }

    [Test]
    public async Task Diagnose_DataWithoutClosingBracket_MarksTheLineWhereTheJsonStopsBeingValid()
    {
        var diagnostic = await Assert.That(new TemplateLanguageService().Diagnose("# {{ name }}\n", "[\n  { \"name\": \"a\" },\n  { \"name\": \"b\" }\n")).HasSingleItem();

        await Assert.That(diagnostic.Target).IsEqualTo(DiagnosticTarget.Data);
        await Assert.That(diagnostic.Code).IsEqualTo(EditorDiagnostic.JsonError);
        await Assert.That(diagnostic.Line).IsEqualTo(4);
        await Assert.That(diagnostic.Message).StartsWith("The data stops being valid JSON at line 4", StringComparison.Ordinal);
        await Assert.That(diagnostic.Message).DoesNotContain("LineNumber", StringComparison.Ordinal);
    }

    [Test]
    public async Task Diagnose_InvalidValue_MarksItsLine()
    {
        var diagnostic = await Assert.That(new TemplateLanguageService().Diagnose("# {{ name }}\n", "[\n  { \"name\": nope }\n]")).HasSingleItem();

        await Assert.That(diagnostic.Target).IsEqualTo(DiagnosticTarget.Data);
        await Assert.That(diagnostic.Line).IsEqualTo(2);
    }

    [Test]
    [Arguments("42")]
    [Arguments("[\n  { \"a\": 1 },\n  7\n]")]
    public async Task Diagnose_DataThatIsNotRecords_IsAnError(string data)
    {
        var diagnostic = await Assert.That(new TemplateLanguageService().Diagnose("# Hi\n", data)).HasSingleItem();

        await Assert.That(diagnostic.Target).IsEqualTo(DiagnosticTarget.Data);
        await Assert.That(diagnostic.Line).IsEqualTo(data.StartsWith('[') ? 3 : 1);
    }

    [Test]
    public async Task Diagnose_RecordsThatFailTheDeclaration_AreMarkedAtTheLinesOfTheirValues()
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

        await Assert.That(diagnostics.Count).IsEqualTo(2);
        foreach (var diagnostic in diagnostics)
        {
            await Assert.That((diagnostic.Target, diagnostic.Code)).IsEqualTo((DiagnosticTarget.Data, EditorDiagnostic.DataError));
        }
        var wrongType = diagnostics[0];
        await Assert.That(wrongType.Line).IsEqualTo(7);
        await Assert.That(wrongType.Message).StartsWith("Record 2: 'items[1].amount' should be a number", StringComparison.Ordinal);
        await Assert.That(wrongType.Message).Contains("template line 5", StringComparison.Ordinal);
        var missing = diagnostics[1];
        await Assert.That(missing.Line).IsEqualTo(10);
        await Assert.That(missing.Message).StartsWith("Record 3: 'invoiceNo' is missing", StringComparison.Ordinal);
    }

    [Test]
    public async Task Diagnose_OneObject_IsOneRecord_AndBlankDataIsAnEmptyRecord()
    {
        var service = new TemplateLanguageService();
        const string template = "---\ndata:\n  name: string\n---\n# {{ name }}\n";

        var missing = await Assert.That(service.Diagnose(template, "{\n  \"other\": 1\n}")).HasSingleItem();
        await Assert.That(missing.Line).IsEqualTo(1);
        await Assert.That(missing.Message).Contains("'name' is missing", StringComparison.Ordinal);

        await Assert.That(service.Diagnose(template, "   ")).HasSingleItem();
    }

    [Test]
    public async Task Diagnose_EveryPlaygroundSample_HasNoErrors()
    {
        var service = new TemplateLanguageService(new TemplateOptions { Name = PlaygroundRenderer.TemplateName, Assets = PlaygroundTestAssets.All });

        foreach (var sample in Samples.All)
        {
            await Assert.That(service.Diagnose(sample.Template, sample.Data)).DoesNotContain(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
        }
    }

    // ---- 1.2 Completion context ----

    [Test]
    [Arguments("---\ntheme:\n  font|^|", nameof(CompletionContextKind.FrontMatterKey), "font")]
    [Arguments("---\nconformance: pd|^|\n---\n# Hi\n", nameof(CompletionContextKind.FrontMatterValue), "pd")]
    [Arguments("---\npage:\n  size: \"A|^|", nameof(CompletionContextKind.FrontMatterValue), "A")]
    [Arguments("---\ndocumentTitle: \"Invoice {{ inv|^|", nameof(CompletionContextKind.Path), "inv")]
    [Arguments("---\n# a comment|^|\n---\n", nameof(CompletionContextKind.None), "")]
    [Arguments("---|^|\n", nameof(CompletionContextKind.None), "")]
    [Arguments("---\nculture: nl-BE\n---|^|\n", nameof(CompletionContextKind.None), "")]
    [Arguments("# Hi\n\n:::|^|", nameof(CompletionContextKind.DirectiveName), "")]
    [Arguments("# Hi\n\n:::ta|^|\n", nameof(CompletionContextKind.DirectiveName), "ta")]
    [Arguments(":::spacer height=1\n:::\n\n:::|^|", nameof(CompletionContextKind.DirectiveName), "")]
    [Arguments(":::table\n| a |\n|---|\n| b |\n:::|^|", nameof(CompletionContextKind.None), "")]
    [Arguments(":::if condition=x\n:::spacer height=1\n:::\nText\n:::|^|", nameof(CompletionContextKind.None), "")]
    [Arguments(":::if condition=x\nText\n:::ta|^|", nameof(CompletionContextKind.DirectiveName), "ta")]
    [Arguments(":::table zeb|^|", nameof(CompletionContextKind.DirectiveAttribute), "zeb")]
    [Arguments(":::table zebra=true bor|^|", nameof(CompletionContextKind.DirectiveAttribute), "bor")]
    [Arguments(":::table borders=r|^|", nameof(CompletionContextKind.DirectiveAttributeValue), "r")]
    [Arguments(":::paragraph alignment=\"ju|^|", nameof(CompletionContextKind.DirectiveAttributeValue), "ju")]
    [Arguments(":::table rowsFrom=li|^|", nameof(CompletionContextKind.Path), "li")]
    [Arguments(":::if condition=\"not cust|^|", nameof(CompletionContextKind.Path), "cust")]
    [Arguments(":::if condition=!cust|^|", nameof(CompletionContextKind.Path), "cust")]
    [Arguments("Dear {{ customer.na|^|", nameof(CompletionContextKind.Path), "na")]
    [Arguments("Dear {{ cu|^|}}", nameof(CompletionContextKind.Path), "cu")]
    [Arguments("Total {{ total | cur|^|", nameof(CompletionContextKind.Filter), "cur")]
    [Arguments("Total {{ total | |^|", nameof(CompletionContextKind.Filter), "")]
    [Arguments("Total {{ total | currency:E|^|", nameof(CompletionContextKind.FilterArgument), "E")]
    [Arguments("Total {{ total | default:\"|^|", nameof(CompletionContextKind.FilterArgument), "")]
    [Arguments("Total {{ total }} and |^|", nameof(CompletionContextKind.None), "")]
    [Arguments("Dear {{ customer name|^|", nameof(CompletionContextKind.None), "")]
    [Arguments("# Hi\n\nTab|^|", nameof(CompletionContextKind.BodyLineStart), "Tab")]
    [Arguments("# Hi\n\n|^|", nameof(CompletionContextKind.BodyLineStart), "")]
    public async Task Find_HalfTypedText_GivesTheContextAndThePrefix(string marked, string kind, string prefix)
    {
        var (text, offset) = Split(marked);

        var context = CompletionContextFinder.Find(text, offset);

        await Assert.That(context.Kind).IsEqualTo(Enum.Parse<CompletionContextKind>(kind));
        await Assert.That(context.Prefix).IsEqualTo(prefix);
        await Assert.That(context.To).IsEqualTo(offset);
        await Assert.That(context.From).IsEqualTo(offset - prefix.Length);
    }

    [Test]
    [Arguments(":::table\n| a |\n|---|\n| b |\n:::|^|")]
    [Arguments(":::if condition=x\nText\n:::|^|\n\nMore")]
    public async Task BareClosingLine_OffersTheDirectiveNamesOnRequestOnly(string marked)
    {
        var (text, offset) = Split(marked);
        var service = new TemplateLanguageService();

        // While typing, the ':::' closes the open directive: no list, so Enter ends the line.
        await Assert.That(CompletionContextFinder.Find(text, offset).Kind).IsEqualTo(CompletionContextKind.None);
        await Assert.That(service.Complete(text, offset, null)).IsEmpty();

        // On request (Ctrl+Space), the directive names, inserted after the ':::'.
        await Assert.That(CompletionContextFinder.Find(text, offset, requested: true).Kind).IsEqualTo(CompletionContextKind.DirectiveName);
        var completions = service.Complete(text, offset, null, requested: true);
        await Assert.That(completions.Select(completion => completion.Label)).IsEquivalentTo(["paragraph", "image", "spacer", "pageBreak", "page", "table", "group", "columns", "column", "heading", "divider", "if", "each", "toc", "footnotes"], CollectionOrdering.Matching);
        foreach (var completion in completions)
        {
            await Assert.That((completion.From, completion.To)).IsEqualTo((offset, offset));
        }
    }

    [Test]
    public async Task Find_GivesTheSectionsTheNamesAndTheSegments()
    {
        var (text, offset) = Split("---\ndata:\n  customer:\n    name: str|^|\n");
        var value = CompletionContextFinder.Find(text, offset);
        await Assert.That(value.Section).IsEquivalentTo(["data", "customer"], CollectionOrdering.Matching);
        await Assert.That(value.Name).IsEqualTo("name");
        await Assert.That(value.InFrontMatter).IsTrue();

        (text, offset) = Split(":::table zebra=true rowsFrom=items borders=|^|");
        var attribute = CompletionContextFinder.Find(text, offset);
        await Assert.That((attribute.Name, attribute.Attribute)).IsEqualTo(("table", "borders"));
        await Assert.That(attribute.Attributes).IsEquivalentTo(["zebra", "rowsFrom"], CollectionOrdering.Matching);

        (text, offset) = Split("{{ order.items.0.am|^|");
        await Assert.That(CompletionContextFinder.Find(text, offset).Segments).IsEquivalentTo(["order", "items", "0"], CollectionOrdering.Matching);

        (text, offset) = Split("{{ total | date:d MM|^|");
        var argument = CompletionContextFinder.Find(text, offset);
        await Assert.That((argument.Name, argument.Prefix)).IsEqualTo(("date", "d MM"));
    }

    // ---- 1.3 Completions ----

    [Test]
    public async Task Complete_AfterThreeColons_OffersTheDirectiveNames()
    {
        var labels = Labels("# Hi\n\n:::|^|");

        await Assert.That(labels).IsEquivalentTo(["paragraph", "image", "spacer", "pageBreak", "page", "table", "group", "columns", "column", "heading", "divider", "if", "each", "toc", "footnotes"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task Complete_DirectiveName_AddsASpaceOnlyBeforeAttributes()
    {
        var completions = Complete("# Hi\n\n:::|^|");

        await Assert.That(completions.Single(completion => completion.Label == "table").Insert).IsEqualTo("table ");
        await Assert.That(completions.Single(completion => completion.Label == "footnotes").Insert).IsEqualTo("footnotes");
    }

    [Test]
    public async Task Complete_InAPlaceholder_OffersTheSampleDataFields()
    {
        var labels = Labels("Dear {{ customer.|^|", """[{ "customer": { "name": "Ada" }, "total": 1 }]""");

        await Assert.That(labels).IsEquivalentTo(["name"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task Complete_InADataDrivenTableRow_OffersTheItemFieldsFirst()
    {
        const string template = "# Quote {{ number }}\n\n:::table rowsFrom=lines\n| Item | Price |\n|---|---:|\n| {{ |^|";
        const string data = """[{ "number": "Q-1", "lines": [{ "description": "Pen", "price": 2 }], "total": 2 }]""";

        var completions = Complete(template, data);

        await Assert.That(completions.Select(completion => completion.Label)).IsEquivalentTo(["description", "price", "number", "lines", "total"], CollectionOrdering.Matching);
        await Assert.That(completions[0].Detail).EndsWith("row", StringComparison.Ordinal);
    }

    [Test]
    public async Task Complete_RecordPrefixInARow_OffersTheRecordFields()
    {
        const string template = ":::table rowsFrom=lines\n| Item |\n|---|\n| {{ record.|^|";

        await Assert.That(Labels(template, """[{ "number": "Q-1", "lines": [{ "description": "Pen" }] }]""")).IsEquivalentTo(["number", "lines"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task Complete_AfterAClosedTable_OffersTheRecordFieldsOnly()
    {
        const string template = ":::table rowsFrom=lines\n| Item |\n|---|\n| {{ description }} |\n:::\n\n{{ |^|";

        await Assert.That(Labels(template, """[{ "number": "Q-1", "lines": [{ "description": "Pen" }] }]""")).IsEquivalentTo(["number", "lines"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task Complete_Paths_PreferTheDeclaration_ThenTheSampleData_ThenTheInferredShape()
    {
        const string declared = "---\ndata:\n  invoiceNo: string\n  customer:\n    name: string\n---\n{{ |^|";
        await Assert.That(Labels(declared, """[{ "other": 1 }]""")).IsEquivalentTo(["invoiceNo", "customer"], CollectionOrdering.Matching);

        const string undeclared = "# {{ invoiceNo }} {{ total | currency:EUR }}\n\n{{ |^|";
        await Assert.That(Labels(undeclared, """[{ "other": 1 }]""")).IsEquivalentTo(["other"], CollectionOrdering.Matching);

        var service = new TemplateLanguageService();
        service.Diagnose("# {{ invoiceNo }} {{ total | currency:EUR }}\n", null);
        var (text, offset) = Split(undeclared);
        await Assert.That(service.Complete(text, offset, null).Select(completion => completion.Label)).IsEquivalentTo(["invoiceNo", "total"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task Complete_HalfTypedDeclaration_UsesTheLastDeclarationThatParsed()
    {
        var service = new TemplateLanguageService();
        service.Diagnose("---\ndata:\n  name: string\n---\n# {{ name }}\n", null);

        // A declaration that parses is read as typed, without a Diagnose.
        var (text, offset) = Split("---\ndata:\n  name: string\n  other: string\n---\n# {{ |^|");
        await Assert.That(service.Complete(text, offset, null).Select(completion => completion.Label)).IsEquivalentTo(["name", "other"], CollectionOrdering.Matching);

        // One that is being typed (an unknown type) falls back to the last that parsed.
        (text, offset) = Split("---\ndata:\n  name: string\n  other: strin\n---\n# {{ |^|");
        await Assert.That(service.Complete(text, offset, null).Select(completion => completion.Label)).IsEquivalentTo(["name"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task Complete_InsideEach_OffersTheItemsFieldsFirst_ThroughNestedScopes()
    {
        const string data = """[{ "currency": "EUR", "orders": [{ "number": "A1", "lines": [{ "name": "Pen" }] }] }]""";
        const string head = ":::each from=orders\n## {{ number }}\n\n";

        await Assert.That(Labels(":::each from=orders\n{{ |^|", data)).IsEquivalentTo(["number", "lines", "currency", "orders"], CollectionOrdering.Matching);
        await Assert.That(Labels(head + ":::table rowsFrom=l|^|", data).Where(label => label == "lines")).IsEquivalentTo(["lines"], CollectionOrdering.Matching);
        await Assert.That(Labels(head + ":::table rowsFrom=lines\n| Item |\n|---|\n| {{ |^|", data)).IsEquivalentTo(["name", "number", "lines", "currency", "orders"], CollectionOrdering.Matching);
        await Assert.That(Labels(head + ":::\n:::\n\n{{ |^|", data)).IsEquivalentTo(["currency", "orders"], CollectionOrdering.Matching);
        await Assert.That(Labels(":::each from=orders\n:::paragraph\nx\n:::\n:::\n{{ |^|", data)).IsEquivalentTo(["currency", "orders"], CollectionOrdering.Matching);
        await Assert.That(Labels(":::each from=orders\n:::paragraph\nx\n:::\n{{ |^|", data)).Contains("number");
    }

    [Test]
    public async Task Complete_ConditionAndRowsFrom_OfferPaths()
    {
        const string data = """[{ "discount": 1, "lines": [] }]""";

        await Assert.That(Labels(":::if condition=\"not |^|", data)).IsEquivalentTo(["discount", "lines"], CollectionOrdering.Matching);
        await Assert.That(Labels(":::table rowsFrom=|^|", data)).IsEquivalentTo(["discount", "lines"], CollectionOrdering.Matching);
        await Assert.That(Labels(":::each from=|^|", data)).IsEquivalentTo(["discount", "lines"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task Complete_AfterAPipe_OffersTheFilters()
    {
        await Assert.That(Labels("Total {{ total | |^|")).IsEquivalentTo(["number", "currency", "percent", "date", "default"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task Complete_FilterArguments_OfferCurrencyCodesAndDateFormats()
    {
        var currencies = Labels("{{ total | currency:|^|");
        await Assert.That(currencies).Contains("EUR");
        await Assert.That(currencies).Contains("USD");
        await Assert.That(Labels("{{ date | date:|^|")).Contains("d MMMM yyyy");
    }

    [Test]
    public async Task Complete_FrontMatter_OffersKeysAndKnownValues()
    {
        var top = Complete("---\n|^|\n---\n# Hi\n");
        await Assert.That(top).Contains(completion => completion is { Label: "culture", Insert: "culture: " });
        await Assert.That(top).Contains(completion => completion is { Label: "theme", Insert: "theme:" });
        await Assert.That(top).Contains(completion => completion is { Label: "data", Kind: CompletionKind.Key, Insert: "data:" });
        await Assert.That(top).Contains(completion => completion is { Label: "Data declaration", Kind: CompletionKind.Snippet });

        await Assert.That(Labels("---\ntheme:\n  |^|")).IsEquivalentTo(["fontName", "codeFontName", "fontSize", "textColor", "accentColor", "headerText", "footerText", "firstPageHeaderText", "firstPageFooterText", "pageNumberText", "lineHeight", "fallbackFonts", "hyphenate", "evenSpacing", "ligatures", "kernStandardFonts"], CollectionOrdering.Matching);
        await Assert.That(Labels("---\nstyles:\n  |^|")).IsEquivalentTo(["heading", "h1", "h2", "h3", "h4", "h5", "h6", "paragraph", "list", "quote", "image", "caption", "footnote", "code", "divider", "table"], CollectionOrdering.Matching);
        await Assert.That(Labels("---\nstyles:\n  table:\n    |^|")).IsEquivalentTo(["header", "body"], CollectionOrdering.Matching);
        await Assert.That(Labels("---\nstyles:\n  h2:\n    |^|")).IsEquivalentTo(["fontName", "fontSize", "bold", "italic", "color", "alignment", "spaceBefore", "spaceAfter", "lineHeight", "hyphenate", "evenSpacing", "pageBreakBefore", "header", "footer", "pageNumber"], CollectionOrdering.Matching);
        await Assert.That(Labels("---\nstyles:\n  table:\n    header:\n      |^|")).IsEquivalentTo(["fontName", "fontSize", "bold", "italic", "color", "background"], CollectionOrdering.Matching);
        await Assert.That(Labels("---\nstyles:\n  heading:\n    alignment: |^|")).IsEquivalentTo(["left", "center", "right", "justify"], CollectionOrdering.Matching);
        await Assert.That(Labels("---\nstyles:\n  quote:\n    italic: |^|")).IsEquivalentTo(["true", "false"], CollectionOrdering.Matching);
        await Assert.That(Labels("---\nstyles:\n  h1:\n    fontName: |^|")).Contains("Times");
        await Assert.That(Labels("---\npage:\n  facingPages: |^|")).IsEquivalentTo(["true", "false"], CollectionOrdering.Matching);
        await Assert.That(Labels("---\nfonts:\n  Lato:\n    regular: a.ttf\ntheme:\n  fallbackFonts: |^|")).IsEquivalentTo(["Lato"], CollectionOrdering.Matching);
        await Assert.That(Labels("---\ntheme:\n  hyphenate: |^|")).IsEquivalentTo(["true", "false", "nl", "fr", "de", "en-US", "en-GB"], CollectionOrdering.Matching);
        await Assert.That(Labels("---\nstyles:\n  quote:\n    hyphenate: |^|")).Contains("nl");
        await Assert.That(Labels("---\npage:\n  footnotes: |^|")).IsEquivalentTo(["page", "marked", "end"], CollectionOrdering.Matching);
        await Assert.That(Labels("---\nstyles:\n  footnote:\n    |^|")).Contains("fontSize");
        await Assert.That(Labels("---\nconformance: |^|")).IsEquivalentTo(["none", "pdfa-2b", "pdfa-3b"], CollectionOrdering.Matching);
        await Assert.That(Labels("---\naccessibility: |^|")).IsEquivalentTo(["none", "pdfua-1"], CollectionOrdering.Matching);
        await Assert.That(Labels("---\ntagged: |^|")).IsEquivalentTo(["true", "false"], CollectionOrdering.Matching);
        await Assert.That(top).Contains(completion => completion is { Label: "tagged", Insert: "tagged: " });
        await Assert.That(top).Contains(completion => completion is { Label: "accessibility", Insert: "accessibility: " });
        await Assert.That(Labels("---\npage:\n  size: |^|")).IsEquivalentTo(["A3", "A4", "A5", "A6", "B5", "Letter", "Legal", "Executive"], CollectionOrdering.Matching);
        await Assert.That(Labels("---\nmarkdown:\n  blankLines: |^|")).IsEquivalentTo(["space", "collapse"], CollectionOrdering.Matching);
        await Assert.That(Labels("---\nculture: |^|")).Contains("nl-BE");
        await Assert.That(Labels("---\ndata:\n  items[]:\n    amount: |^|")).IsEquivalentTo(["string", "number", "integer", "boolean", "date", "datetime", "any"], CollectionOrdering.Matching);
        await Assert.That(Labels("---\ndata:\n  |^|")).IsEmpty();
        await Assert.That(Labels("---\nfonts:\n  Lato:\n    regular: Lato-Regular.ttf\ntheme:\n  fontName: |^|")).IsEquivalentTo(["Lato", "Helvetica", "Times", "Courier"], CollectionOrdering.Matching);
        await Assert.That(Labels("---\nfonts:\n  Lato:\n    |^|")).IsEquivalentTo(["regular", "bold", "italic", "boldItalic"], CollectionOrdering.Matching);
    }

    // ---- checks (openspec template-checks) ----

    private const string ChecksData = "---\ndata:\n  total: number\n  customer:\n    name: string\n  lines[]:\n    amount: number\nchecks:\n";

    [Test]
    public async Task Complete_Checks_OffersKindsKeysAndValues()
    {
        await Assert.That(Complete("---\n|^|\n---\n# Hi\n")).Contains(completion => completion is { Label: "checks", Insert: "checks:" });
        await Assert.That(Complete("---\n|^|\n---\n# Hi\n")).Contains(completion => completion is { Label: "Checks", Kind: CompletionKind.Snippet });

        var kinds = Complete(ChecksData + "  - on|^|");
        await Assert.That(kinds.Select(completion => completion.Label)).IsEquivalentTo(["pages", "onPage", "shown", "noEvents", "allFieldsShown", "name", "when"], CollectionOrdering.Matching);
        await Assert.That(kinds[1].Insert).IsEqualTo("onPage: ");
        await Assert.That(Labels(ChecksData + "  - name: x\n    |^|")).IsEquivalentTo(["pages", "onPage", "shown", "noEvents", "allFieldsShown", "name", "when"], CollectionOrdering.Matching);
        await Assert.That(Labels(ChecksData + "  - pages: { |^|")).IsEquivalentTo(["max", "exactly"], CollectionOrdering.Matching);
        await Assert.That(Labels(ChecksData + "  - onPage: { field: total, |^|")).IsEquivalentTo(["field", "page"], CollectionOrdering.Matching);
        await Assert.That(Labels(ChecksData + "  - pages: { max: 1 }\n    when: { |^|")).IsEquivalentTo(["count", "max", "min"], CollectionOrdering.Matching);
        await Assert.That(Labels(ChecksData + "  - onPage: { field: total, page: |^|")).IsEquivalentTo(["first", "last"], CollectionOrdering.Matching);
        await Assert.That(Labels(ChecksData + "  - allFieldsShown: |^|")).IsEquivalentTo(["true"], CollectionOrdering.Matching);
        await Assert.That(Labels(ChecksData + "  - noEvents: |^|")).IsEquivalentTo(["all", "[OVERFLOW]"], CollectionOrdering.Matching);
        await Assert.That(Labels(ChecksData + "  - noEvents: [OVERFLOW, |^|")).IsEquivalentTo(["OVERFLOW", "PAGE_BREAK", "HEADER_REPEATED", "WIDOW", "ORPHAN"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task Complete_CheckFieldPaths_OfferTheDeclaredFields()
    {
        await Assert.That(Labels(ChecksData + "  - onPage: { field: |^|")).IsEquivalentTo(["total", "customer", "lines"], CollectionOrdering.Matching);
        await Assert.That(Labels(ChecksData + "  - shown: [total, customer.|^|")).IsEquivalentTo(["name"], CollectionOrdering.Matching);
        await Assert.That(Labels(ChecksData + "  - shown: [\"lines[].|^|")).IsEquivalentTo(["amount"], CollectionOrdering.Matching);
        await Assert.That(Labels(ChecksData + "  - pages: { max: 1 }\n    when: not |^|")).IsEquivalentTo(["total", "customer", "lines"], CollectionOrdering.Matching);
        await Assert.That(Labels(ChecksData + "  - pages: { max: 1 }\n    when: { count: |^|")).IsEquivalentTo(["total", "customer", "lines"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task Diagnose_MisspeltCheck_MarksItsLine_AndSuggestsTheKind()
    {
        var diagnostic = await Assert.That(new TemplateLanguageService().Diagnose(
            "---\ndata:\n  total: number\nchecks:\n  - onpage: { field: total, page: last }\n---\n# {{ total }}\n", null)).HasSingleItem();

        await Assert.That(diagnostic.Severity).IsEqualTo(DiagnosticSeverity.Error);
        await Assert.That(diagnostic.Line).IsEqualTo(5);
        await Assert.That(diagnostic.Message).Contains("Did you mean 'onPage'?", StringComparison.Ordinal);
    }

    [Test]
    public async Task Diagnose_CheckOnAnUndeclaredField_MarksItsLine()
    {
        var diagnostic = await Assert.That(new TemplateLanguageService().Diagnose(
            "---\ndata:\n  total: number\nchecks:\n  - name: total\n    shown: [totl]\n---\n# {{ total }}\n", null)).HasSingleItem();

        await Assert.That(diagnostic.Line).IsEqualTo(6);
        await Assert.That(diagnostic.Message).Contains("Did you mean 'total'?", StringComparison.Ordinal);
    }

    [Test]
    public async Task Diagnose_TemplateWithChecks_IsClean()
    {
        await Assert.That(new TemplateLanguageService().Diagnose(
            "---\ndata:\n  total: number\nchecks:\n  - onPage: { field: total, page: last }\n---\n# {{ total }}\n",
            """[{ "total": 1 }]""")).IsEmpty();
    }

    [Test]
    public async Task Complete_DirectiveAttributes_LeaveOutTheOnesOnTheLine_AndOfferKnownValues()
    {
        var attributes = Complete(":::table zebra=true |^|");
        await Assert.That(attributes.Select(completion => completion.Label)).IsEquivalentTo(["rowsFrom", "header", "borders", "widths", "splitRows", "keepTogether", "keepWithNext"], CollectionOrdering.Matching);
        await Assert.That(attributes[0].Insert).IsEqualTo("rowsFrom=");

        await Assert.That(Labels(":::if |^|")).IsEquivalentTo(["condition"], CollectionOrdering.Matching);
        await Assert.That(Labels(":::table borders=|^|")).IsEquivalentTo(["grid", "rows", "none"], CollectionOrdering.Matching);
        await Assert.That(Labels(":::image path=\"a.png\" keepAspectRatio=|^|")).IsEquivalentTo(["true", "false"], CollectionOrdering.Matching);
        await Assert.That(Labels(":::paragraph alignment=|^|")).IsEquivalentTo(["left", "center", "right", "justify"], CollectionOrdering.Matching);
        await Assert.That(Labels(":::paragraph left=1 top=1 pages=|^|")).IsEquivalentTo(["this", "all", "following"], CollectionOrdering.Matching);
        await Assert.That(Labels(":::image path=\"a.png\" left=1 top=1 pages=|^|")).IsEquivalentTo(["this", "all", "following"], CollectionOrdering.Matching);
        await Assert.That(Labels(":::each |^|")).IsEquivalentTo(["from"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task Complete_ImagePathsAndFontFiles_ComeFromTheAssetNames()
    {
        var service = new TemplateLanguageService(assetNames: ["logo.png", "Lato-Regular.ttf", "mark.svg"]);

        var (text, offset) = Split(":::image path=\"|^|");
        await Assert.That(service.Complete(text, offset, null).Select(completion => completion.Label)).IsEquivalentTo(["logo.png", "mark.svg"], CollectionOrdering.Matching);
        (text, offset) = Split("---\nfonts:\n  Lato:\n    regular: |^|");
        await Assert.That(service.Complete(text, offset, null).Select(completion => completion.Label)).IsEquivalentTo(["Lato-Regular.ttf"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task Complete_BrandPath_ComesFromTheYamlAssetNames()
    {
        var service = new TemplateLanguageService(assetNames: ["logo.png", "acme.yml", "brands/b.yaml"]);

        var (text, offset) = Split("---\nbrand: |^|");
        await Assert.That(service.Complete(text, offset, null).Select(completion => completion.Label)).IsEquivalentTo(["acme.yml", "brands/b.yaml"], CollectionOrdering.Matching);
        await Assert.That(Labels("---\n|^|\n---\n# Hi\n")).Contains(label => label == "brand");
    }

    [Test]
    public async Task CompleteBrand_OffersOnlyTheLookKeys_AndTheirValues()
    {
        var service = new TemplateLanguageService(assetNames: ["Lato-Regular.ttf"]);

        var top = service.CompleteBrand("", 0, requested: true);
        await Assert.That(top.Select(completion => completion.Label)).IsEquivalentTo(["culture", "page", "theme", "fonts", "styles", "locked"], CollectionOrdering.Matching);
        foreach (var completion in top)
        {
            await Assert.That((completion.From, completion.To)).IsEqualTo((0, 0));
        }

        var (text, offset) = Split("theme:\n  font|^|");
        var theme = service.CompleteBrand(text, offset);
        await Assert.That(theme).Contains(completion => completion is { Label: "fontSize", From: 9, To: 13 });

        (text, offset) = Split("fonts:\n  Lato:\n    regular: |^|");
        await Assert.That(service.CompleteBrand(text, offset).Select(completion => completion.Label)).IsEquivalentTo(["Lato-Regular.ttf"], CollectionOrdering.Matching);
        (text, offset) = Split("theme:\n  fontName: |^|");
        await Assert.That(service.CompleteBrand(text, offset).Select(completion => completion.Label)).IsEquivalentTo(["Helvetica", "Times", "Courier"], CollectionOrdering.Matching);
        (text, offset) = Split("locked: |^|");
        await Assert.That(service.CompleteBrand(text, offset).Select(completion => completion.Label)).IsEquivalentTo(["true", "false"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task Complete_ReplacesThePrefix()
    {
        var (text, offset) = Split("Dear {{ customer.na|^| }}");

        var completion = await Assert.That(new TemplateLanguageService().Complete(text, offset, """[{ "customer": { "name": "Ada" } }]""")).HasSingleItem();

        await Assert.That((completion.Insert, completion.Kind)).IsEqualTo(("name", CompletionKind.Field));
        await Assert.That((completion.From, completion.To)).IsEqualTo((offset - 2, offset));
        await Assert.That(completion.Detail).IsEqualTo("string");
    }

    [Test]
    public async Task Complete_TemplateThatDoesNotParse_StillCompletes()
    {
        const string template = "---\nculture: xx-NOPE\n---\n:::table rowsFrom=lines\n| a |\n|---|\n| {{ |^|";

        await Assert.That(Labels(template, """[{ "lines": [{ "price": 1 }] }]""")).IsEquivalentTo(["price", "lines"], CollectionOrdering.Matching);
    }

    // ---- 1.4 Snippets ----

    [Test]
    public async Task Snippets_CoverTheCatalogue_WithUniqueNames()
    {
        await Assert.That(TemplateLanguageService.Snippets.Select(snippet => snippet.Label)).IsEquivalentTo(["Table from data", "Static table", "If block", "Each block", "Group", "Columns", "Image", "Positioned paragraph", "Spacer", "Page break", "Table of contents", "Footnote", "Notes here", "List", "Code block", "Link", "Data declaration", "Checks"], CollectionOrdering.Matching);
        await Assert.That(TemplateLanguageService.Snippets.Select(snippet => snippet.Name).Distinct().Count()).IsEqualTo(TemplateLanguageService.Snippets.Count);
    }

    public static IEnumerable<string> SnippetNames() => [.. TemplateSnippets.All.Select(snippet => snippet.Name)];

    [Test]
    [MethodDataSource(nameof(SnippetNames))]
    public async Task Snippet_FilledWithItsDefaults_Parses(string name)
    {
        var snippet = TemplateSnippets.All.Single(item => item.Name == name);
        var filled = TemplateSnippets.Fill(snippet.Text);
        var template = snippet.Placement == SnippetPlacement.FrontMatter
            ? $"---\n{filled}---\n# Title\n"
            : $"# Title\n\n{filled}\n";

        var parsed = DocumentTemplate.Parse(template);

        await Assert.That(filled).DoesNotContain("${", StringComparison.Ordinal);
        await Assert.That(parsed.Warnings).IsEmpty();
    }

    [Test]
    public async Task Snippet_TableFromData_SelectsTheArrayNameFirst()
    {
        var snippet = TemplateSnippets.All.Single(item => item.Label == "Table from data");
        var lines = TemplateSnippets.Fill(snippet.Text).Split('\n');

        await Assert.That(snippet.Text).StartsWith(":::table rowsFrom=${1:items}", StringComparison.Ordinal);
        await Assert.That(lines[0]).IsEqualTo(":::table rowsFrom=items");
        await Assert.That(lines[1]).Matches(@"^\|.*\|$");
        await Assert.That(lines[2]).IsEqualTo("|---|---:|");
        await Assert.That(lines[3]).Matches(@"^\| \{\{ description \}\} \|");
    }

    [Test]
    public async Task Complete_AtTheStartOfABodyLine_OffersTheBodySnippets()
    {
        var completions = Complete("# Hi\n\nTa|^|");

        await Assert.That(completions.Select(completion => completion.Label)).IsEquivalentTo(TemplateSnippets.All.Where(snippet => snippet.Placement == SnippetPlacement.Body).Select(snippet => snippet.Label), CollectionOrdering.Matching);
        foreach (var completion in completions)
        {
            await Assert.That(completion.IsSnippet).IsTrue();
        }
        await Assert.That(completions[0].From).IsEqualTo(6);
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
