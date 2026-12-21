using System.CommandLine;
using System.Text.Json;
using Net.Code.Pdf.Commands;
using Net.Code.Pdf.Templating;
using Net.Code.Pdf.Templating.Abstractions;
using Net.Code.Pdf.Templating.Assets;
using Net.Code.Pdf.Templating.Services;

namespace Net.Code.Pdf.UnitTests;

/// <summary>
/// The inferred data shape and the JSON Schema export (openspec/changes/template-data-schema, requirements
/// "Inferred data shape" and "JSON Schema export"), in the library and through <c>template schema</c>.
/// </summary>
public sealed class TemplateDataSchemaTests
{
    private const string DeclaredInvoice = """
        ---
        data:
          invoiceNo: string
          issueDate: date
          createdAt: datetime?
          count: integer
          paid: boolean?
          extra: any
          customer:
            name: string
            vat: string?
          items[]:
            description: string
            amount: number
          tags[]: string
          notes[]: any?
          meta: any?
        ---
        # Invoice {{ invoiceNo }}

        """;

    // ---- Inference ----

    [Test]
    public async Task Inferred_FromFiltersAndRows()
    {
        var template = DocumentTemplate.Parse("""
            Date: {{ issueDate | date }}

            :::table rowsFrom=items
            | Amount |
            |---:|
            | {{ amount | currency:EUR }} |
            :::
            """);

        using var schema = JsonDocument.Parse(template.DataSchema);
        var properties = schema.RootElement.GetProperty("properties");
        await Assert.That(properties.GetProperty("issueDate").GetProperty("type").GetString()).IsEqualTo("string");
        await Assert.That(properties.GetProperty("issueDate").GetProperty("format").GetString()).IsEqualTo("date");
        var items = properties.GetProperty("items");
        await Assert.That(items.GetProperty("type").GetString()).IsEqualTo("array");
        await Assert.That(items.GetProperty("items").GetProperty("type").GetString()).IsEqualTo("object");
        await Assert.That(items.GetProperty("items").GetProperty("properties").GetProperty("amount").GetProperty("type").GetString()).IsEqualTo("number");
        await Assert.That(schema.RootElement.GetProperty("required").EnumerateArray().Select(name => name.GetString())).IsEquivalentTo(new string?[] { "issueDate", "items" }, CollectionOrdering.Matching);
    }

    [Test]
    public async Task Inferred_PathsBecomeObjects_InTemplateOrder()
    {
        var shape = Infer("{{ customer.name }} {{ invoiceNo }} {{ customer.address.city }}\n");

        await Assert.That(shape.Fields.Select(field => field.Name)).IsEquivalentTo(["customer", "invoiceNo"], CollectionOrdering.Matching);
        var customer = shape.Fields[0];
        await Assert.That(customer.Kind).IsEqualTo(DataFieldKind.Object);
        await Assert.That(customer.Children.Select(child => child.Name)).IsEquivalentTo(["name", "address"], CollectionOrdering.Matching);
        await Assert.That(customer.Children[0].Kind).IsEqualTo(DataFieldKind.Any);
        await Assert.That(customer.Children[1].Kind).IsEqualTo(DataFieldKind.Object);
        await Assert.That((await Assert.That(customer.Children[1].Children).HasSingleItem()).Name).IsEqualTo("city");
        await Assert.That(shape.Declared).IsFalse();
    }

    [Test]
    public async Task Inferred_RowPathsGoToTheItem_RecordPrefixedOnesToTheRecord_AndTheHeaderToTheRecord()
    {
        var shape = Infer("""
            :::table rowsFrom=items
            | {{ heading }} | B |
            |---|---|
            | {{ description }} | {{ record.currency }} |
            :::
            """);

        await Assert.That(shape.Fields.Select(field => field.Name)).IsEquivalentTo(["items", "heading", "currency"], CollectionOrdering.Matching);
        var items = shape.Fields[0];
        await Assert.That((items.Kind, items.ItemKind)).IsEqualTo((DataFieldKind.Array, DataFieldKind.Object));
        await Assert.That((await Assert.That(items.Children).HasSingleItem()).Name).IsEqualTo("description");
    }

    [Test]
    public async Task Inferred_NumericSegmentsIndexArrays()
    {
        var shape = Infer("{{ items.0.amount | number }} {{ tags.1 }}\n");

        var items = await Field(shape, "items");
        await Assert.That((items.Kind, items.ItemKind)).IsEqualTo((DataFieldKind.Array, DataFieldKind.Object));
        await Assert.That((await Assert.That(items.Children).HasSingleItem()).Kind).IsEqualTo(DataFieldKind.Number);
        var tags = await Field(shape, "tags");
        await Assert.That((tags.Kind, tags.ItemKind)).IsEqualTo((DataFieldKind.Array, DataFieldKind.Any));
    }

