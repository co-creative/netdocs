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

    [Fact]
    public void MisspeltPlaceholder_FailsNamingThePathAndLine_AndSuggestsTheDeclaredField()
    {
        var exception = ParseFails("{{ invoiceNo }}\n\nDear {{ customer.nmae }},\n");

        Assert.Equal(BodyLine(3), exception.Line);
        Assert.Contains("'customer.nmae'", exception.Message, StringComparison.Ordinal);
        Assert.Contains($"line {BodyLine(3)}", exception.Message, StringComparison.Ordinal);
        Assert.Contains("Did you mean 'customer.name'?", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void UndeclaredTopLevelField_FailsWithASuggestion()
    {
        var exception = ParseFails("{{ invoiceNumber }}\n");

        Assert.Contains("'invoiceNumber' is not declared", exception.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("Did you mean", exception.Message, StringComparison.Ordinal);
        Assert.Contains("Did you mean 'invoiceNo'?", ParseFails("{{ invoiceN }}\n").Message, StringComparison.Ordinal);
    }

    [Fact]
    public void FilterOnTheWrongType_FailsStatingWhatTheFilterNeedsAndTheDeclaredType()
    {
        var exception = ParseFails("Ref: {{ reference | currency:EUR }}\n");

        Assert.Equal(BodyLine(1), exception.Line);
        Assert.Contains("Filter 'currency' needs a number, but 'reference' is declared as string.", exception.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("{{ invoiceNo | number }}", "Filter 'number' needs a number, but 'invoiceNo' is declared as string.")]
    [InlineData("{{ paid | percent }}", "Filter 'percent' needs a number, but 'paid' is declared as boolean.")]
    [InlineData("{{ invoiceNo | date }}", "Filter 'date' needs a date or datetime, but 'invoiceNo' is declared as string.")]
    [InlineData("{{ total | date:yyyy }}", "Filter 'date' needs a date or datetime, but 'total' is declared as number.")]
    public void FilterNeedsASuitableType(string body, string message)
    {
        Assert.Contains(message, ParseFails(body + "\n").Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("{{ customer }}")]
    [InlineData("{{ customer | default:\"-\" }}")]
    [InlineData("{{ customer | currency:EUR }}")]
    [InlineData("{{ record.customer }}")]
    public void PlaceholderOnAnObject_FailsNamingItsFields(string body)
    {
        var exception = ParseFails("Intro\n\n" + body + "\n");

        Assert.Equal(BodyLine(3), exception.Line);
        Assert.Contains("is declared as an object and can't be printed; print one of its fields:", exception.Message, StringComparison.Ordinal);
        var prefix = body.Contains("record.", StringComparison.Ordinal) ? "record.customer" : "customer";
        Assert.Contains($"'{prefix}.name', '{prefix}.email'.", exception.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("{{ items }}", "Field 'items' is declared as an array and can't be printed; repeat its items with ':::table rowsFrom=items', or print one item, such as 'items.0.description'.")]
    [InlineData("{{ tags | default:\"-\" }}", "Field 'tags' is declared as an array and can't be printed; repeat its items with ':::table rowsFrom=tags', or print one item, such as 'tags.0'.")]
    [InlineData("{{ items.0 }}", "Field 'items.0' is declared as an object and can't be printed; print one of its fields: 'items.0.description', 'items.0.amount'.")]
    [InlineData("[link]({{ customer }})", "Field 'customer' is declared as an object")]
    public void PlaceholderOnAnArrayOrAnItem_Fails(string body, string message)
    {
        Assert.Contains(message, ParseFails(body + "\n").Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ObjectsAndArrays_InConditionsAndRowsFrom_AndBelowAny_StillParse()
    {
        Parse(":::if condition=\"customer\"\nYes\n:::\n\n:::if condition=\"items\"\nYes\n:::\n\n{{ extra }} {{ extra.anything }}\n");
    }

    [Fact]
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

    [Fact]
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

    [Fact]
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

    [Fact]
    public void RecordPrefixedPath_DoesNotResolveAgainstTheItem()
    {
        var exception = ParseFails("""
            :::table rowsFrom=items
            | Item |
            |---|
            | {{ record.description }} |
            :::
            """);

        Assert.Contains("'record.description' is not declared", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void MisspeltRowField_SuggestsTheItemsField()
    {
        var exception = ParseFails("""
            :::table rowsFrom=items
            | Item |
            |---|
            | {{ descripton }} |
            :::
            """);

        Assert.Equal(BodyLine(4), exception.Line);
        Assert.Contains("Did you mean 'description'?", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void HeaderOfADataDrivenTable_BindsAgainstTheRecord()
    {
        var exception = ParseFails("""
            :::table rowsFrom=items
            | {{ description }} |
            |---|
            | {{ description }} |
            :::
            """);

        Assert.Equal(BodyLine(2), exception.Line);
        Assert.Contains("'description' is not declared", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void RowsFromThatIsNotAnArray_Fails()
    {
        var exception = ParseFails(":::table rowsFrom=customer\n| A |\n|---|\n| {{ name }} |\n:::\n");

        Assert.Equal(BodyLine(1), exception.Line);
        Assert.Contains("Table rows source 'customer' must be an array, but it is declared as an object.", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void UndeclaredRowsFrom_FailsWithASuggestion()
    {
        var exception = ParseFails(":::table rowsFrom=itemz\n| A |\n|---|\n| {{ amount }} |\n:::\n");

        Assert.Contains("Table rows source 'itemz' is not declared", exception.Message, StringComparison.Ordinal);
        Assert.Contains("Did you mean 'items'?", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void RowsFromAValueArray_HasOnlyTheRecordsFields()
    {
        Parse(":::table rowsFrom=tags\n| A |\n|---|\n| {{ invoiceNo }} |\n:::\n");
        ParseFails(":::table rowsFrom=tags\n| A |\n|---|\n| {{ description }} |\n:::\n");
    }

    [Fact]
    public void Condition_MustNameADeclaredField()
    {
        Parse(":::if condition=customer\n{{ customer.name }}\n:::\n\n:::if condition=\"not reference\"\nNo reference\n:::\n\n:::if condition=items\nItems\n:::\n");

        var exception = ParseFails("Intro\n\n:::if condition=!refrence\nNo reference\n:::\n");

        Assert.Equal(BodyLine(3), exception.Line);
        Assert.Contains("Condition path 'refrence' is not declared", exception.Message, StringComparison.Ordinal);
        Assert.Contains("Did you mean 'reference'?", exception.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("![logo]({{ logo }})")]
    [InlineData(":::image path=\"{{ logo }}\"\n:::")]
    [InlineData("See [the site]({{ logo }}).")]
    [InlineData("See [the site](https://example.com/{{ logo }}).")]
    public void ImagePathsAndLinkDestinations_MustNameDeclaredFields(string body)
    {
        var exception = ParseFails(body + "\n");

        Assert.Contains("'logo' is not declared", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void DocumentTitle_MustNameDeclaredFields()
    {
        var markdown = Declaration.Replace("data:", "documentTitle: \"Invoice {{ invoiceN }}\"\ndata:", StringComparison.Ordinal) + "Body\n";

        var exception = Assert.Throws<DocumentTemplateException>(() => DocumentTemplate.Parse(markdown));

        Assert.Equal(2, exception.Line);
        Assert.Contains("Did you mean 'invoiceNo'?", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void PlaceholdersInsideBlocks_AreChecked()
    {
        Assert.Contains("'nope'", ParseFails("> quoted {{ nope }}\n").Message, StringComparison.Ordinal);
        Assert.Contains("'nope'", ParseFails("- item {{ nope }}\n").Message, StringComparison.Ordinal);
        Assert.Contains("'nope'", ParseFails(":::if condition=paid\n# {{ nope }}\n:::\n").Message, StringComparison.Ordinal);
        Assert.Contains("'nope'", ParseFails("```\n{{ nope }}\n```\n").Message, StringComparison.Ordinal);
        Assert.Contains("'nope'", ParseFails(":::paragraph\n{{ nope }}\n:::\n").Message, StringComparison.Ordinal);
        Assert.Contains("'nope'", ParseFails("| A |\n|---|\n| {{ nope }} |\n").Message, StringComparison.Ordinal);
    }

    [Fact]
    public void WithoutDeclaration_NothingIsChecked()
    {
        DocumentTemplate.Parse("{{ anything | currency:EUR }} {{ other.path | date }}\n");
    }

    // ---- Record check ----

    [Fact]
    public void TwoProblemsInOneRecord_FailWithOneErrorNamingTheRecordAndBothPaths()
    {
        var template = Parse("{{ invoiceNo | default:\"-\" }}\n");
        var record = ValidRecord();
        record.Remove("invoiceNo");
        record["items"]!.AsArray()[1]!["amount"] = "ten";

        var exception = Assert.Throws<DocumentTemplateException>(() => template.Render(record));

        Assert.Equal("1", exception.Record);
        Assert.Contains("Record 1", exception.Message, StringComparison.Ordinal);
        Assert.Equal(2, exception.Errors.Count);
        Assert.Contains("'invoiceNo' is missing", exception.Errors[0], StringComparison.Ordinal);
        Assert.Contains("for record 1", exception.Errors[0], StringComparison.Ordinal);
        Assert.Contains("at line 3", exception.Errors[0], StringComparison.Ordinal);
        Assert.Contains("'items[1].amount' should be a number, but is the string \"ten\"", exception.Errors[1], StringComparison.Ordinal);
        Assert.Contains("at line 16", exception.Errors[1], StringComparison.Ordinal);
        Assert.Contains("'invoiceNo' is missing", exception.Message, StringComparison.Ordinal);
        Assert.Contains("'items[1].amount'", exception.Message, StringComparison.Ordinal);
        Assert.Equal(3, exception.Line);
    }

    [Fact]
    public void ExtraField_Renders()
    {
        var record = ValidRecord();
        record["internalId"] = 42;

        Assert.NotEmpty(Parse("{{ invoiceNo }}\n").Render(record));
    }

    [Fact]
    public void ValidRecord_WithOptionalFieldsMissingOrNull_Renders()
    {
        var record = ValidRecord();
        record.Remove("createdAt");
        record["reference"] = null;
        record["customer"]!.AsObject().Remove("email");

        Assert.NotEmpty(Parse("{{ invoiceNo }}\n").Render(record));
    }

    [Fact]
    public void PropertyNames_MatchIgnoringCase_AsBindingDoes()
    {
        var record = ValidRecord();
        var number = record["invoiceNo"]!.GetValue<string>();
        record.Remove("invoiceNo");
        record["InvoiceNO"] = number;

        Assert.NotEmpty(Parse("{{ invoiceNo }}\n").Render(record));
    }

    [Theory]
    [InlineData("invoiceNo", "null", "'invoiceNo' is null, but it is required")]
    [InlineData("invoiceNo", "12", "'invoiceNo' should be a string, but is the number 12")]
    [InlineData("total", "\"12.50\"", "'total' should be a number, but is the string \"12.50\"")]
    [InlineData("count", "2.5", "'count' should be a whole number, but is the number 2.5")]
    [InlineData("paid", "\"yes\"", "'paid' should be true or false, but is the string \"yes\"")]
    [InlineData("issueDate", "\"10/02/2026\"", "'issueDate' should be an ISO-8601 date string")]
    [InlineData("issueDate", "\"2026-02-10T10:00:00\"", "'issueDate' should be an ISO-8601 date string")]
    [InlineData("createdAt", "\"2026-02-10\"", "'createdAt' should be an ISO-8601 date-time string")]
    [InlineData("customer", "\"Contoso\"", "'customer' should be an object, but is the string \"Contoso\"")]
    [InlineData("items", "{}", "'items' should be an array, but is an object")]
    [InlineData("tags", "[\"a\", 1]", "'tags[1]' should be a string, but is the number 1")]
    [InlineData("tags", "[null]", "'tags[0]' is null")]
    [InlineData("items", "[\"x\"]", "'items[0]' should be an object, but is the string \"x\"")]
    [InlineData("items", "[{\"amount\": 1}]", "'items[0].description' is missing")]
    public void ValueOfTheWrongType_FailsWithItsPath(string field, string json, string problem)
    {
        var record = ValidRecord();
        record[field] = System.Text.Json.Nodes.JsonNode.Parse(json);

        var exception = Assert.Throws<DocumentTemplateException>(() => Parse("{{ invoiceNo | default:\"-\" }}\n").Render(record));

        Assert.Contains(problem, Assert.Single(exception.Errors), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("count", "3.0")]
    [InlineData("count", "1e2")]
    [InlineData("createdAt", "\"2026-02-10T14:30\"")]
    [InlineData("createdAt", "\"2026-02-10T14:30:00.125\"")]
    [InlineData("createdAt", "\"2026-02-10T14:30:00Z\"")]
    [InlineData("createdAt", "\"2026-02-10T14:30:00+01:00\"")]
    [InlineData("extra", "{\"anything\": [1, \"two\"]}")]
    public void ValuesOfTheirDeclaredType_Pass(string field, string json)
    {
        var record = ValidRecord();
        record[field] = System.Text.Json.Nodes.JsonNode.Parse(json);

        Assert.NotEmpty(Parse("{{ invoiceNo }}\n").Render(record));
    }

    [Fact]
    public void Validate_ReportsEveryProblemOfEveryRecord()
    {
        var bad = ValidRecord();
        bad.Remove("total");
        bad["paid"] = "no";

        var result = Parse("{{ invoiceNo }}\n").Validate([ValidRecord(), bad]);

        Assert.False(result.IsValid);
        Assert.Equal(2, result.Errors.Count);
        Assert.All(result.Errors, error => Assert.Contains("for record 2", error, StringComparison.Ordinal));
    }

    [Fact]
    public void WithoutDeclaration_NumericStringsStillFormatAsNumbers()
    {
        var pdf = DocumentTemplate.Parse("{{ total | number:2 }}\n").Render(JsonDocument.Parse("{\"total\": \"12.5\"}").RootElement);

        Assert.NotEmpty(pdf);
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
        return Assert.Throws<DocumentTemplateException>(() => Parse(body));
    }
}
