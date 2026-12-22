using System.Text.Json;
using Net.Code.Pdf.Templating;
using Net.Code.Pdf.Templating.Abstractions;

namespace Net.Code.Pdf.UnitTests;

/// <summary>The <c>checks:</c> front matter: parsing and validation, and evaluation per kind (openspec template-checks).</summary>
public sealed class TemplateChecksTests
{
    // A table of lines after a spacer: up to about 13 lines fit on the first page, more continue on a second one.
    private const string LinesTemplate = """
        ---
        data:
          invoiceNo: string
          total: number
          note: string?
          urgent: boolean?
          lines[]:
            description: string
            amount: number
        checks:
          - name: fits one page
            pages: { max: 1 }
            when: { count: lines, max: 15 }
          - onPage: { field: total, page: last }
        ---
        # Invoice {{ invoiceNo }}

        :::spacer spacingCm=19
        :::

        :::table rowsFrom=lines
        | Description | Amount |
        |---|---:|
        | {{ description }} | {{ amount | number }} |
        :::

        Total: {{ total | number }}

        :::if condition="urgent"
        {{ note | default:"-" }}
        :::
        """;

    private static JsonElement Record(int lines, string extra = "")
    {
        var items = string.Join(", ", Enumerable.Range(1, lines).Select(i => $$"""{ "description": "Line {{i}}", "amount": {{i}} }"""));
        return JsonDocument.Parse($$"""{ "invoiceNo": "INV-1", "total": 99, "lines": [{{items}}]{{extra}} }""").RootElement.Clone();
    }

    private static DocumentTemplate Parse(string template) => DocumentTemplate.Parse(template, new TemplateOptions { Name = "t.md" });

    private static DocumentTemplateException ParseFails(string template) =>
        Assert.ThrowsExactly<DocumentTemplateException>(() => Parse(template));

    private static string WithChecks(string checks, string data = "  total: number\n  invoiceNo: string\n") =>
        $"---\ndata:\n{data}checks:\n{checks}---\n# {{{{ invoiceNo }}}}\n\nTotal {{{{ total }}}}\n";

    // ---- Parsing ----

    [Test]
    public async Task Parse_ValidChecks_GivesTwoChecks()
    {
        var template = Parse(LinesTemplate);

        await Assert.That(template.HasChecks).IsTrue();
        await Assert.That((await template.CheckAsync(Record(1), cancellationToken: TestContext.Current!.Execution.CancellationToken)).Results.Count).IsEqualTo(2);
    }

    [Test]
    public async Task Parse_TemplateWithoutChecks_HasNone()
    {
        await Assert.That(Parse("# Hi\n").HasChecks).IsFalse();
    }

    [Test]
    public async Task Check_TemplateWithoutChecks_GivesNoResults()
    {
        var report = await Parse("# Hi {{ name }}\n").CheckAsync(new { name = "x" }, cancellationToken: TestContext.Current!.Execution.CancellationToken);

        await Assert.That(report.Results).IsEmpty();
        await Assert.That(report.Passed).IsTrue();
        await Assert.That(report.PageCount).IsEqualTo(1);
    }

    [Test]
    public async Task Parse_MisspeltKind_NamesTheLineAndSuggestsTheKind()
    {
        var error = ParseFails(WithChecks("  - onpage: { field: total, page: 1 }\n"));

        await Assert.That(error.Line).IsEqualTo(6);
        await Assert.That(error.Message).Contains("Did you mean 'onPage'?", StringComparison.Ordinal);
    }

    [Test]
    public async Task Parse_UnknownField_NamesTheLineAndSuggestsTheField()
    {
        var error = ParseFails(WithChecks("  - name: total\n    shown: [totl]\n"));

        await Assert.That(error.Line).IsEqualTo(7);
        await Assert.That(error.Message).Contains("'totl'", StringComparison.Ordinal);
        await Assert.That(error.Message).Contains("Did you mean 'total'?", StringComparison.Ordinal);
    }

