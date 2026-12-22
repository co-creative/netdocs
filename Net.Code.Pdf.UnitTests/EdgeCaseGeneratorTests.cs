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

    [Test]
    public async Task Cases_InvoiceDeclaration_IncludeTheSpecCasesEachVaryingOneThing()
    {
        var cases = Cases(Invoice, Sample);

        var expected = Base();
        expected["customer"]!["name"] = EdgeCaseGenerator.LongText;
        await Assert.That(JsonNode.DeepEquals(expected, Strip(Case(cases, "long customer.name")))).IsTrue();

        expected = Base();
        expected["customer"]!["name"] = EdgeCaseGenerator.UnbrokenText;
        await Assert.That(JsonNode.DeepEquals(expected, Strip(Case(cases, "unbroken customer.name")))).IsTrue();

        expected = Base();
        expected["items"] = new JsonArray();
        await Assert.That(JsonNode.DeepEquals(expected, Strip(Case(cases, "empty items")))).IsTrue();

        var many = Case(cases, "many items")["items"]!.AsArray();
        await Assert.That(many.Count).IsEqualTo(EdgeCaseOptions.DefaultManyItems);
        await Assert.That((string?)many[0]!["description"]).IsEqualTo("Kit");
        await Assert.That((string?)many[1]!["description"]).IsEqualTo("Support");
        await Assert.That((string?)many[2]!["description"]).IsEqualTo("Kit");

        // A variation below an array applies to every item.
        expected = Base();
        foreach (var item in expected["items"]!.AsArray())
        {
            item!["amount"] = -1234.56m;
        }

        await Assert.That(JsonNode.DeepEquals(expected, Strip(Case(cases, "negative items[].amount")))).IsTrue();
    }

    [Test]
    public async Task Cases_SameTemplateAndSample_AreByteIdentical()
    {
        var template = DocumentTemplate.Parse(Invoice);

        var first = template.GenerateEdgeCases(Sample);
        var second = DocumentTemplate.Parse(Invoice).GenerateEdgeCases(Sample);

        await Assert.That(second).IsEqualTo(first);
        await Assert.That(first).DoesNotContain("\r", StringComparison.Ordinal);
        await Assert.That(first).StartsWith("[\n  {\n    \"$case\": ", StringComparison.Ordinal);
    }

    [Test]
    public async Task Cases_FollowTheShapeOrderAndTheVariationOrder()
    {
        var names = Names(Cases(Invoice, Sample));

        await Assert.That(names).IsEquivalentTo([
                "long invoiceNo", "unbroken invoiceNo", "empty invoiceNo", "non-ASCII invoiceNo", "CJK invoiceNo",
                "year start issueDate", "year end issueDate", "leap day issueDate",
                "year start sentAt", "year end sentAt", "leap day sentAt", "null sentAt",
                "long reference", "unbroken reference", "empty reference", "non-ASCII reference", "CJK reference", "null reference",
                "long customer.name", "unbroken customer.name", "empty customer.name", "non-ASCII customer.name", "CJK customer.name",
                "null customer.vip",
                "empty items", "single items", "many items",
                "long items[].description", "unbroken items[].description", "empty items[].description", "non-ASCII items[].description", "CJK items[].description",
                "zero items[].quantity", "large items[].quantity",
                "zero items[].amount", "negative items[].amount", "large items[].amount", "decimals items[].amount",
                "empty tags", "many tags",
                "long tags[]", "unbroken tags[]", "empty tags[]", "non-ASCII tags[]", "CJK tags[]",
            ], CollectionOrdering.Matching);
    }

    [Test]
    public async Task Cases_Values_AreTheFixedValuesOfEachType()
    {
        var cases = Cases(Invoice, Sample);

        await Assert.That(EdgeCaseGenerator.LongText).Contains(" ", StringComparison.Ordinal);
        await Assert.That(EdgeCaseGenerator.LongText.Length >= 200).IsTrue();
        await Assert.That(EdgeCaseGenerator.UnbrokenText).DoesNotContain(" ", StringComparison.Ordinal);
        await Assert.That(EdgeCaseGenerator.UnbrokenText.Length >= 100).IsTrue();
        await Assert.That((string?)Case(cases, "empty invoiceNo")["invoiceNo"]).IsEqualTo(string.Empty);
        var nonAscii = (string)Case(cases, "non-ASCII invoiceNo")["invoiceNo"]!;
        foreach (var expected in new[] { "é", "ß", "Ł", "ő", "Ελληνικά", "Кириллица" })
        {
            await Assert.That(nonAscii).Contains(expected, StringComparison.Ordinal);
        }

        await Assert.That((decimal)Case(cases, "zero items[].amount")["items"]![0]!["amount"]!).IsEqualTo(0m);
        await Assert.That((decimal)Case(cases, "large items[].amount")["items"]![0]!["amount"]!).IsEqualTo(1234567890.12m);
        await Assert.That((decimal)Case(cases, "decimals items[].amount")["items"]![1]!["amount"]!).IsEqualTo(3.14159265358979m);
        await Assert.That((int)Case(cases, "large items[].quantity")["items"]![0]!["quantity"]!).IsEqualTo(1234567890);
        await Assert.That((string?)Case(cases, "year start issueDate")["issueDate"]).IsEqualTo("2024-01-01");
        await Assert.That((string?)Case(cases, "year end issueDate")["issueDate"]).IsEqualTo("2024-12-31");
        await Assert.That((string?)Case(cases, "leap day issueDate")["issueDate"]).IsEqualTo("2024-02-29");
        await Assert.That((string?)Case(cases, "leap day sentAt")["sentAt"]).IsEqualTo("2024-02-29T12:00:00");
        await Assert.That(Case(cases, "null reference")["reference"]?.GetValueKind() ?? JsonValueKind.Null).IsEqualTo(JsonValueKind.Null);
        await Assert.That(Case(cases, "null reference").ContainsKey("reference")).IsTrue();
    }

    [Test]
    public async Task Cases_OptionalFields_AreMissingAndNull()
    {
        var sample = Base();
        sample["reference"] = "PO-1";

        var cases = Cases(Invoice, sample);

        await Assert.That(Case(cases, "missing reference").ContainsKey("reference")).IsFalse();
        Assert.Null(Case(cases, "null reference")["reference"]);
        // The sample has no 'sentAt', so 'missing sentAt' would be the sample itself.
        await Assert.That(Names(cases)).DoesNotContain("missing sentAt");
    }

    [Test]
    public async Task Cases_VariationGivingTheBase_IsLeftOut()
    {
        var names = Names(Cases(Invoice, Sample));

        // 'tags' has one item in the sample, so 'single tags' is the sample; 'items' has two.
        await Assert.That(names).DoesNotContain("single tags");
        await Assert.That(names).Contains("single items");
    }

    [Test]
    public async Task Cases_WithoutSample_StartFromTheMinimalRecord()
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
        await Assert.That(JsonNode.DeepEquals(expected, Strip(Case(cases, "long invoiceNo")))).IsTrue();
        await Assert.That(Names(cases)).DoesNotContain("missing reference");
        await Assert.That(Names(cases)).Contains("null reference");
        await Assert.That(Names(cases)).DoesNotContain("single items");
    }

    [Test]
    public async Task Cases_DeclaredShape_EveryCaseMatchesTheDeclaration()
    {
        var template = DocumentTemplate.Parse(Invoice);

        foreach (var sample in new object?[] { null, Sample })
        {
            var cases = JsonDocument.Parse(template.GenerateEdgeCases(sample)).RootElement;
            await Assert.That(cases.GetArrayLength() > 30).IsTrue();
            foreach (var record in cases.EnumerateArray())
            {
                await Assert.That(DataRecordValidator.Validate(template.DataShape, record)).IsEmpty();
            }
        }
    }

    [Test]
    public async Task Cases_VariationBelowAMissingArrayOrObject_CreatesItWithItsRequiredFields()
    {
        var sample = JsonNode.Parse("""{ "invoiceNo": "INV-1", "issueDate": "2026-02-10" }""")!;

        var cases = Cases(Invoice, sample);

        var record = Case(cases, "negative items[].amount");
        await Assert.That((decimal)record["items"]![0]!["amount"]!).IsEqualTo(-1234.56m);
        await Assert.That((string?)record["items"]![0]!["description"]).IsEqualTo("A");
        await Assert.That((string?)Case(cases, "long customer.name")["customer"]!["name"]).IsEqualTo(EdgeCaseGenerator.LongText);
    }

    [Test]
    public async Task Cases_SampleCaseFieldAndSpelling_AreReplacedAndKept()
    {
        var sample = Base();
        sample["$case"] = "old";
        sample.Remove("customer");
        sample["Customer"] = new JsonObject { ["Name"] = "Contoso" };

        var record = Case(Cases(Invoice, sample), "long customer.name");

        await Assert.That(record.First().Key).IsEqualTo("$case");
        await Assert.That((string?)record["Customer"]!["Name"]).IsEqualTo(EdgeCaseGenerator.LongText);
        await Assert.That(record.ContainsKey("customer")).IsFalse();
        await Assert.That(record.ContainsKey("extra")).IsTrue();
    }

    [Test]
    public async Task Cases_InferredShape_VaryAnyFieldsByTheirFilters()
    {
        const string template = """
            # {{ title }}

            {{ total | currency:EUR }} {{ due | date:yyyy-MM-dd }} {{ mixed | number }} {{ mixed | date:yyyy }}
            """;

        var names = Names(Cases(template));

        await Assert.That(names).Contains("long title");
        await Assert.That(names).Contains("empty title");
        // 'total' is a number by its filter: no string cases, so no empty one.
        await Assert.That(names).Contains("negative total");
        await Assert.That(names).DoesNotContain("empty total");
        await Assert.That(names).DoesNotContain("long total");
        await Assert.That(names).Contains("leap day due");
        await Assert.That(names).DoesNotContain(name => name.EndsWith(" mixed", StringComparison.Ordinal));
    }

    [Test]
    public async Task Cases_FieldOnlyUsedAsConditionOrImagePath_GetsNoTextCases()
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

        await Assert.That(names).DoesNotContain(name => name.EndsWith(" flag", StringComparison.Ordinal));
        await Assert.That(names).DoesNotContain(name => name.EndsWith(" logo", StringComparison.Ordinal));
        await Assert.That(names).Contains("long name");
        await Assert.That(names).Contains("empty both");
    }

    [Test]
    public async Task Cases_DeclaredAnyFieldUnderANumberFilter_GetsNumberCases()
    {
        const string template = """
            ---
            data:
              amount: any
            ---
            {{ amount | number:2 }}
            """;

        await Assert.That(Names(Cases(template))).IsEquivalentTo(["zero amount", "negative amount", "large amount", "decimals amount"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task Cases_ManyItemsOption_SetsTheItemCount()
    {
        var cases = Cases(Invoice, Sample, new EdgeCaseOptions { ManyItems = 3 });

        await Assert.That(Case(cases, "many items")["items"]!.AsArray().Count).IsEqualTo(3);
    }

    [Test]
    public void Cases_InvalidArguments_Throw()
    {
        var template = DocumentTemplate.Parse(Invoice);

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => template.GenerateEdgeCases(options: new EdgeCaseOptions { ManyItems = 1 }));
        Assert.ThrowsExactly<ArgumentException>(() => template.GenerateEdgeCases(JsonDocument.Parse("[1]").RootElement));
    }
}
