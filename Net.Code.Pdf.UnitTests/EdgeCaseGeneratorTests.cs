using System.Text.Json;
using System.Text.Json.Nodes;
using Net.Code.Pdf.Templating;
using Net.Code.Pdf.Templating.Abstractions;
using Net.Code.Pdf.Templating.Services;

namespace Net.Code.Pdf.UnitTests;

/// <summary>Edge-case records from the data shape: variations, skip rules, determinism (openspec edge-case-records).</summary>
public sealed class EdgeCaseGeneratorTests
{
    private const string Invoice = """
        ---
        data:
          invoiceNo: string
          issueDate: date
          sentAt: datetime?
          reference: string?
          customer:
            name: string
            vip: boolean?
          items[]:
            description: string
            quantity: integer
            amount: number
          tags[]: string
        ---
        # {{ invoiceNo }} {{ issueDate | date:yyyy-MM-dd }} {{ sentAt | default:"-" }} {{ reference | default:"-" }}

        {{ customer.name }} {{ customer.vip | default:"no" }} {{ tags.0 }}

        :::table rowsFrom=items
        | Description | Quantity | Amount |
        |---|---:|---:|
        | {{ description }} | {{ quantity | number }} | {{ amount | currency:EUR }} |
        :::
        """;

    private static readonly JsonElement Sample = JsonDocument.Parse("""
        {
          "invoiceNo": "INV-1",
          "issueDate": "2026-02-10",
          "customer": { "name": "Contoso" },
          "items": [
            { "description": "Kit", "quantity": 2, "amount": 99.98 },
            { "description": "Support", "quantity": 1, "amount": 19 }
          ],
          "tags": ["a"],
          "extra": true
        }
        """).RootElement;

    private static List<JsonObject> Cases(string template, object? sample = null, EdgeCaseOptions? options = null) =>
        JsonNode.Parse(DocumentTemplate.Parse(template).GenerateEdgeCases(sample, options))!.AsArray()
            .Select(node => node!.AsObject())
            .ToList();

    private static JsonObject Case(IEnumerable<JsonObject> cases, string name) =>
        cases.Single(record => (string?)record["$case"] == name);

    private static List<string> Names(IEnumerable<JsonObject> cases) => cases.Select(record => (string)record["$case"]!).ToList();

    // The case without its name, to compare with an expected record.
    private static JsonObject Strip(JsonObject record)
    {
        var copy = record.DeepClone().AsObject();
        copy.Remove("$case");
        return copy;
    }

    private static JsonObject Base() => JsonNode.Parse(Sample.GetRawText())!.AsObject();

    [Fact]
    public void Cases_InvoiceDeclaration_IncludeTheSpecCasesEachVaryingOneThing()
    {
        var cases = Cases(Invoice, Sample);

        var expected = Base();
        expected["customer"]!["name"] = EdgeCaseGenerator.LongText;
        Assert.True(JsonNode.DeepEquals(expected, Strip(Case(cases, "long customer.name"))));

        expected = Base();
        expected["customer"]!["name"] = EdgeCaseGenerator.UnbrokenText;
        Assert.True(JsonNode.DeepEquals(expected, Strip(Case(cases, "unbroken customer.name"))));

        expected = Base();
        expected["items"] = new JsonArray();
        Assert.True(JsonNode.DeepEquals(expected, Strip(Case(cases, "empty items"))));

        var many = Case(cases, "many items")["items"]!.AsArray();
        Assert.Equal(EdgeCaseOptions.DefaultManyItems, many.Count);
        Assert.Equal("Kit", (string?)many[0]!["description"]);
        Assert.Equal("Support", (string?)many[1]!["description"]);
        Assert.Equal("Kit", (string?)many[2]!["description"]);

        // A variation below an array applies to every item.
        expected = Base();
        foreach (var item in expected["items"]!.AsArray())
        {
            item!["amount"] = -1234.56m;
        }

        Assert.True(JsonNode.DeepEquals(expected, Strip(Case(cases, "negative items[].amount"))));
    }

    [Fact]
    public void Cases_SameTemplateAndSample_AreByteIdentical()
    {
        var template = DocumentTemplate.Parse(Invoice);

        var first = template.GenerateEdgeCases(Sample);
        var second = DocumentTemplate.Parse(Invoice).GenerateEdgeCases(Sample);

        Assert.Equal(first, second);
        Assert.DoesNotContain("\r", first, StringComparison.Ordinal);
        Assert.StartsWith("[\n  {\n    \"$case\": ", first, StringComparison.Ordinal);
    }