    [Test]
    public async Task Parse_UnknownEventCode_SuggestsTheCode()
    {
        var error = ParseFails(WithChecks("  - noEvents: [OVERFLW]\n"));

        await Assert.That(error.Line).IsEqualTo(6);
        await Assert.That(error.Message).Contains("Did you mean 'OVERFLOW'?", StringComparison.Ordinal);
    }

    [Test]
    public async Task Parse_NoFontFallbackEvent_TheCodesAreTheReportsCodes()
    {
        var error = ParseFails(WithChecks("  - noEvents: [FONT_FALLBACK]\n"));

        await Assert.That(error.Message).Contains("OVERFLOW, PAGE_BREAK, HEADER_REPEATED, WIDOW, ORPHAN", StringComparison.Ordinal);
    }

    [Test]
    [Arguments("  - pages: { }\n", "pages takes one of 'max' and 'exactly'")]
    [Arguments("  - pages: { max: 0 }\n", "pages.max takes a whole number from 1")]
    [Arguments("  - pages: { maxi: 1 }\n", "Did you mean 'max'?")]
    [Arguments("  - pages: 1\n", "pages takes a map")]
    [Arguments("  - onPage: { field: total }\n", "onPage needs a 'page'")]
    [Arguments("  - onPage: { field: total, page: middle }\n", "'first', 'last' or a page number")]
    [Arguments("  - shown: []\n", "shown names no field")]
    [Arguments("  - allFieldsShown: false\n", "allFieldsShown takes 'true'")]
    [Arguments("  - name: x\n", "The check has no kind")]
    [Arguments("  - pages: { max: 1 }\n    shown: [total]\n", "A check has one kind")]
    [Arguments("  - pages:\n      max: 1\n", "has no value")]
    [Arguments("  - shown: [total]\n      name: x\n", "doesn't line up")]
    [Arguments("  - shown: [total]\n    when: { count: total, max: 1 }\n", "not an array")]
    [Arguments("  - shown: [total.amount]\n", "has no 'amount'")]
    public async Task Parse_InvalidCheck_FailsWithTheReason(string checks, string expected)
    {
        var error = ParseFails(WithChecks(checks));

        await Assert.That(error.Message).Contains(expected, StringComparison.Ordinal);
        await Assert.That(error.Line >= 6).IsTrue().Because($"line {error.Line}");
    }

    [Test]
    public async Task Parse_ArrayFieldWithoutItems_AsksForBrackets()
    {
        var error = ParseFails(LinesTemplate.Replace("onPage: { field: total, page: last }", "shown: [lines.amount]", StringComparison.Ordinal));

        await Assert.That(error.Message).Contains("'lines[].amount'", StringComparison.Ordinal);
    }

    [Test]
    public async Task Parse_EmptyChecksSection_Fails()
    {
        var error = ParseFails("---\nchecks:\n---\n# Hi\n");

        await Assert.That(error.Line).IsEqualTo(2);
        await Assert.That(error.Message).Contains("no checks", StringComparison.Ordinal);
    }

    [Test]
    public async Task Parse_ExpressionInWhen_FailsStatingTheAcceptedForms()
    {
        var error = ParseFails(WithChecks("  - pages: { max: 1 }\n    when: lines.count * 2 > 10\n"));

        await Assert.That(error.Line).IsEqualTo(7);
        await Assert.That(error.Message).Contains("'when: field', 'when: not field', 'when: field == value'", StringComparison.Ordinal);
    }

    [Test]
    public async Task Parse_WithoutDataDeclaration_AcceptsAnyFieldPath()
    {
        var template = Parse("---\nchecks:\n  - shown: [customer.name, \"lines[].amount\"]\n---\n# {{ customer.name }}\n");

        await Assert.That(template.HasChecks).IsTrue();
    }

    [Test]
    public async Task Parse_ChecksAtColumnZero_AreAccepted()
    {
        var template = Parse("---\nchecks:\n- pages: { max: 1 }\n- noEvents: all\n---\n# Hi\n");

        await Assert.That(template.HasChecks).IsTrue();
    }

    [Test]
    public async Task Parse_ChecksBeforeData_AreValidatedAgainstIt()
    {
        var error = ParseFails("---\nchecks:\n  - shown: [nme]\ndata:\n  name: string\n---\n# {{ name }}\n");

        await Assert.That(error.Line).IsEqualTo(3);
        await Assert.That(error.Message).Contains("Did you mean 'name'?", StringComparison.Ordinal);
    }

