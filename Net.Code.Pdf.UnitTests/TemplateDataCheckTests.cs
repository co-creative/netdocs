using System.Text.Json;
using Net.Code.Pdf.Templating;

namespace Net.Code.Pdf.UnitTests;

/// <summary>
/// The checks a <c>data:</c> declaration enables (openspec/changes/template-data-schema, requirements "Template
/// checked against the declaration" and "Records checked before binding").
/// </summary>
public sealed class TemplateDataCheckTests
{
    private const string Declaration = """
        ---
        data:
          invoiceNo: string
          issueDate: date
          createdAt: datetime?
          total: number
          count: integer
          paid: boolean
          reference: string?
          extra: any?
          customer:
            name: string
            email: string?
          items[]:
            description: string
            amount: number
          tags[]: string
          amount: number
        ---

        """;

    // ---- Template check ----

    [Test]
    public async Task MisspeltPlaceholder_FailsNamingThePathAndLine_AndSuggestsTheDeclaredField()
    {
        var exception = ParseFails("{{ invoiceNo }}\n\nDear {{ customer.nmae }},\n");

        await Assert.That(exception.Line).IsEqualTo(BodyLine(3));
        await Assert.That(exception.Message).Contains("'customer.nmae'", StringComparison.Ordinal);
        await Assert.That(exception.Message).Contains($"line {BodyLine(3)}", StringComparison.Ordinal);
        await Assert.That(exception.Message).Contains("Did you mean 'customer.name'?", StringComparison.Ordinal);
    }

    [Test]
    public async Task UndeclaredTopLevelField_FailsWithASuggestion()
    {
        var exception = ParseFails("{{ invoiceNumber }}\n");

        await Assert.That(exception.Message).Contains("'invoiceNumber' is not declared", StringComparison.Ordinal);
        await Assert.That(exception.Message).DoesNotContain("Did you mean", StringComparison.Ordinal);
        await Assert.That(ParseFails("{{ invoiceN }}\n").Message).Contains("Did you mean 'invoiceNo'?", StringComparison.Ordinal);
    }

    [Test]
    public async Task FilterOnTheWrongType_FailsStatingWhatTheFilterNeedsAndTheDeclaredType()
    {
        var exception = ParseFails("Ref: {{ reference | currency:EUR }}\n");

        await Assert.That(exception.Line).IsEqualTo(BodyLine(1));
        await Assert.That(exception.Message).Contains("Filter 'currency' needs a number, but 'reference' is declared as string.", StringComparison.Ordinal);
    }

    [Test]
    [Arguments("{{ invoiceNo | number }}", "Filter 'number' needs a number, but 'invoiceNo' is declared as string.")]
    [Arguments("{{ paid | percent }}", "Filter 'percent' needs a number, but 'paid' is declared as boolean.")]
    [Arguments("{{ invoiceNo | date }}", "Filter 'date' needs a date or datetime, but 'invoiceNo' is declared as string.")]
    [Arguments("{{ total | date:yyyy }}", "Filter 'date' needs a date or datetime, but 'total' is declared as number.")]
    public async Task FilterNeedsASuitableType(string body, string message)
    {
        await Assert.That(ParseFails(body + "\n").Message).Contains(message, StringComparison.Ordinal);
    }

    [Test]
    [Arguments("{{ customer }}")]
    [Arguments("{{ customer | default:\"-\" }}")]
    [Arguments("{{ customer | currency:EUR }}")]
    [Arguments("{{ record.customer }}")]
    public async Task PlaceholderOnAnObject_FailsNamingItsFields(string body)
    {
        var exception = ParseFails("Intro\n\n" + body + "\n");

        await Assert.That(exception.Line).IsEqualTo(BodyLine(3));
        await Assert.That(exception.Message).Contains("is declared as an object and can't be printed; print one of its fields:", StringComparison.Ordinal);
        var prefix = body.Contains("record.", StringComparison.Ordinal) ? "record.customer" : "customer";
        await Assert.That(exception.Message).Contains($"'{prefix}.name', '{prefix}.email'.", StringComparison.Ordinal);
    }