    [Test]
    public async Task Inferred_TypesFromFilters_UnfilteredUsesAddNone_AndConflictsGiveAny()
    {
        var shape = Infer("""
            {{ total | currency:EUR }} {{ total }} {{ rate | percent }} {{ count | number:0 }}
            {{ due | date:d MMMM yyyy }} {{ mixed | date }} {{ mixed | currency:EUR }} {{ plain }}
            """);

        await Assert.That((await Field(shape, "total")).Kind).IsEqualTo(DataFieldKind.Number);
        await Assert.That((await Field(shape, "rate")).Kind).IsEqualTo(DataFieldKind.Number);
        await Assert.That((await Field(shape, "count")).Kind).IsEqualTo(DataFieldKind.Number);
        await Assert.That((await Field(shape, "due")).Kind).IsEqualTo(DataFieldKind.Date);
        await Assert.That((await Field(shape, "mixed")).Kind).IsEqualTo(DataFieldKind.Any);
        await Assert.That((await Field(shape, "plain")).Kind).IsEqualTo(DataFieldKind.Any);
    }

    [Test]
    public async Task Inferred_OptionalWhenEveryUseIsUnderAnIfOrHasDefault()
    {
        var shape = Infer("""
            {{ reference | default:"-" }} {{ name }} {{ both | default:"" }}

            :::if condition=showNote
            {{ note }} {{ both }} {{ customer.vat }}
            :::

            {{ customer.name }}
            """);

        await Assert.That((await Field(shape, "reference")).Optional).IsTrue();
        await Assert.That((await Field(shape, "name")).Optional).IsFalse();
        await Assert.That((await Field(shape, "both")).Optional).IsTrue();
        await Assert.That((await Field(shape, "showNote")).Optional).IsFalse();
        await Assert.That((await Field(shape, "note")).Optional).IsTrue();
        var customer = await Field(shape, "customer");
        await Assert.That(customer.Optional).IsFalse();
        await Assert.That(customer.Children[0].Optional).IsTrue();
        await Assert.That(customer.Children[1].Optional).IsFalse();
    }

    [Test]
    public async Task Inferred_FieldsOfATableUnderAnIf_AreOptional()
    {
        var shape = Infer("""
            :::if condition=showItems
            :::table rowsFrom=items
            | A | B |
            |---|---|
            | {{ amount | number }} | {{ record.currency }} |
            :::
            :::
            """);

        var items = await Field(shape, "items");
        await Assert.That(items.Kind).IsEqualTo(DataFieldKind.Array);
        await Assert.That(items.Optional).IsTrue();
        await Assert.That((await Assert.That(items.Children).HasSingleItem()).Optional).IsTrue();
        await Assert.That((await Field(shape, "currency")).Optional).IsTrue();
        await Assert.That((await Field(shape, "showItems")).Optional).IsFalse();
    }

    [Test]
    public async Task Inferred_RowFieldsOfATableOutsideAnIf_AreRequired()
    {
        var shape = Infer(":::table rowsFrom=items\n| A |\n|---|\n| {{ amount | number }} |\n:::\n");

        var items = await Field(shape, "items");
        await Assert.That(items.Optional).IsFalse();
        await Assert.That((await Assert.That(items.Children).HasSingleItem()).Optional).IsFalse();
    }

    [Test]
    public async Task Inferred_ConditionAndRowsFromOnOneField_StayAnArray()
    {
        var shape = Infer("""
            Intro

            :::if condition=lines
            :::table rowsFrom=lines
            | A |
            |---|
            | {{ text }} |
            :::
            :::
            """);

        await Assert.That((await Field(shape, "lines")).Kind).IsEqualTo(DataFieldKind.Array);
    }