    // ---- pages ----

    [Test]
    public async Task Pages_RecordOnTwoPages_FailsStatingTwoPagesMaxOne()
    {
        var report = await Parse(LinesTemplate).CheckAsync(Record(12), cancellationToken: TestContext.Current!.Execution.CancellationToken);

        await Assert.That(report.PageCount).IsEqualTo(2);
        var result = report.Results[0];
        await Assert.That(result.Name).IsEqualTo("fits one page");
        await Assert.That(result.Kind).IsEqualTo(CheckKind.Pages);
        await Assert.That(result.Line).IsEqualTo(11);
        await Assert.That(result.Outcome).IsEqualTo(CheckOutcome.Failed);
        var failure = await Assert.That(result.Failures).HasSingleItem();
        await Assert.That(failure.Message).IsEqualTo("2 pages, max 1");
        await Assert.That(failure.Page).IsEqualTo(2);
        await Assert.That(result.Message).StartsWith("2 pages, max 1 (page 2", StringComparison.Ordinal);
        await Assert.That(report.Passed).IsFalse();
    }

    [Test]
    public async Task Pages_RecordWithMoreLinesThanWhenAllows_IsSkipped()
    {
        var report = await Parse(LinesTemplate).CheckAsync(Record(20), cancellationToken: TestContext.Current!.Execution.CancellationToken);

        var result = report.Results[0];
        await Assert.That(result.Outcome).IsEqualTo(CheckOutcome.Skipped);
        await Assert.That(result.Message).IsEqualTo("when: lines has 20 items, max 15");
        await Assert.That(result.Failures).IsEmpty();
    }

    [Test]
    public async Task Pages_RecordOnOnePage_Passes()
    {
        var report = await Parse(LinesTemplate).CheckAsync(Record(2), cancellationToken: TestContext.Current!.Execution.CancellationToken);

        foreach (var result in report.Results)
        {
            await Assert.That(result.Outcome).IsEqualTo(CheckOutcome.Passed);
        }
        Assert.Null(report.Results[0].Message);
        await Assert.That(report.Passed).IsTrue();
    }

    [Test]
    public async Task Pages_Exactly_FailsWithFewerPages()
    {
        var template = Parse(WithChecks("  - pages: { exactly: 2 }\n"));

        var report = await template.CheckAsync(new { invoiceNo = "A", total = 1 }, cancellationToken: TestContext.Current!.Execution.CancellationToken);

        var failure = await Assert.That(report.Results[0].Failures).HasSingleItem();
        await Assert.That(failure.Message).IsEqualTo("1 page, expected exactly 2");
        Assert.Null(failure.Page);
        await Assert.That(report.Results[0].Name).IsEqualTo("pages");
    }

    [Test]
    public async Task When_CountMin_SkipsBelowTheMinimum()
    {
        var template = Parse(LinesTemplate.Replace("when: { count: lines, max: 15 }", "when: { count: lines, min: 5 }", StringComparison.Ordinal));

        var report = await template.CheckAsync(Record(2), cancellationToken: TestContext.Current!.Execution.CancellationToken);

        await Assert.That(report.Results[0].Outcome).IsEqualTo(CheckOutcome.Skipped);
        await Assert.That(report.Results[0].Message).IsEqualTo("when: lines has 2 items, min 5");
    }

    [Test]
    [Arguments("urgent", ", \"urgent\": true", CheckOutcome.Passed)]
    [Arguments("urgent", ", \"urgent\": false", CheckOutcome.Skipped)]
    [Arguments("urgent", "", CheckOutcome.Skipped)]
    [Arguments("not urgent", "", CheckOutcome.Passed)]
    [Arguments("not urgent", ", \"urgent\": true", CheckOutcome.Skipped)]
    [Arguments("note == 'paid'", ", \"note\": \"paid\"", CheckOutcome.Passed)]
    [Arguments("note == 'paid'", ", \"note\": \"open\"", CheckOutcome.Skipped)]
    [Arguments("note != 'paid'", "", CheckOutcome.Passed)]
    [Arguments("note", ", \"note\": \"\"", CheckOutcome.Skipped)]
    public async Task When_Field_IsTrueAsTheTemplatesConditions(string when, string extra, CheckOutcome expected)
    {
        var template = Parse(LinesTemplate.Replace("when: { count: lines, max: 15 }", $"when: {when}", StringComparison.Ordinal));

        var report = await template.CheckAsync(Record(1, extra), cancellationToken: TestContext.Current!.Execution.CancellationToken);

        await Assert.That(report.Results[0].Outcome).IsEqualTo(expected);
    }