    [Test]
    [Arguments("{{ items }}", "Field 'items' is declared as an array and can't be printed; repeat its items with ':::table rowsFrom=items', or print one item, such as 'items.0.description'.")]
    [Arguments("{{ tags | default:\"-\" }}", "Field 'tags' is declared as an array and can't be printed; repeat its items with ':::table rowsFrom=tags', or print one item, such as 'tags.0'.")]
    [Arguments("{{ items.0 }}", "Field 'items.0' is declared as an object and can't be printed; print one of its fields: 'items.0.description', 'items.0.amount'.")]
    [Arguments("[link]({{ customer }})", "Field 'customer' is declared as an object")]
    public async Task PlaceholderOnAnArrayOrAnItem_Fails(string body, string message)
    {
        await Assert.That(ParseFails(body + "\n").Message).Contains(message, StringComparison.Ordinal);
    }

    [Test]
    public void ObjectsAndArrays_InConditionsAndRowsFrom_AndBelowAny_StillParse()
    {
        Parse(":::if condition=\"customer\"\nYes\n:::\n\n:::if condition=\"items\"\nYes\n:::\n\n{{ extra }} {{ extra.anything }}\n");
    }

    [Test]
    public void SuitableFilters_DefaultOnAnyField_AndAnyWithEveryFilter_Parse()
    {
        Parse("""
            {{ total | currency:EUR }} {{ count | number }} {{ count | percent }} {{ total | number:2 }}
            {{ issueDate | date:d MMMM yyyy }} {{ createdAt | date:HH:mm }}
            {{ reference | default:"-" }} {{ paid | default:"no" }} {{ customer.email | default:"" }}
            {{ extra | currency:EUR }} {{ extra | date }} {{ extra.deep.path }} {{ Customer.Name }}
            {{ items.0.amount | currency:EUR }} {{ tags.1 }}
            """);
    }

    [Test]
    public void RowField_ResolvesAgainstTheItem()
    {
        Parse("""
            :::table rowsFrom=items
            | Description | Amount |
            |---|---:|
            | {{ description }} | {{ amount | currency:EUR }} |
            :::
            """);
    }

    [Test]
    public void RowField_FallsBackToTheRecord_AndRecordPrefixAddressesTheRecord()
    {
        Parse("""
            :::table rowsFrom=items
            | Invoice | Item | Total |
            |---|---|---|
            | {{ invoiceNo }} | {{ description }} | {{ record.total | currency:EUR }} |
            :::
            """);
    }

    [Test]
    public async Task RecordPrefixedPath_DoesNotResolveAgainstTheItem()
    {
        var exception = ParseFails("""
            :::table rowsFrom=items
            | Item |
            |---|
            | {{ record.description }} |
            :::
            """);

        await Assert.That(exception.Message).Contains("'record.description' is not declared", StringComparison.Ordinal);
    }

    [Test]
    public async Task MisspeltRowField_SuggestsTheItemsField()
    {
        var exception = ParseFails("""
            :::table rowsFrom=items
            | Item |
            |---|
            | {{ descripton }} |
            :::
            """);

        await Assert.That(exception.Line).IsEqualTo(BodyLine(4));
        await Assert.That(exception.Message).Contains("Did you mean 'description'?", StringComparison.Ordinal);
    }

    [Test]
    public async Task HeaderOfADataDrivenTable_BindsAgainstTheRecord()
    {
        var exception = ParseFails("""
            :::table rowsFrom=items
            | {{ description }} |
            |---|
            | {{ description }} |
            :::
            """);

        await Assert.That(exception.Line).IsEqualTo(BodyLine(2));
        await Assert.That(exception.Message).Contains("'description' is not declared", StringComparison.Ordinal);
    }