    [Test]
    public async Task Inferred_IncludesImagePathsLinksAndTheDocumentTitle()
    {
        var shape = Infer("""
            ---
            documentTitle: "Invoice {{ invoiceNo }}"
            ---
            ![logo]({{ logo }})

            See [the site]({{ site.url }}).
            """);

        await Assert.That(shape.Fields.Select(field => field.Name)).IsEquivalentTo(["invoiceNo", "logo", "site"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task Inferred_ShapeIsNotEnforced()
    {
        var template = DocumentTemplate.Parse("{{ total | currency:EUR }} {{ name | default:\"-\" }}\n");

        await Assert.That(template.Render(new { Total = 12.5m, Extra = "x" })).IsNotEmpty();
    }

    // ---- JSON Schema ----

    [Test]
    public async Task DeclaredSchema_IsJsonSchema202012_WithTypesFormatsRequiredAndNullableOptionals()
    {
        var template = DocumentTemplate.Parse(DeclaredInvoice);

        await Assert.That(template.DataSchema).IsEqualTo("""
            {
              "$schema": "https://json-schema.org/draft/2020-12/schema",
              "type": "object",
              "properties": {
                "invoiceNo": {
                  "type": "string"
                },
                "issueDate": {
                  "type": "string",
                  "format": "date"
                },
                "createdAt": {
                  "type": [
                    "string",
                    "null"
                  ],
                  "format": "date-time"
                },
                "count": {
                  "type": "integer"
                },
                "paid": {
                  "type": [
                    "boolean",
                    "null"
                  ]
                },
                "extra": {
                  "not": {
                    "type": "null"
                  }
                },
                "customer": {
                  "type": "object",
                  "properties": {
                    "name": {
                      "type": "string"
                    },
                    "vat": {
                      "type": [
                        "string",
                        "null"
                      ]
                    }
                  },
                  "required": [
                    "name"
                  ]
                },
                "items": {
                  "type": "array",
                  "items": {
                    "type": "object",
                    "properties": {
                      "description": {
                        "type": "string"
                      },
                      "amount": {
                        "type": "number"
                      }
                    },
                    "required": [
                      "description",
                      "amount"
                    ]
                  }
                },
                "tags": {
                  "type": "array",
                  "items": {
                    "type": "string"
                  }
                },
                "notes": {
                  "type": [
                    "array",
                    "null"
                  ],
                  "items": {
                    "not": {
                      "type": "null"
                    }
                  }
                },
                "meta": {}
              },
              "required": [
                "invoiceNo",
                "issueDate",
                "count",
                "extra",
                "customer",
                "items",
                "tags"
              ]
            }

            """.Replace("\r\n", "\n", StringComparison.Ordinal));
    }

    // The exported schema accepts for 'any' exactly what the record check accepts: a required 'any' field and an item
    // of an 'any' array take every value but null; an optional 'any' field takes anything, also null or nothing.
    [Test]
    [Arguments("""{ "required": 1, "list": [1] }""", true)]
    [Arguments("""{ "required": "x", "list": [], "optional": null }""", true)]
    [Arguments("""{ "required": { "a": 1 }, "list": [{}], "optional": [1] }""", true)]
    [Arguments("""{ "required": null, "list": [] }""", false)]
    [Arguments("""{ "list": [] }""", false)]
    [Arguments("""{ "required": 1, "list": [null] }""", false)]
    public async Task AnySchema_AcceptsWhatTheRecordCheckAccepts(string record, bool valid)
    {
        var template = DocumentTemplate.Parse("---\ndata:\n  required: any\n  optional: any?\n  list[]: any\n---\nText\n");
        using var json = JsonDocument.Parse(record);
        using var schema = JsonDocument.Parse(template.DataSchema);
        var properties = schema.RootElement.GetProperty("properties");

        await Assert.That(template.Validate([json.RootElement]).IsValid).IsEqualTo(valid);
        var accepted = await AcceptsAny(properties, "required", json.RootElement) && await AcceptsAny(properties, "optional", json.RootElement);
        foreach (var item in json.RootElement.GetProperty("list").EnumerateArray())
        {
            accepted = accepted && await AcceptsValue(properties.GetProperty("list").GetProperty("items"), item);
        }

        await Assert.That(accepted).IsEqualTo(valid);
        await Assert.That(schema.RootElement.GetProperty("required").EnumerateArray().Select(name => name.GetString())).IsEquivalentTo(new string?[] { "required", "list" }, CollectionOrdering.Matching);
    }

    // The two 'any' forms the writer uses: {} (anything) and {"not": {"type": "null"}}.
    private static async Task<bool> AcceptsAny(JsonElement properties, string name, JsonElement record)
    {
        return record.TryGetProperty(name, out var value) ? await AcceptsValue(properties.GetProperty(name), value) : name != "required";
    }

    private static async Task<bool> AcceptsValue(JsonElement schema, JsonElement value)
    {
        var keywords = schema.EnumerateObject().Select(property => property.Name).ToList();
        if (keywords.Count == 0)
        {
            return true;
        }

        await Assert.That(keywords).IsEquivalentTo(["not"], CollectionOrdering.Matching);
        await Assert.That(JsonSerializer.Serialize(schema.GetProperty("not"))).IsEqualTo("""{"type":"null"}""");
        return value.ValueKind != JsonValueKind.Null;
    }

    [Test]
    public async Task DataSchema_IsTheSameForEveryParse()
    {
        await Assert.That(DocumentTemplate.Parse(DeclaredInvoice).DataSchema).IsEqualTo(DocumentTemplate.Parse(DeclaredInvoice).DataSchema);
        await Assert.That(DocumentTemplate.Parse(DeclaredInvoice).DataSchema).DoesNotContain("\r", StringComparison.Ordinal);
    }

    [Test]
    public async Task DataFileSchema_IsAnArrayOfRecords_WithSchemaOnlyAtTheRoot()
    {
        using var schema = JsonDocument.Parse(DocumentTemplate.Parse(DeclaredInvoice).DataFileSchema());

        await Assert.That(schema.RootElement.GetProperty("$schema").GetString()).IsEqualTo(DataSchemaWriter.SchemaUri);
        await Assert.That(schema.RootElement.GetProperty("type").GetString()).IsEqualTo("array");
        var items = schema.RootElement.GetProperty("items");
        await Assert.That(items.TryGetProperty("$schema", out _)).IsFalse();
        await Assert.That(items.GetProperty("type").GetString()).IsEqualTo("object");
        await Assert.That(items.GetProperty("properties").TryGetProperty("invoiceNo", out _)).IsTrue();
    }

    // ---- template schema ----

    [Test]
    public async Task SchemaCommand_WithOutput_WritesTheArraySchemaWithTheDeclaredProperties()
    {
        using var scope = new TempDirectory();
        var template = Write(scope, "invoice.md", DeclaredInvoice);
        var output = Path.Combine(scope.Path, "invoice.schema.json");

        var run = Run("template", "schema", "--template", template, "--output", output);

        await Assert.That(run.ExitCode).IsEqualTo(0);
        await Assert.That(run.Error).IsEmpty();
        using var schema = JsonDocument.Parse(File.ReadAllText(output));
        await Assert.That(schema.RootElement.GetProperty("type").GetString()).IsEqualTo("array");
        var items = schema.RootElement.GetProperty("items");
        await Assert.That(items.GetProperty("properties").GetProperty("count").GetProperty("type").GetString()).IsEqualTo("integer");
        await Assert.That(items.GetProperty("required").EnumerateArray().Select(name => name.GetString())).Contains("invoiceNo");
        await Assert.That(run.Output).Contains(output, StringComparison.Ordinal);
    }

    [Test]
    public async Task SchemaCommand_WithoutOutput_WritesToStandardOutput()
    {
        using var scope = new TempDirectory();
        var template = Write(scope, "invoice.md", DeclaredInvoice);

        var run = Run("template", "schema", "--template", template);

        await Assert.That(run.ExitCode).IsEqualTo(0);
        await Assert.That(run.Output.Replace("\r\n", "\n", StringComparison.Ordinal)).IsEqualTo(DocumentTemplate.Parse(DeclaredInvoice).DataFileSchema());
    }

    [Test]
    public async Task SchemaCommand_Record_WritesTheSchemaOfOneRecord()
    {
        using var scope = new TempDirectory();
        var template = Write(scope, "invoice.md", DeclaredInvoice);

        var run = Run("template", "schema", "--template", template, "--record");

        await Assert.That(run.ExitCode).IsEqualTo(0);
        await Assert.That(run.Output.Replace("\r\n", "\n", StringComparison.Ordinal)).IsEqualTo(DocumentTemplate.Parse(DeclaredInvoice).DataSchema);
    }

    [Test]
    public async Task SchemaCommand_ExistingOutput_FailsWithoutForce_AndIsOverwrittenWithForce()
    {
        using var scope = new TempDirectory();
        var template = Write(scope, "invoice.md", DeclaredInvoice);
        var output = Write(scope, "invoice.schema.json", "keep");

        var refused = Run("template", "schema", "--template", template, "--output", output);

        await Assert.That(refused.ExitCode).IsEqualTo(1);
        await Assert.That(refused.Error).Contains("--force", StringComparison.Ordinal);
        await Assert.That(File.ReadAllText(output)).IsEqualTo("keep");

        var forced = Run("template", "schema", "--template", template, "--output", output, "--force", "--record");

        await Assert.That(forced.ExitCode).IsEqualTo(0);
        await Assert.That(File.ReadAllText(output)).IsEqualTo(DocumentTemplate.Parse(DeclaredInvoice).DataSchema);
    }

    [Test]
    public async Task SchemaCommand_WithoutDeclaration_WritesTheInferredSchema()
    {
        using var scope = new TempDirectory();
        var template = Write(scope, "quote.md", "Total: {{ total | currency:EUR }}\n");

        var run = Run("template", "schema", "--template", template, "--record");

        await Assert.That(run.ExitCode).IsEqualTo(0);
        using var schema = JsonDocument.Parse(run.Output);
        await Assert.That(schema.RootElement.GetProperty("properties").GetProperty("total").GetProperty("type").GetString()).IsEqualTo("number");
    }

    [Test]
    public async Task SchemaCommand_InvalidTemplate_ExitsOneWithTheError()
    {
        using var scope = new TempDirectory();
        var template = Write(scope, "bad.md", "---\ndata:\n  total: money\n---\nBody\n");

        var run = Run("template", "schema", "--template", template);

        await Assert.That(run.ExitCode).IsEqualTo(1);
        await Assert.That(run.Error).Contains("'money'", StringComparison.Ordinal);
        await Assert.That(run.Output).IsEmpty();
    }

    // ---- Examples ----

    public static IEnumerable<(string, string)> ExampleTemplatesAndData()
    {
        var data = new List<(string, string)>();
        foreach (var example in Directory.GetDirectories(TemplateRenderingIntegrationTests.ExamplePath()).Order(StringComparer.Ordinal))
        {
            var templates = Path.Combine(example, "templates");
            var records = Path.Combine(example, "data");
            if (!Directory.Exists(templates) || !Directory.Exists(records))
            {
                continue;
            }

            foreach (var template in Directory.GetFiles(templates, "*.md").Order(StringComparer.Ordinal))
            {
                // A template with a data file of its own name (quote.md, quote.json) is checked against that file only;
                // otherwise against every data file of its example (the typography samples share one).
                var own = Path.Combine(records, Path.GetFileNameWithoutExtension(template) + ".json");
                string[] files = File.Exists(own) ? [own] : Directory.GetFiles(records, "*.json");
                foreach (var file in files.Order(StringComparer.Ordinal))
                {
                    data.Add((
                        string.Join('/', Path.GetFileName(example), "templates", Path.GetFileName(template)),
                        string.Join('/', Path.GetFileName(example), "data", Path.GetFileName(file))));
                }
            }
        }

        return data;
    }

    [Test]
    [MethodDataSource(nameof(ExampleTemplatesAndData))]
    public async Task EveryExamplesRecords_PassTheTemplatesDataDeclaration(string template, string data)
    {
        var example = TemplateRenderingIntegrationTests.ExamplePath(template.Split('/')[0]);
        var parsed = DocumentTemplate.Load(
            TemplateRenderingIntegrationTests.ExamplePath(template.Split('/')),
            new TemplateOptions { Assets = new DirectoryAssetProvider(TemplateRenderingIntegrationTests.ExamplePath(), Path.Combine(example, "templates")) });
        using var records = JsonDocument.Parse(File.ReadAllText(TemplateRenderingIntegrationTests.ExamplePath(data.Split('/'))));

        var result = parsed.Validate(records.RootElement.EnumerateArray().Select(record => (object)record.Clone()).ToList());

        await Assert.That(result.IsValid).IsTrue().Because(string.Join(Environment.NewLine, result.Errors));
    }

    [Test]
    public async Task InvoiceExample_DeclaresItsData()
    {
        var invoice = DocumentTemplate.Load(
            TemplateRenderingIntegrationTests.ExamplePath("invoices", "templates", "invoice.md"),
            new TemplateOptions
            {
                Assets = new DirectoryAssetProvider(
                    TemplateRenderingIntegrationTests.ExamplePath("invoices"),
                    TemplateRenderingIntegrationTests.ExamplePath("invoices", "templates"))
            });

        await Assert.That(invoice.DataShape.Declared).IsTrue();
        await Assert.That(invoice.DataShape.Fields).Contains(field => field.Name == "items" && field.Kind == DataFieldKind.Array);
    }

    private static DataShape Infer(string markdown) => DocumentTemplate.Parse(markdown).DataShape;

    private static async Task<DataField> Field(DataShape shape, string name) => await Assert.That(shape.Fields).HasSingleItem(field => field.Name == name);

    private static string Write(TempDirectory scope, string name, string content)
    {
        var path = Path.Combine(scope.Path, name);
        File.WriteAllText(path, content);
        return path;
    }

    private static CommandRun Run(params string[] args)
    {
        using var output = new StringWriter();
        using var error = new StringWriter();
        using var input = new StringReader(string.Empty);

        var exitCode = NetPdfCommandLine.Run(args, new InvocationConfiguration { Output = output, Error = error }, input);

        return new CommandRun(exitCode, output.ToString(), error.ToString());
    }
}