    // ---- onPage ----

    [Test]
    public async Task OnPage_TotalOnTheLastPage_Passes()
    {
        var report = await Parse(LinesTemplate).CheckAsync(Record(20), cancellationToken: TestContext.Current!.Execution.CancellationToken);

        await Assert.That(report.Results[1].Outcome).IsEqualTo(CheckOutcome.Passed);
        await Assert.That(report.Results[1].Name).IsEqualTo("onPage");
    }

    [Test]
    public async Task OnPage_FieldOnAnotherPage_FailsNamingWhereItIs()
    {
        var template = Parse(LinesTemplate.Replace("page: last }", "page: first }", StringComparison.Ordinal));

        var report = await template.CheckAsync(Record(20), cancellationToken: TestContext.Current!.Execution.CancellationToken);

        var failure = await Assert.That(report.Results[1].Failures).HasSingleItem();
        await Assert.That(failure.Page).IsEqualTo(2);
        await Assert.That(failure.Line).IsEqualTo(27);
        await Assert.That(failure.DataPath).IsEqualTo("total");
        await Assert.That(failure.Message).IsEqualTo("'total' is on page 2, not on the first page (page 1)");
    }

    [Test]
    public async Task OnPage_EveryItem_MustBeOnThePage()
    {
        var template = Parse(LinesTemplate.Replace("field: total, page: last", "field: \"lines[].amount\", page: 1", StringComparison.Ordinal));

        var report = await template.CheckAsync(Record(20), cancellationToken: TestContext.Current!.Execution.CancellationToken);

        var result = report.Results[1];
        await Assert.That(result.Outcome).IsEqualTo(CheckOutcome.Failed);
        foreach (var failure in result.Failures)
        {
            await Assert.That(failure.Page).IsEqualTo(2);
        }
        await Assert.That(result.Failures[^1].DataPath).IsEqualTo("lines[19].amount");
        await Assert.That(result.Message).Contains("; and ", StringComparison.Ordinal);
    }

    [Test]
    public async Task OnPage_PageThatDoesntExist_Fails()
    {
        var template = Parse(LinesTemplate.Replace("page: last }", "page: 3 }", StringComparison.Ordinal));

        var report = await template.CheckAsync(Record(2), cancellationToken: TestContext.Current!.Execution.CancellationToken);

        await Assert.That(report.Results[1].Failures[0].Message).IsEqualTo("page 3 doesn't exist: the document has 1 page");
    }

    // ---- shown ----

    [Test]
    public async Task Shown_MatchesByDataPathNotByText()
    {
        // The amount 1 is printed as "1.00" and the total 1 too: both are found by their path.
        var template = Parse(LinesTemplate.Replace("onPage: { field: total, page: last }", "shown: [total, \"lines[].amount\", invoiceNo]", StringComparison.Ordinal));

        var report = await template.CheckAsync(Record(3), cancellationToken: TestContext.Current!.Execution.CancellationToken);

        await Assert.That(report.Results[1].Outcome).IsEqualTo(CheckOutcome.Passed);
    }

    [Test]
    public async Task Shown_MissingOptionalField_IsNotShown()
    {
        var template = Parse(LinesTemplate.Replace("onPage: { field: total, page: last }", "shown: [note]", StringComparison.Ordinal));

        var report = await template.CheckAsync(Record(1, ", \"urgent\": false"), cancellationToken: TestContext.Current!.Execution.CancellationToken);

        var failure = await Assert.That(report.Results[1].Failures).HasSingleItem();
        await Assert.That(failure.Message).IsEqualTo("'note' is not shown");
        await Assert.That(failure.DataPath).IsEqualTo("note");
        Assert.Null(failure.Page);
    }