    [Test]
    public async Task RowsFromThatIsNotAnArray_Fails()
    {
        var exception = ParseFails(":::table rowsFrom=customer\n| A |\n|---|\n| {{ name }} |\n:::\n");

        await Assert.That(exception.Line).IsEqualTo(BodyLine(1));
        await Assert.That(exception.Message).Contains("Table rows source 'customer' must be an array, but it is declared as an object.", StringComparison.Ordinal);
    }

    [Test]
    public async Task UndeclaredRowsFrom_FailsWithASuggestion()
    {
        var exception = ParseFails(":::table rowsFrom=itemz\n| A |\n|---|\n| {{ amount }} |\n:::\n");

        await Assert.That(exception.Message).Contains("Table rows source 'itemz' is not declared", StringComparison.Ordinal);
        await Assert.That(exception.Message).Contains("Did you mean 'items'?", StringComparison.Ordinal);
    }

    [Test]
    public void RowsFromAValueArray_HasOnlyTheRecordsFields()
    {
        Parse(":::table rowsFrom=tags\n| A |\n|---|\n| {{ invoiceNo }} |\n:::\n");
        ParseFails(":::table rowsFrom=tags\n| A |\n|---|\n| {{ description }} |\n:::\n");
    }

    [Test]
    public async Task Condition_MustNameADeclaredField()
    {
        Parse(":::if condition=customer\n{{ customer.name }}\n:::\n\n:::if condition=\"not reference\"\nNo reference\n:::\n\n:::if condition=items\nItems\n:::\n");

        var exception = ParseFails("Intro\n\n:::if condition=!refrence\nNo reference\n:::\n");

        await Assert.That(exception.Line).IsEqualTo(BodyLine(3));
        await Assert.That(exception.Message).Contains("Condition path 'refrence' is not declared", StringComparison.Ordinal);
        await Assert.That(exception.Message).Contains("Did you mean 'reference'?", StringComparison.Ordinal);
    }

    [Test]
    [Arguments("![logo]({{ logo }})")]
    [Arguments(":::image path=\"{{ logo }}\"\n:::")]
    [Arguments("See [the site]({{ logo }}).")]
    [Arguments("See [the site](https://example.com/{{ logo }}).")]
    public async Task ImagePathsAndLinkDestinations_MustNameDeclaredFields(string body)
    {
        var exception = ParseFails(body + "\n");

        await Assert.That(exception.Message).Contains("'logo' is not declared", StringComparison.Ordinal);
    }

    [Test]
    public async Task DocumentTitle_MustNameDeclaredFields()
    {
        var markdown = Declaration.Replace("data:", "documentTitle: \"Invoice {{ invoiceN }}\"\ndata:", StringComparison.Ordinal) + "Body\n";

        var exception = Assert.ThrowsExactly<DocumentTemplateException>(() => DocumentTemplate.Parse(markdown));

        await Assert.That(exception.Line).IsEqualTo(2);
        await Assert.That(exception.Message).Contains("Did you mean 'invoiceNo'?", StringComparison.Ordinal);
    }

    [Test]
    public async Task PlaceholdersInsideBlocks_AreChecked()
    {
        await Assert.That(ParseFails("> quoted {{ nope }}\n").Message).Contains("'nope'", StringComparison.Ordinal);
        await Assert.That(ParseFails("- item {{ nope }}\n").Message).Contains("'nope'", StringComparison.Ordinal);
        await Assert.That(ParseFails(":::if condition=paid\n# {{ nope }}\n:::\n").Message).Contains("'nope'", StringComparison.Ordinal);
        await Assert.That(ParseFails("```\n{{ nope }}\n```\n").Message).Contains("'nope'", StringComparison.Ordinal);
        await Assert.That(ParseFails(":::paragraph\n{{ nope }}\n:::\n").Message).Contains("'nope'", StringComparison.Ordinal);
        await Assert.That(ParseFails("| A |\n|---|\n| {{ nope }} |\n").Message).Contains("'nope'", StringComparison.Ordinal);
    }