    [Fact]
    public void Cases_FollowTheShapeOrderAndTheVariationOrder()
    {
        var names = Names(Cases(Invoice, Sample));

        Assert.Equal(
            [
                "long invoiceNo", "unbroken invoiceNo", "empty invoiceNo", "non-ASCII invoiceNo",
                "year start issueDate", "year end issueDate", "leap day issueDate",
                "year start sentAt", "year end sentAt", "leap day sentAt", "null sentAt",
                "long reference", "unbroken reference", "empty reference", "non-ASCII reference", "null reference",
                "long customer.name", "unbroken customer.name", "empty customer.name", "non-ASCII customer.name",
                "null customer.vip",
                "empty items", "single items", "many items",
                "long items[].description", "unbroken items[].description", "empty items[].description", "non-ASCII items[].description",
                "zero items[].quantity", "large items[].quantity",
                "zero items[].amount", "negative items[].amount", "large items[].amount", "decimals items[].amount",
                "empty tags", "many tags",
                "long tags[]", "unbroken tags[]", "empty tags[]", "non-ASCII tags[]",
            ],
            names);
    }

    [Fact]
    public void Cases_Values_AreTheFixedValuesOfEachType()
    {
        var cases = Cases(Invoice, Sample);

        Assert.Contains(" ", EdgeCaseGenerator.LongText, StringComparison.Ordinal);
        Assert.True(EdgeCaseGenerator.LongText.Length >= 200);
        Assert.DoesNotContain(" ", EdgeCaseGenerator.UnbrokenText, StringComparison.Ordinal);
        Assert.True(EdgeCaseGenerator.UnbrokenText.Length >= 100);
        Assert.Equal(string.Empty, (string?)Case(cases, "empty invoiceNo")["invoiceNo"]);
        var nonAscii = (string)Case(cases, "non-ASCII invoiceNo")["invoiceNo"]!;
        foreach (var expected in new[] { "é", "ß", "Ł", "ő", "Ελληνικά", "Кириллица", "漢" })
        {
            Assert.Contains(expected, nonAscii, StringComparison.Ordinal);
        }

        Assert.Equal(0m, (decimal)Case(cases, "zero items[].amount")["items"]![0]!["amount"]!);
        Assert.Equal(1234567890.12m, (decimal)Case(cases, "large items[].amount")["items"]![0]!["amount"]!);
        Assert.Equal(3.14159265358979m, (decimal)Case(cases, "decimals items[].amount")["items"]![1]!["amount"]!);
        Assert.Equal(1234567890, (int)Case(cases, "large items[].quantity")["items"]![0]!["quantity"]!);
        Assert.Equal("2024-01-01", (string?)Case(cases, "year start issueDate")["issueDate"]);
        Assert.Equal("2024-12-31", (string?)Case(cases, "year end issueDate")["issueDate"]);
        Assert.Equal("2024-02-29", (string?)Case(cases, "leap day issueDate")["issueDate"]);
        Assert.Equal("2024-02-29T12:00:00", (string?)Case(cases, "leap day sentAt")["sentAt"]);
        Assert.Equal(JsonValueKind.Null, Case(cases, "null reference")["reference"]?.GetValueKind() ?? JsonValueKind.Null);
        Assert.True(Case(cases, "null reference").ContainsKey("reference"));
    }

    [Fact]
    public void Cases_OptionalFields_AreMissingAndNull()
    {
        var sample = Base();
        sample["reference"] = "PO-1";

        var cases = Cases(Invoice, sample);

        Assert.False(Case(cases, "missing reference").ContainsKey("reference"));
        Assert.Null(Case(cases, "null reference")["reference"]);
        // The sample has no 'sentAt', so 'missing sentAt' would be the sample itself.
        Assert.DoesNotContain("missing sentAt", Names(cases));
    }

    [Fact]
    public void Cases_VariationGivingTheBase_IsLeftOut()
    {
        var names = Names(Cases(Invoice, Sample));

        // 'tags' has one item in the sample, so 'single tags' is the sample; 'items' has two.
        Assert.DoesNotContain("single tags", names);
        Assert.Contains("single items", names);
    }

    [Fact]
    public void Cases_WithoutSample_StartFromTheMinimalRecord()
    {
        var cases = Cases(Invoice);

        var expected = JsonNode.Parse("""
            {
              "invoiceNo": "A",
              "issueDate": "2026-06-15",
              "customer": { "name": "A" },
              "items": [ { "description": "A", "quantity": 1, "amount": 1 } ],
              "tags": [ "A" ]
            }
            """)!.AsObject();
        expected["invoiceNo"] = EdgeCaseGenerator.LongText;
        Assert.True(JsonNode.DeepEquals(expected, Strip(Case(cases, "long invoiceNo"))));
        Assert.DoesNotContain("missing reference", Names(cases));
        Assert.Contains("null reference", Names(cases));
        Assert.DoesNotContain("single items", Names(cases));
    }