    [Test]
    public async Task Shown_DefaultFilterText_CountsAsShown()
    {
        var template = Parse(LinesTemplate.Replace("onPage: { field: total, page: last }", "shown: [note]", StringComparison.Ordinal));

        var report = await template.CheckAsync(Record(1, ", \"urgent\": true"), cancellationToken: TestContext.Current!.Execution.CancellationToken);

        await Assert.That(report.Results[1].Outcome).IsEqualTo(CheckOutcome.Passed);
    }

    [Test]
    public async Task Shown_EmptyArray_Passes()
    {
        var template = Parse(LinesTemplate.Replace("onPage: { field: total, page: last }", "shown: [\"lines[].description\"]", StringComparison.Ordinal));

        var report = await template.CheckAsync(Record(0), cancellationToken: TestContext.Current!.Execution.CancellationToken);

        await Assert.That(report.Results[1].Outcome).IsEqualTo(CheckOutcome.Passed);
    }

    [Test]
    public async Task Shown_ObjectPath_CoversTheFieldsUnderIt()
    {
        var template = Parse("---\nchecks:\n  - shown: [customer, \"lines[1]\"]\n---\n# {{ customer.name }}\n\n:::table rowsFrom=lines\n| A |\n|---|\n| {{ a }} |\n:::\n");

        var report = await template.CheckAsync(
            JsonDocument.Parse("""{ "Customer": { "Name": "Ann" }, "lines": [{ "a": "x" }, { "a": "y" }] }""").RootElement,
            cancellationToken: TestContext.Current!.Execution.CancellationToken);

        await Assert.That(report.Results[0].Outcome).IsEqualTo(CheckOutcome.Passed);
    }

    // ---- noEvents ----

    private const string NarrowColumnTemplate = """
        ---
        data:
          customer:
            name: string
          items[]:
            description: string
        checks:
          - name: no overflow
            noEvents: [OVERFLOW]
        ---
        # Customers

        :::table rowsFrom=items widths="2 10"
        | Name | Description |
        |---|---|
        | {{ record.customer.name }} | {{ description }} |
        :::
        """;

    [Test]
    public async Task NoEvents_Overflow_FailsNamingThePageTheTablesLineAndTheField()
    {
        var record = JsonDocument.Parse("""{ "customer": { "name": "Averyveryveryverylongcustomernamewithoutspaces" }, "items": [{ "description": "a" }] }""").RootElement;

        var report = await Parse(NarrowColumnTemplate).CheckAsync(record, cancellationToken: TestContext.Current!.Execution.CancellationToken);

        var result = report.Results[0];
        await Assert.That(result.Outcome).IsEqualTo(CheckOutcome.Failed);
        var failure = result.Failures[0];
        await Assert.That(failure.Page).IsEqualTo(1);
        await Assert.That(failure.Line).IsEqualTo(13);
        await Assert.That(failure.DataPath).IsEqualTo("customer.name");
        await Assert.That(failure.Message).StartsWith("OVERFLOW: A word is broken", StringComparison.Ordinal);
        await Assert.That(result.Message).Contains("(page 1, line 13, customer.name)", StringComparison.Ordinal);
    }

    [Test]
    public async Task NoEvents_ShortName_Passes()
    {
        var record = JsonDocument.Parse("""{ "customer": { "name": "Ann" }, "items": [{ "description": "a" }] }""").RootElement;

        var report = await Parse(NarrowColumnTemplate).CheckAsync(record, cancellationToken: TestContext.Current!.Execution.CancellationToken);

        await Assert.That(report.Results[0].Outcome).IsEqualTo(CheckOutcome.Passed);
    }