    [Test]
    public void WithoutDeclaration_NothingIsChecked()
    {
        DocumentTemplate.Parse("{{ anything | currency:EUR }} {{ other.path | date }}\n");
    }

    // ---- Record check ----

    [Test]
    public async Task TwoProblemsInOneRecord_FailWithOneErrorNamingTheRecordAndBothPaths()
    {
        var template = Parse("{{ invoiceNo | default:\"-\" }}\n");
        var record = ValidRecord();
        record.Remove("invoiceNo");
        record["items"]!.AsArray()[1]!["amount"] = "ten";

        var exception = Assert.ThrowsExactly<DocumentTemplateException>(() => template.Render(record));

        await Assert.That(exception.Record).IsEqualTo("1");
        await Assert.That(exception.Message).Contains("Record 1", StringComparison.Ordinal);
        await Assert.That(exception.Errors.Count).IsEqualTo(2);
        await Assert.That(exception.Errors[0]).Contains("'invoiceNo' is missing", StringComparison.Ordinal);
        await Assert.That(exception.Errors[0]).Contains("for record 1", StringComparison.Ordinal);
        await Assert.That(exception.Errors[0]).Contains("at line 3", StringComparison.Ordinal);
        await Assert.That(exception.Errors[1]).Contains("'items[1].amount' should be a number, but is the string \"ten\"", StringComparison.Ordinal);
        await Assert.That(exception.Errors[1]).Contains("at line 16", StringComparison.Ordinal);
        await Assert.That(exception.Message).Contains("'invoiceNo' is missing", StringComparison.Ordinal);
        await Assert.That(exception.Message).Contains("'items[1].amount'", StringComparison.Ordinal);
        await Assert.That(exception.Line).IsEqualTo(3);
    }

    [Test]
    public async Task ExtraField_Renders()
    {
        var record = ValidRecord();
        record["internalId"] = 42;

        await Assert.That(Parse("{{ invoiceNo }}\n").Render(record)).IsNotEmpty();
    }

    [Test]
    public async Task ValidRecord_WithOptionalFieldsMissingOrNull_Renders()
    {
        var record = ValidRecord();
        record.Remove("createdAt");
        record["reference"] = null;
        record["customer"]!.AsObject().Remove("email");

        await Assert.That(Parse("{{ invoiceNo }}\n").Render(record)).IsNotEmpty();
    }

    [Test]
    public async Task PropertyNames_MatchIgnoringCase_AsBindingDoes()
    {
        var record = ValidRecord();
        var number = record["invoiceNo"]!.GetValue<string>();
        record.Remove("invoiceNo");
        record["InvoiceNO"] = number;

        await Assert.That(Parse("{{ invoiceNo }}\n").Render(record)).IsNotEmpty();
    }

