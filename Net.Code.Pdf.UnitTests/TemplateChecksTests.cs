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
        Assert.Throws<DocumentTemplateException>(() => Parse(template));

    private static string WithChecks(string checks, string data = "  total: number\n  invoiceNo: string\n") =>
        $"---\ndata:\n{data}checks:\n{checks}---\n# {{{{ invoiceNo }}}}\n\nTotal {{{{ total }}}}\n";

    // ---- Parsing ----

    [Fact]
    public async Task Parse_ValidChecks_GivesTwoChecks()
    {
        var template = Parse(LinesTemplate);

        Assert.True(template.HasChecks);
        Assert.Equal(2, (await template.CheckAsync(Record(1), cancellationToken: TestContext.Current.CancellationToken)).Results.Count);
    }

    [Fact]
    public void Parse_TemplateWithoutChecks_HasNone()
    {
        Assert.False(Parse("# Hi\n").HasChecks);
    }

    [Fact]
    public async Task Check_TemplateWithoutChecks_GivesNoResults()
    {
        var report = await Parse("# Hi {{ name }}\n").CheckAsync(new { name = "x" }, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Empty(report.Results);
        Assert.True(report.Passed);
        Assert.Equal(1, report.PageCount);
    }

    [Fact]
    public void Parse_MisspeltKind_NamesTheLineAndSuggestsTheKind()
    {
        var error = ParseFails(WithChecks("  - onpage: { field: total, page: 1 }\n"));

        Assert.Equal(6, error.Line);
        Assert.Contains("Did you mean 'onPage'?", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Parse_UnknownField_NamesTheLineAndSuggestsTheField()
    {
        var error = ParseFails(WithChecks("  - name: total\n    shown: [totl]\n"));

        Assert.Equal(7, error.Line);
        Assert.Contains("'totl'", error.Message, StringComparison.Ordinal);
        Assert.Contains("Did you mean 'total'?", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Parse_UnknownEventCode_SuggestsTheCode()
    {
        var error = ParseFails(WithChecks("  - noEvents: [OVERFLW]\n"));

        Assert.Equal(6, error.Line);
        Assert.Contains("Did you mean 'OVERFLOW'?", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Parse_NoFontFallbackEvent_TheCodesAreTheReportsCodes()
    {
        var error = ParseFails(WithChecks("  - noEvents: [FONT_FALLBACK]\n"));

        Assert.Contains("OVERFLOW, PAGE_BREAK, HEADER_REPEATED, WIDOW, ORPHAN", error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("  - pages: { }\n", "pages takes one of 'max' and 'exactly'")]
    [InlineData("  - pages: { max: 0 }\n", "pages.max takes a whole number from 1")]
    [InlineData("  - pages: { maxi: 1 }\n", "Did you mean 'max'?")]
    [InlineData("  - pages: 1\n", "pages takes a map")]
    [InlineData("  - onPage: { field: total }\n", "onPage needs a 'page'")]
    [InlineData("  - onPage: { field: total, page: middle }\n", "'first', 'last' or a page number")]
    [InlineData("  - shown: []\n", "shown names no field")]
    [InlineData("  - allFieldsShown: false\n", "allFieldsShown takes 'true'")]
    [InlineData("  - name: x\n", "The check has no kind")]
    [InlineData("  - pages: { max: 1 }\n    shown: [total]\n", "A check has one kind")]
    [InlineData("  - pages:\n      max: 1\n", "has no value")]
    [InlineData("  - shown: [total]\n      name: x\n", "doesn't line up")]
    [InlineData("  - shown: [total]\n    when: { count: total, max: 1 }\n", "not an array")]
    [InlineData("  - shown: [total.amount]\n", "has no 'amount'")]
    public void Parse_InvalidCheck_FailsWithTheReason(string checks, string expected)
    {
        var error = ParseFails(WithChecks(checks));

        Assert.Contains(expected, error.Message, StringComparison.Ordinal);
        Assert.True(error.Line >= 6, $"line {error.Line}");
    }

    [Fact]
    public void Parse_ArrayFieldWithoutItems_AsksForBrackets()
    {
        var error = ParseFails(LinesTemplate.Replace("onPage: { field: total, page: last }", "shown: [lines.amount]", StringComparison.Ordinal));

        Assert.Contains("'lines[].amount'", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Parse_EmptyChecksSection_Fails()
    {
        var error = ParseFails("---\nchecks:\n---\n# Hi\n");

        Assert.Equal(2, error.Line);
        Assert.Contains("no checks", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Parse_ExpressionInWhen_FailsStatingTheAcceptedForms()
    {
        var error = ParseFails(WithChecks("  - pages: { max: 1 }\n    when: lines.count * 2 > 10\n"));

        Assert.Equal(7, error.Line);
        Assert.Contains("'when: field', 'when: not field', 'when: field == value'", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Parse_WithoutDataDeclaration_AcceptsAnyFieldPath()
    {
        var template = Parse("---\nchecks:\n  - shown: [customer.name, \"lines[].amount\"]\n---\n# {{ customer.name }}\n");

        Assert.True(template.HasChecks);
    }

    [Fact]
    public void Parse_ChecksAtColumnZero_AreAccepted()
    {
        var template = Parse("---\nchecks:\n- pages: { max: 1 }\n- noEvents: all\n---\n# Hi\n");

        Assert.True(template.HasChecks);
    }

    [Fact]
    public void Parse_ChecksBeforeData_AreValidatedAgainstIt()
    {
        var error = ParseFails("---\nchecks:\n  - shown: [nme]\ndata:\n  name: string\n---\n# {{ name }}\n");

        Assert.Equal(3, error.Line);
        Assert.Contains("Did you mean 'name'?", error.Message, StringComparison.Ordinal);
    }

    // ---- pages ----

    [Fact]
    public async Task Pages_RecordOnTwoPages_FailsStatingTwoPagesMaxOne()
    {
        var report = await Parse(LinesTemplate).CheckAsync(Record(12), cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(2, report.PageCount);
        var result = report.Results[0];
        Assert.Equal("fits one page", result.Name);
        Assert.Equal(CheckKind.Pages, result.Kind);
        Assert.Equal(11, result.Line);
        Assert.Equal(CheckOutcome.Failed, result.Outcome);
        var failure = Assert.Single(result.Failures);
        Assert.Equal("2 pages, max 1", failure.Message);
        Assert.Equal(2, failure.Page);
        Assert.StartsWith("2 pages, max 1 (page 2", result.Message, StringComparison.Ordinal);
        Assert.False(report.Passed);
    }

    [Fact]
    public async Task Pages_RecordWithMoreLinesThanWhenAllows_IsSkipped()
    {
        var report = await Parse(LinesTemplate).CheckAsync(Record(20), cancellationToken: TestContext.Current.CancellationToken);

        var result = report.Results[0];
        Assert.Equal(CheckOutcome.Skipped, result.Outcome);
        Assert.Equal("when: lines has 20 items, max 15", result.Message);
        Assert.Empty(result.Failures);
    }

    [Fact]
    public async Task Pages_RecordOnOnePage_Passes()
    {
        var report = await Parse(LinesTemplate).CheckAsync(Record(2), cancellationToken: TestContext.Current.CancellationToken);

        Assert.All(report.Results, result => Assert.Equal(CheckOutcome.Passed, result.Outcome));
        Assert.Null(report.Results[0].Message);
        Assert.True(report.Passed);
    }

    [Fact]
    public async Task Pages_Exactly_FailsWithFewerPages()
    {
        var template = Parse(WithChecks("  - pages: { exactly: 2 }\n"));

        var report = await template.CheckAsync(new { invoiceNo = "A", total = 1 }, cancellationToken: TestContext.Current.CancellationToken);

        var failure = Assert.Single(report.Results[0].Failures);
        Assert.Equal("1 page, expected exactly 2", failure.Message);
        Assert.Null(failure.Page);
        Assert.Equal("pages", report.Results[0].Name);
    }

    [Fact]
    public async Task When_CountMin_SkipsBelowTheMinimum()
    {
        var template = Parse(LinesTemplate.Replace("when: { count: lines, max: 15 }", "when: { count: lines, min: 5 }", StringComparison.Ordinal));

        var report = await template.CheckAsync(Record(2), cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(CheckOutcome.Skipped, report.Results[0].Outcome);
        Assert.Equal("when: lines has 2 items, min 5", report.Results[0].Message);
    }

    [Theory]
    [InlineData("urgent", ", \"urgent\": true", CheckOutcome.Passed)]
    [InlineData("urgent", ", \"urgent\": false", CheckOutcome.Skipped)]
    [InlineData("urgent", "", CheckOutcome.Skipped)]
    [InlineData("not urgent", "", CheckOutcome.Passed)]
    [InlineData("not urgent", ", \"urgent\": true", CheckOutcome.Skipped)]
    [InlineData("note == 'paid'", ", \"note\": \"paid\"", CheckOutcome.Passed)]
    [InlineData("note == 'paid'", ", \"note\": \"open\"", CheckOutcome.Skipped)]
    [InlineData("note != 'paid'", "", CheckOutcome.Passed)]
    [InlineData("note", ", \"note\": \"\"", CheckOutcome.Skipped)]
    public async Task When_Field_IsTrueAsTheTemplatesConditions(string when, string extra, CheckOutcome expected)
    {
        var template = Parse(LinesTemplate.Replace("when: { count: lines, max: 15 }", $"when: {when}", StringComparison.Ordinal));

        var report = await template.CheckAsync(Record(1, extra), cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(expected, report.Results[0].Outcome);
    }

    // ---- onPage ----

    [Fact]
    public async Task OnPage_TotalOnTheLastPage_Passes()
    {
        var report = await Parse(LinesTemplate).CheckAsync(Record(20), cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(CheckOutcome.Passed, report.Results[1].Outcome);
        Assert.Equal("onPage", report.Results[1].Name);
    }

    [Fact]
    public async Task OnPage_FieldOnAnotherPage_FailsNamingWhereItIs()
    {
        var template = Parse(LinesTemplate.Replace("page: last }", "page: first }", StringComparison.Ordinal));

        var report = await template.CheckAsync(Record(20), cancellationToken: TestContext.Current.CancellationToken);

        var failure = Assert.Single(report.Results[1].Failures);
        Assert.Equal(2, failure.Page);
        Assert.Equal(27, failure.Line);
        Assert.Equal("total", failure.DataPath);
        Assert.Equal("'total' is on page 2, not on the first page (page 1)", failure.Message);
    }

    [Fact]
    public async Task OnPage_EveryItem_MustBeOnThePage()
    {
        var template = Parse(LinesTemplate.Replace("field: total, page: last", "field: \"lines[].amount\", page: 1", StringComparison.Ordinal));

        var report = await template.CheckAsync(Record(20), cancellationToken: TestContext.Current.CancellationToken);

        var result = report.Results[1];
        Assert.Equal(CheckOutcome.Failed, result.Outcome);
        Assert.All(result.Failures, failure => Assert.Equal(2, failure.Page));
        Assert.Equal("lines[19].amount", result.Failures[^1].DataPath);
        Assert.Contains("; and ", result.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task OnPage_PageThatDoesntExist_Fails()
    {
        var template = Parse(LinesTemplate.Replace("page: last }", "page: 3 }", StringComparison.Ordinal));

        var report = await template.CheckAsync(Record(2), cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal("page 3 doesn't exist: the document has 1 page", report.Results[1].Failures[0].Message);
    }

    // ---- shown ----

    [Fact]
    public async Task Shown_MatchesByDataPathNotByText()
    {
        // The amount 1 is printed as "1.00" and the total 1 too: both are found by their path.
        var template = Parse(LinesTemplate.Replace("onPage: { field: total, page: last }", "shown: [total, \"lines[].amount\", invoiceNo]", StringComparison.Ordinal));

        var report = await template.CheckAsync(Record(3), cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(CheckOutcome.Passed, report.Results[1].Outcome);
    }

    [Fact]
    public async Task Shown_MissingOptionalField_IsNotShown()
    {
        var template = Parse(LinesTemplate.Replace("onPage: { field: total, page: last }", "shown: [note]", StringComparison.Ordinal));

        var report = await template.CheckAsync(Record(1, ", \"urgent\": false"), cancellationToken: TestContext.Current.CancellationToken);

        var failure = Assert.Single(report.Results[1].Failures);
        Assert.Equal("'note' is not shown", failure.Message);
        Assert.Equal("note", failure.DataPath);
        Assert.Null(failure.Page);
    }

    [Fact]
    public async Task Shown_DefaultFilterText_CountsAsShown()
    {
        var template = Parse(LinesTemplate.Replace("onPage: { field: total, page: last }", "shown: [note]", StringComparison.Ordinal));

        var report = await template.CheckAsync(Record(1, ", \"urgent\": true"), cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(CheckOutcome.Passed, report.Results[1].Outcome);
    }

    [Fact]
    public async Task Shown_EmptyArray_Passes()
    {
        var template = Parse(LinesTemplate.Replace("onPage: { field: total, page: last }", "shown: [\"lines[].description\"]", StringComparison.Ordinal));

        var report = await template.CheckAsync(Record(0), cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(CheckOutcome.Passed, report.Results[1].Outcome);
    }

    [Fact]
    public async Task Shown_ObjectPath_CoversTheFieldsUnderIt()
    {
        var template = Parse("---\nchecks:\n  - shown: [customer, \"lines[1]\"]\n---\n# {{ customer.name }}\n\n:::table rowsFrom=lines\n| A |\n|---|\n| {{ a }} |\n:::\n");

        var report = await template.CheckAsync(
            JsonDocument.Parse("""{ "Customer": { "Name": "Ann" }, "lines": [{ "a": "x" }, { "a": "y" }] }""").RootElement,
            cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(CheckOutcome.Passed, report.Results[0].Outcome);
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

    [Fact]
    public async Task NoEvents_Overflow_FailsNamingThePageTheTablesLineAndTheField()
    {
        var record = JsonDocument.Parse("""{ "customer": { "name": "Averyveryveryverylongcustomernamewithoutspaces" }, "items": [{ "description": "a" }] }""").RootElement;

        var report = await Parse(NarrowColumnTemplate).CheckAsync(record, cancellationToken: TestContext.Current.CancellationToken);

        var result = report.Results[0];
        Assert.Equal(CheckOutcome.Failed, result.Outcome);
        var failure = result.Failures[0];
        Assert.Equal(1, failure.Page);
        Assert.Equal(13, failure.Line);
        Assert.Equal("customer.name", failure.DataPath);
        Assert.StartsWith("OVERFLOW: A word is broken", failure.Message, StringComparison.Ordinal);
        Assert.Contains("(page 1, line 13, customer.name)", result.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task NoEvents_ShortName_Passes()
    {
        var record = JsonDocument.Parse("""{ "customer": { "name": "Ann" }, "items": [{ "description": "a" }] }""").RootElement;

        var report = await Parse(NarrowColumnTemplate).CheckAsync(record, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(CheckOutcome.Passed, report.Results[0].Outcome);
    }

    [Fact]
    public async Task NoEvents_All_IgnoresPageBreaksAndRepeatedHeaders()
    {
        var template = Parse(LinesTemplate.Replace("onPage: { field: total, page: last }", "noEvents: all", StringComparison.Ordinal));

        var layout = await template.LayoutAsync(Record(20), cancellationToken: TestContext.Current.CancellationToken);
        var report = await template.CheckAsync(Record(20), cancellationToken: TestContext.Current.CancellationToken);

        Assert.Contains(layout.Events, layoutEvent => layoutEvent.Type == LayoutEventType.PageBreak);
        Assert.Equal(CheckOutcome.Passed, report.Results[1].Outcome);
    }

    [Fact]
    public async Task NoEvents_PageBreak_FailsWhenListed()
    {
        var template = Parse(LinesTemplate.Replace("onPage: { field: total, page: last }", "noEvents: [PAGE_BREAK]", StringComparison.Ordinal));

        var report = await template.CheckAsync(Record(20), cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(CheckOutcome.Failed, report.Results[1].Outcome);
        Assert.StartsWith("PAGE_BREAK", report.Results[1].Failures[0].Message, StringComparison.Ordinal);
    }

    // ---- allFieldsShown ----

    [Fact]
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
            cancellationToken: TestContext.Current.CancellationToken);

        var result = report.Results[0];
        Assert.Equal(CheckOutcome.Failed, result.Outcome);
        Assert.Equal(["customer.vatNumber", "lines[].code"], result.Failures.Select(failure => failure.DataPath));
        Assert.Equal(5, result.Failures[0].Line);
        Assert.Null(result.Failures[0].Page);
    }

    [Fact]
    public async Task AllFieldsShown_UndeclaredRecordFields_DontCount()
    {
        var template = Parse(WithChecks("  - allFieldsShown: true\n"));

        var report = await template.CheckAsync(
            JsonDocument.Parse("""{ "invoiceNo": "A", "total": 1, "$case": "long", "internalId": 7 }""").RootElement,
            cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(CheckOutcome.Passed, report.Results[0].Outcome);
    }

    [Fact]
    public async Task AllFieldsShown_FieldUsedUnderAFalseCondition_Counts()
    {
        // note is only printed when urgent; urgent is false here, but the template uses note.
        var template = Parse(LinesTemplate.Replace("onPage: { field: total, page: last }", "allFieldsShown: true", StringComparison.Ordinal));

        var report = await template.CheckAsync(Record(1, ", \"urgent\": false"), cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(CheckOutcome.Passed, report.Results[1].Outcome);
    }

    [Fact]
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
            cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(CheckOutcome.Passed, report.Results[0].Outcome);
    }

    [Fact]
    public async Task AllFieldsShown_ConditionOnAnObject_DoesntUseItsFields()
    {
        var template = Parse("---\ndata:\n  customer?:\n    name: string\nchecks:\n  - allFieldsShown: true\n---\n# Customer\n\n:::if condition=\"customer\"\nHi\n:::\n");

        var report = await template.CheckAsync(JsonDocument.Parse("""{ "customer": null }""").RootElement, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal("customer.name", Assert.Single(report.Results[0].Failures).DataPath);
    }

    // ---- results ----

    [Fact]
    public async Task Check_RecordId_IsTheReportsRecord()
    {
        var report = await Parse(LinesTemplate).CheckAsync(Record(1), new RenderSettings { RecordId = "INV-1" }, TestContext.Current.CancellationToken);

        Assert.Equal("INV-1", report.Record);
        Assert.Equal("t.md", report.Template);
    }

    [Fact]
    public async Task Check_BadRecord_ThrowsTheBindingError()
    {
        var error = await Assert.ThrowsAsync<DocumentTemplateException>(() =>
            Parse(LinesTemplate).CheckAsync(new { invoiceNo = "A" }, cancellationToken: TestContext.Current.CancellationToken));

        Assert.Contains("total", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Check_Cancelled_IsCancelled()
    {
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Parse(LinesTemplate).CheckAsync(Record(1), cancellationToken: cancellation.Token));
    }

    [Fact]
    public async Task ToJson_IsStableAndCamelCase()
    {
        var report = await Parse(LinesTemplate).CheckAsync(Record(12), cancellationToken: TestContext.Current.CancellationToken);

        var json = report.ToJson();

        Assert.Equal(json, (await Parse(LinesTemplate).CheckAsync(Record(12), cancellationToken: TestContext.Current.CancellationToken)).ToJson());
        Assert.DoesNotContain("\r", json, StringComparison.Ordinal);
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        Assert.Equal(1, root.GetProperty("checkVersion").GetInt32());
        Assert.Equal("t.md", root.GetProperty("template").GetString());
        Assert.Equal(2, root.GetProperty("pages").GetInt32());
        Assert.False(root.GetProperty("passed").GetBoolean());
        var first = root.GetProperty("results")[0];
        Assert.Equal("pages", first.GetProperty("kind").GetString());
        Assert.Equal("failed", first.GetProperty("outcome").GetString());
        Assert.Equal(2, first.GetProperty("failures")[0].GetProperty("page").GetInt32());
        Assert.Equal(JsonValueKind.Null, first.GetProperty("failures")[0].GetProperty("dataPath").ValueKind);
    }

    [Fact]
    public async Task Checks_DontChangeTheRenderedPdf()
    {
        var withChecks = Parse(LinesTemplate.ReplaceLineEndings("\n"));
        var withoutChecks = Parse(LinesTemplate.ReplaceLineEndings("\n").Replace(
            "checks:\n  - name: fits one page\n    pages: { max: 1 }\n    when: { count: lines, max: 15 }\n  - onPage: { field: total, page: last }\n",
            string.Empty,
            StringComparison.Ordinal));

        Assert.False(withoutChecks.HasChecks);
        Assert.Equal(withoutChecks.Render(Record(3)), withChecks.Render(Record(3)));
        await Task.CompletedTask;
    }
}