    [Test]
    public async Task NoEvents_All_IgnoresPageBreaksAndRepeatedHeaders()
    {
        var template = Parse(LinesTemplate.Replace("onPage: { field: total, page: last }", "noEvents: all", StringComparison.Ordinal));

        var layout = await template.LayoutAsync(Record(20), cancellationToken: TestContext.Current!.Execution.CancellationToken);
        var report = await template.CheckAsync(Record(20), cancellationToken: TestContext.Current!.Execution.CancellationToken);

        await Assert.That(layout.Events).Contains(layoutEvent => layoutEvent.Type == LayoutEventType.PageBreak);
        await Assert.That(report.Results[1].Outcome).IsEqualTo(CheckOutcome.Passed);
    }

    [Test]
    public async Task NoEvents_PageBreak_FailsWhenListed()
    {
        var template = Parse(LinesTemplate.Replace("onPage: { field: total, page: last }", "noEvents: [PAGE_BREAK]", StringComparison.Ordinal));

        var report = await template.CheckAsync(Record(20), cancellationToken: TestContext.Current!.Execution.CancellationToken);

        await Assert.That(report.Results[1].Outcome).IsEqualTo(CheckOutcome.Failed);
        await Assert.That(report.Results[1].Failures[0].Message).StartsWith("PAGE_BREAK", StringComparison.Ordinal);
    }

    // ---- allFieldsShown ----

    [Test]
    public async Task AllFieldsShown_DeclaredFieldNeverBound_FailsNamingIt()
    {
        var template = Parse("""
            ---
            data:
              customer:
                name: string
                vatNumber: string
              lines[]:
                amount: number
                code: string
            checks:
              - allFieldsShown: true
            ---
            # {{ customer.name }}

            :::table rowsFrom=lines
            | Amount |
            |---|
            | {{ amount }} |
            :::
            """);

        var report = await template.CheckAsync(
            JsonDocument.Parse("""{ "customer": { "name": "A", "vatNumber": "BE1" }, "lines": [] }""").RootElement,
            cancellationToken: TestContext.Current!.Execution.CancellationToken);

        var result = report.Results[0];
        await Assert.That(result.Outcome).IsEqualTo(CheckOutcome.Failed);
        await Assert.That(result.Failures.Select(failure => failure.DataPath)).IsEquivalentTo(new string?[] { "customer.vatNumber", "lines[].code" }, CollectionOrdering.Matching);
        await Assert.That(result.Failures[0].Line).IsEqualTo(5);
        Assert.Null(result.Failures[0].Page);
    }

    [Test]
    public async Task AllFieldsShown_UndeclaredRecordFields_DontCount()
    {
        var template = Parse(WithChecks("  - allFieldsShown: true\n"));

        var report = await template.CheckAsync(
            JsonDocument.Parse("""{ "invoiceNo": "A", "total": 1, "$case": "long", "internalId": 7 }""").RootElement,
            cancellationToken: TestContext.Current!.Execution.CancellationToken);

        await Assert.That(report.Results[0].Outcome).IsEqualTo(CheckOutcome.Passed);
    }

    [Test]
    public async Task AllFieldsShown_FieldUsedUnderAFalseCondition_Counts()
    {
        // note is only printed when urgent; urgent is false here, but the template uses note.
        var template = Parse(LinesTemplate.Replace("onPage: { field: total, page: last }", "allFieldsShown: true", StringComparison.Ordinal));

        var report = await template.CheckAsync(Record(1, ", \"urgent\": false"), cancellationToken: TestContext.Current!.Execution.CancellationToken);

        await Assert.That(report.Results[1].Outcome).IsEqualTo(CheckOutcome.Passed);
    }

    [Test]
    public async Task AllFieldsShown_RowPathThatOnlyTheRecordHas_UsesTheRecordsField()
    {
        // The item has 'customer' without 'name', so the row's {{ customer.name }} binds to the record's customer.name.
        var template = Parse("""
            ---
            data:
              customer:
                name: string
              lines[]:
                customer:
                  code: string
            checks:
              - allFieldsShown: true
            ---
            # Lines

            :::table rowsFrom=lines
            | Customer | Code |
            |---|---|
            | {{ customer.name }} | {{ customer.code }} |
            :::
            """);

        var report = await template.CheckAsync(
            JsonDocument.Parse("""{ "customer": { "name": "A" }, "lines": [{ "customer": { "code": "X" } }] }""").RootElement,
            cancellationToken: TestContext.Current!.Execution.CancellationToken);

        await Assert.That(report.Results[0].Outcome).IsEqualTo(CheckOutcome.Passed);
    }