    [Test]
    [Arguments("invoiceNo", "null", "'invoiceNo' is null, but it is required")]
    [Arguments("invoiceNo", "12", "'invoiceNo' should be a string, but is the number 12")]
    [Arguments("total", "\"12.50\"", "'total' should be a number, but is the string \"12.50\"")]
    [Arguments("count", "2.5", "'count' should be a whole number, but is the number 2.5")]
    [Arguments("paid", "\"yes\"", "'paid' should be true or false, but is the string \"yes\"")]
    [Arguments("issueDate", "\"10/02/2026\"", "'issueDate' should be an ISO-8601 date string")]
    [Arguments("issueDate", "\"2026-02-10T10:00:00\"", "'issueDate' should be an ISO-8601 date string")]
    [Arguments("createdAt", "\"2026-02-10\"", "'createdAt' should be an ISO-8601 date-time string")]
    [Arguments("customer", "\"Contoso\"", "'customer' should be an object, but is the string \"Contoso\"")]
    [Arguments("items", "{}", "'items' should be an array, but is an object")]
    [Arguments("tags", "[\"a\", 1]", "'tags[1]' should be a string, but is the number 1")]
    [Arguments("tags", "[null]", "'tags[0]' is null")]
    [Arguments("items", "[\"x\"]", "'items[0]' should be an object, but is the string \"x\"")]
    [Arguments("items", "[{\"amount\": 1}]", "'items[0].description' is missing")]
    public async Task ValueOfTheWrongType_FailsWithItsPath(string field, string json, string problem)
    {
        var record = ValidRecord();
        record[field] = System.Text.Json.Nodes.JsonNode.Parse(json);

        var exception = Assert.ThrowsExactly<DocumentTemplateException>(() => Parse("{{ invoiceNo | default:\"-\" }}\n").Render(record));

        await Assert.That(await Assert.That(exception.Errors).HasSingleItem()).Contains(problem, StringComparison.Ordinal);
    }

    [Test]
    [Arguments("count", "3.0")]
    [Arguments("count", "1e2")]
    [Arguments("createdAt", "\"2026-02-10T14:30\"")]
    [Arguments("createdAt", "\"2026-02-10T14:30:00.125\"")]
    [Arguments("createdAt", "\"2026-02-10T14:30:00Z\"")]
    [Arguments("createdAt", "\"2026-02-10T14:30:00+01:00\"")]
    [Arguments("extra", "{\"anything\": [1, \"two\"]}")]
    public async Task ValuesOfTheirDeclaredType_Pass(string field, string json)
    {
        var record = ValidRecord();
        record[field] = System.Text.Json.Nodes.JsonNode.Parse(json);

        await Assert.That(Parse("{{ invoiceNo }}\n").Render(record)).IsNotEmpty();
    }

    [Test]
    public async Task Validate_ReportsEveryProblemOfEveryRecord()
    {
        var bad = ValidRecord();
        bad.Remove("total");
        bad["paid"] = "no";

        var result = Parse("{{ invoiceNo }}\n").Validate([ValidRecord(), bad]);

        await Assert.That(result.IsValid).IsFalse();
        await Assert.That(result.Errors.Count).IsEqualTo(2);
        foreach (var error in result.Errors)
        {
            await Assert.That(error).Contains("for record 2", StringComparison.Ordinal);
        }
    }

    [Test]
    public async Task WithoutDeclaration_NumericStringsStillFormatAsNumbers()
    {
        var pdf = DocumentTemplate.Parse("{{ total | number:2 }}\n").Render(JsonDocument.Parse("{\"total\": \"12.5\"}").RootElement);

        await Assert.That(pdf).IsNotEmpty();
    }

    internal static System.Text.Json.Nodes.JsonObject ValidRecord()
    {
        return System.Text.Json.Nodes.JsonNode.Parse("""
            {
              "invoiceNo": "INV-1",
              "issueDate": "2026-02-10",
              "createdAt": "2026-02-10T09:00:00",
              "total": 12.5,
              "count": 3,
              "paid": true,
              "reference": "PO-1",
              "customer": { "name": "Contoso", "email": "ap@contoso.example" },
              "items": [ { "description": "A", "amount": 1 }, { "description": "B", "amount": 2.5 } ],
              "tags": [ "x", "y" ],
              "amount": 3.5
            }
            """)!.AsObject();
    }

    private static int BodyLine(int line) => Declaration.Split('\n').Length - 1 + line;

    private static DocumentTemplate Parse(string body)
    {
        return DocumentTemplate.Parse(Declaration + body, new Net.Code.Pdf.Templating.Abstractions.TemplateOptions { Name = "t.md" });
    }

    private static DocumentTemplateException ParseFails(string body)
    {
        return Assert.ThrowsExactly<DocumentTemplateException>(() => Parse(body));
    }
}