    [Fact]
    public void Cases_DeclaredShape_EveryCaseMatchesTheDeclaration()
    {
        var template = DocumentTemplate.Parse(Invoice);

        foreach (var sample in new object?[] { null, Sample })
        {
            var cases = JsonDocument.Parse(template.GenerateEdgeCases(sample)).RootElement;
            Assert.True(cases.GetArrayLength() > 30);
            foreach (var record in cases.EnumerateArray())
            {
                Assert.Empty(DataRecordValidator.Validate(template.DataShape, record));
            }
        }
    }

    [Fact]
    public void Cases_VariationBelowAMissingArrayOrObject_CreatesItWithItsRequiredFields()
    {
        var sample = JsonNode.Parse("""{ "invoiceNo": "INV-1", "issueDate": "2026-02-10" }""")!;

        var cases = Cases(Invoice, sample);

        var record = Case(cases, "negative items[].amount");
        Assert.Equal(-1234.56m, (decimal)record["items"]![0]!["amount"]!);
        Assert.Equal("A", (string?)record["items"]![0]!["description"]);
        Assert.Equal(EdgeCaseGenerator.LongText, (string?)Case(cases, "long customer.name")["customer"]!["name"]);
    }

    [Fact]
    public void Cases_SampleCaseFieldAndSpelling_AreReplacedAndKept()
    {
        var sample = Base();
        sample["$case"] = "old";
        sample.Remove("customer");
        sample["Customer"] = new JsonObject { ["Name"] = "Contoso" };

        var record = Case(Cases(Invoice, sample), "long customer.name");

        Assert.Equal("$case", record.First().Key);
        Assert.Equal(EdgeCaseGenerator.LongText, (string?)record["Customer"]!["Name"]);
        Assert.False(record.ContainsKey("customer"));
        Assert.True(record.ContainsKey("extra"));
    }

    [Fact]
    public void Cases_InferredShape_VaryAnyFieldsByTheirFilters()
    {
        const string template = """
            # {{ title }}

            {{ total | currency:EUR }} {{ due | date:yyyy-MM-dd }} {{ mixed | number }} {{ mixed | date:yyyy }}
            """;

        var names = Names(Cases(template));

        Assert.Contains("long title", names);
        Assert.Contains("empty title", names);
        // 'total' is a number by its filter: no string cases, so no empty one.
        Assert.Contains("negative total", names);
        Assert.DoesNotContain("empty total", names);
        Assert.DoesNotContain("long total", names);
        Assert.Contains("leap day due", names);
        Assert.DoesNotContain(names, name => name.EndsWith(" mixed", StringComparison.Ordinal));
    }

    [Fact]
    public void Cases_FieldOnlyUsedAsConditionOrImagePath_GetsNoTextCases()
    {
        const string template = """
            # Report

            :::if condition="flag"
            Shown
            :::

            ![logo]({{ logo }})

            {{ name }} {{ both }}

            :::if condition="both"
            Both
            :::
            """;

        var names = Names(Cases(template));

        Assert.DoesNotContain(names, name => name.EndsWith(" flag", StringComparison.Ordinal));
        Assert.DoesNotContain(names, name => name.EndsWith(" logo", StringComparison.Ordinal));
        Assert.Contains("long name", names);
        Assert.Contains("empty both", names);
    }

    [Fact]
    public void Cases_DeclaredAnyFieldUnderANumberFilter_GetsNumberCases()
    {
        const string template = """
            ---
            data:
              amount: any
            ---
            {{ amount | number:2 }}
            """;

        Assert.Equal(["zero amount", "negative amount", "large amount", "decimals amount"], Names(Cases(template)));
    }

    [Fact]
    public void Cases_ManyItemsOption_SetsTheItemCount()
    {
        var cases = Cases(Invoice, Sample, new EdgeCaseOptions { ManyItems = 3 });

        Assert.Equal(3, Case(cases, "many items")["items"]!.AsArray().Count);
    }

    [Fact]
    public void Cases_InvalidArguments_Throw()
    {
        var template = DocumentTemplate.Parse(Invoice);

        Assert.Throws<ArgumentOutOfRangeException>(() => template.GenerateEdgeCases(options: new EdgeCaseOptions { ManyItems = 1 }));
        Assert.Throws<ArgumentException>(() => template.GenerateEdgeCases(JsonDocument.Parse("[1]").RootElement));
    }
}