    [Test]
    public async Task AllFieldsShown_ConditionOnAnObject_DoesntUseItsFields()
    {
        var template = Parse("---\ndata:\n  customer?:\n    name: string\nchecks:\n  - allFieldsShown: true\n---\n# Customer\n\n:::if condition=\"customer\"\nHi\n:::\n");

        var report = await template.CheckAsync(JsonDocument.Parse("""{ "customer": null }""").RootElement, cancellationToken: TestContext.Current!.Execution.CancellationToken);

        await Assert.That((await Assert.That(report.Results[0].Failures).HasSingleItem()).DataPath).IsEqualTo("customer.name");
    }

    // ---- results ----

    [Test]
    public async Task Check_RecordId_IsTheReportsRecord()
    {
        var report = await Parse(LinesTemplate).CheckAsync(Record(1), new RenderSettings { RecordId = "INV-1" }, TestContext.Current!.Execution.CancellationToken);

        await Assert.That(report.Record).IsEqualTo("INV-1");
        await Assert.That(report.Template).IsEqualTo("t.md");
    }

    [Test]
    public async Task Check_BadRecord_ThrowsTheBindingError()
    {
        var error = await Assert.ThrowsExactlyAsync<DocumentTemplateException>(() =>
            Parse(LinesTemplate).CheckAsync(new { invoiceNo = "A" }, cancellationToken: TestContext.Current!.Execution.CancellationToken));

        await Assert.That(error!.Message).Contains("total", StringComparison.Ordinal);
    }

    [Test]
    public async Task Check_Cancelled_IsCancelled()
    {
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();

        await Assert.ThrowsAsync<OperationCanceledException>(() => Parse(LinesTemplate).CheckAsync(Record(1), cancellationToken: cancellation.Token));
    }

    [Test]
    public async Task ToJson_IsStableAndCamelCase()
    {
        var report = await Parse(LinesTemplate).CheckAsync(Record(12), cancellationToken: TestContext.Current!.Execution.CancellationToken);

        var json = report.ToJson();

        await Assert.That((await Parse(LinesTemplate).CheckAsync(Record(12), cancellationToken: TestContext.Current!.Execution.CancellationToken)).ToJson()).IsEqualTo(json);
        await Assert.That(json).DoesNotContain("\r", StringComparison.Ordinal);
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        await Assert.That(root.GetProperty("checkVersion").GetInt32()).IsEqualTo(2);
        await Assert.That(root.GetProperty("template").GetString()).IsEqualTo("t.md");
        await Assert.That(root.GetProperty("pages").GetInt32()).IsEqualTo(2);
        await Assert.That(root.GetProperty("passed").GetBoolean()).IsFalse();
        var first = root.GetProperty("results")[0];
        await Assert.That(first.GetProperty("kind").GetString()).IsEqualTo("pages");
        await Assert.That(first.GetProperty("outcome").GetString()).IsEqualTo("failed");
        await Assert.That(first.GetProperty("failures")[0].GetProperty("page").GetInt32()).IsEqualTo(2);
        await Assert.That(first.GetProperty("failures")[0].GetProperty("dataPath").ValueKind).IsEqualTo(JsonValueKind.Null);
    }

    [Test]
    public async Task Checks_DontChangeTheRenderedPdf()
    {
        var withChecks = Parse(LinesTemplate.ReplaceLineEndings("\n"));
        var withoutChecks = Parse(LinesTemplate.ReplaceLineEndings("\n").Replace(
            "checks:\n  - name: fits one page\n    pages: { max: 1 }\n    when: { count: lines, max: 15 }\n  - onPage: { field: total, page: last }\n",
            string.Empty,
            StringComparison.Ordinal));

        await Assert.That(withoutChecks.HasChecks).IsFalse();
        await Assert.That(withChecks.Render(Record(3))).IsEquivalentTo(withoutChecks.Render(Record(3)), CollectionOrdering.Matching);
        await Task.CompletedTask;
    }
}
