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

    [Fact]
    public void Inferred_FromFiltersAndRows()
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
        Assert.Equal("string", properties.GetProperty("issueDate").GetProperty("type").GetString());
        Assert.Equal("date", properties.GetProperty("issueDate").GetProperty("format").GetString());
        var items = properties.GetProperty("items");
        Assert.Equal("array", items.GetProperty("type").GetString());
        Assert.Equal("object", items.GetProperty("items").GetProperty("type").GetString());
        Assert.Equal("number", items.GetProperty("items").GetProperty("properties").GetProperty("amount").GetProperty("type").GetString());
        Assert.Equal(["issueDate", "items"], schema.RootElement.GetProperty("required").EnumerateArray().Select(name => name.GetString()));
    }

    [Fact]
    public void Inferred_PathsBecomeObjects_InTemplateOrder()
    {
        var shape = Infer("{{ customer.name }} {{ invoiceNo }} {{ customer.address.city }}\n");

        Assert.Equal(["customer", "invoiceNo"], shape.Fields.Select(field => field.Name));
        var customer = shape.Fields[0];
        Assert.Equal(DataFieldKind.Object, customer.Kind);
        Assert.Equal(["name", "address"], customer.Children.Select(child => child.Name));
        Assert.Equal(DataFieldKind.Any, customer.Children[0].Kind);
        Assert.Equal(DataFieldKind.Object, customer.Children[1].Kind);
        Assert.Equal("city", Assert.Single(customer.Children[1].Children).Name);
        Assert.False(shape.Declared);
    }

    [Fact]
    public void Inferred_RowPathsGoToTheItem_RecordPrefixedOnesToTheRecord_AndTheHeaderToTheRecord()
    {
        var shape = Infer("""
            :::table rowsFrom=items
            | {{ heading }} | B |
            |---|---|
            | {{ description }} | {{ record.currency }} |
            :::
            """);

        Assert.Equal(["items", "heading", "currency"], shape.Fields.Select(field => field.Name));
        var items = shape.Fields[0];
        Assert.Equal((DataFieldKind.Array, DataFieldKind.Object), (items.Kind, items.ItemKind));
        Assert.Equal("description", Assert.Single(items.Children).Name);
    }

    [Fact]
    public void Inferred_NumericSegmentsIndexArrays()
    {
        var shape = Infer("{{ items.0.amount | number }} {{ tags.1 }}\n");

        var items = Field(shape, "items");
        Assert.Equal((DataFieldKind.Array, DataFieldKind.Object), (items.Kind, items.ItemKind));
        Assert.Equal(DataFieldKind.Number, Assert.Single(items.Children).Kind);
        var tags = Field(shape, "tags");
        Assert.Equal((DataFieldKind.Array, DataFieldKind.Any), (tags.Kind, tags.ItemKind));
    }

    [Fact]
    public void Inferred_TypesFromFilters_UnfilteredUsesAddNone_AndConflictsGiveAny()
    {
        var shape = Infer("""
            {{ total | currency:EUR }} {{ total }} {{ rate | percent }} {{ count | number:0 }}
            {{ due | date:d MMMM yyyy }} {{ mixed | date }} {{ mixed | currency:EUR }} {{ plain }}
            """);

        Assert.Equal(DataFieldKind.Number, Field(shape, "total").Kind);
        Assert.Equal(DataFieldKind.Number, Field(shape, "rate").Kind);
        Assert.Equal(DataFieldKind.Number, Field(shape, "count").Kind);
        Assert.Equal(DataFieldKind.Date, Field(shape, "due").Kind);
        Assert.Equal(DataFieldKind.Any, Field(shape, "mixed").Kind);
        Assert.Equal(DataFieldKind.Any, Field(shape, "plain").Kind);
    }

    [Fact]
    public void Inferred_OptionalWhenEveryUseIsUnderAnIfOrHasDefault()
    {
        var shape = Infer("""
            {{ reference | default:"-" }} {{ name }} {{ both | default:"" }}

            :::if condition=showNote
            {{ note }} {{ both }} {{ customer.vat }}
            :::

            {{ customer.name }}
            """);

        Assert.True(Field(shape, "reference").Optional);
        Assert.False(Field(shape, "name").Optional);
        Assert.True(Field(shape, "both").Optional);
        Assert.False(Field(shape, "showNote").Optional);
        Assert.True(Field(shape, "note").Optional);
        var customer = Field(shape, "customer");
        Assert.False(customer.Optional);
        Assert.True(customer.Children[0].Optional);
        Assert.False(customer.Children[1].Optional);
    }

    [Fact]
    public void Inferred_FieldsOfATableUnderAnIf_AreOptional()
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

        var items = Field(shape, "items");
        Assert.Equal(DataFieldKind.Array, items.Kind);
        Assert.True(items.Optional);
        Assert.True(Assert.Single(items.Children).Optional);
        Assert.True(Field(shape, "currency").Optional);
        Assert.False(Field(shape, "showItems").Optional);
    }

    [Fact]
    public void Inferred_RowFieldsOfATableOutsideAnIf_AreRequired()
    {
        var shape = Infer(":::table rowsFrom=items\n| A |\n|---|\n| {{ amount | number }} |\n:::\n");

        var items = Field(shape, "items");
        Assert.False(items.Optional);
        Assert.False(Assert.Single(items.Children).Optional);
    }

    [Fact]
    public void Inferred_ConditionAndRowsFromOnOneField_StayAnArray()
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

        Assert.Equal(DataFieldKind.Array, Field(shape, "lines").Kind);
    }

    [Fact]
    public void Inferred_IncludesImagePathsLinksAndTheDocumentTitle()
    {
        var shape = Infer("""
            ---
            documentTitle: "Invoice {{ invoiceNo }}"
            ---
            ![logo]({{ logo }})

            See [the site]({{ site.url }}).
            """);

        Assert.Equal(["invoiceNo", "logo", "site"], shape.Fields.Select(field => field.Name));
    }

    [Fact]
    public void Inferred_ShapeIsNotEnforced()
    {
        var template = DocumentTemplate.Parse("{{ total | currency:EUR }} {{ name | default:\"-\" }}\n");

        Assert.NotEmpty(template.Render(new { Total = 12.5m, Extra = "x" }));
    }

    // ---- JSON Schema ----

    [Fact]
    public void DeclaredSchema_IsJsonSchema202012_WithTypesFormatsRequiredAndNullableOptionals()
    {
        var template = DocumentTemplate.Parse(DeclaredInvoice);

        Assert.Equal(
            """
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

            """.Replace("\r\n", "\n", StringComparison.Ordinal),
            template.DataSchema);
    }

    // The exported schema accepts for 'any' exactly what the record check accepts: a required 'any' field and an item
    // of an 'any' array take every value but null; an optional 'any' field takes anything, also null or nothing.
    [Theory]
    [InlineData("""{ "required": 1, "list": [1] }""", true)]
    [InlineData("""{ "required": "x", "list": [], "optional": null }""", true)]
    [InlineData("""{ "required": { "a": 1 }, "list": [{}], "optional": [1] }""", true)]
    [InlineData("""{ "required": null, "list": [] }""", false)]
    [InlineData("""{ "list": [] }""", false)]
    [InlineData("""{ "required": 1, "list": [null] }""", false)]
    public void AnySchema_AcceptsWhatTheRecordCheckAccepts(string record, bool valid)
    {
        var template = DocumentTemplate.Parse("---\ndata:\n  required: any\n  optional: any?\n  list[]: any\n---\nText\n");
        using var json = JsonDocument.Parse(record);
        using var schema = JsonDocument.Parse(template.DataSchema);
        var properties = schema.RootElement.GetProperty("properties");

        Assert.Equal(valid, template.Validate([json.RootElement]).IsValid);
        Assert.Equal(valid, AcceptsAny(properties, "required", json.RootElement) &&
            AcceptsAny(properties, "optional", json.RootElement) &&
            json.RootElement.GetProperty("list").EnumerateArray().All(item => AcceptsValue(properties.GetProperty("list").GetProperty("items"), item)));
        Assert.Equal(["required", "list"], schema.RootElement.GetProperty("required").EnumerateArray().Select(name => name.GetString()));
    }

    // The two 'any' forms the writer uses: {} (anything) and {"not": {"type": "null"}}.
    private static bool AcceptsAny(JsonElement properties, string name, JsonElement record)
    {
        return record.TryGetProperty(name, out var value) ? AcceptsValue(properties.GetProperty(name), value) : name != "required";
    }

    private static bool AcceptsValue(JsonElement schema, JsonElement value)
    {
        var keywords = schema.EnumerateObject().Select(property => property.Name).ToList();
        if (keywords.Count == 0)
        {
            return true;
        }

        Assert.Equal(["not"], keywords);
        Assert.Equal("""{"type":"null"}""", JsonSerializer.Serialize(schema.GetProperty("not")));
        return value.ValueKind != JsonValueKind.Null;
    }

    [Fact]
    public void DataSchema_IsTheSameForEveryParse()
    {
        Assert.Equal(DocumentTemplate.Parse(DeclaredInvoice).DataSchema, DocumentTemplate.Parse(DeclaredInvoice).DataSchema);
        Assert.DoesNotContain("\r", DocumentTemplate.Parse(DeclaredInvoice).DataSchema, StringComparison.Ordinal);
    }

    [Fact]
    public void DataFileSchema_IsAnArrayOfRecords_WithSchemaOnlyAtTheRoot()
    {
        using var schema = JsonDocument.Parse(DocumentTemplate.Parse(DeclaredInvoice).DataFileSchema());

        Assert.Equal(DataSchemaWriter.SchemaUri, schema.RootElement.GetProperty("$schema").GetString());
        Assert.Equal("array", schema.RootElement.GetProperty("type").GetString());
        var items = schema.RootElement.GetProperty("items");
        Assert.False(items.TryGetProperty("$schema", out _));
        Assert.Equal("object", items.GetProperty("type").GetString());
        Assert.True(items.GetProperty("properties").TryGetProperty("invoiceNo", out _));
    }

    // ---- template schema ----

    [Fact]
    public void SchemaCommand_WithOutput_WritesTheArraySchemaWithTheDeclaredProperties()
    {
        using var scope = new TempDirectory();
        var template = Write(scope, "invoice.md", DeclaredInvoice);
        var output = Path.Combine(scope.Path, "invoice.schema.json");

        var run = Run("template", "schema", "--template", template, "--output", output);

        Assert.Equal(0, run.ExitCode);
        Assert.Empty(run.Error);
        using var schema = JsonDocument.Parse(File.ReadAllText(output));
        Assert.Equal("array", schema.RootElement.GetProperty("type").GetString());
        var items = schema.RootElement.GetProperty("items");
        Assert.Equal("integer", items.GetProperty("properties").GetProperty("count").GetProperty("type").GetString());
        Assert.Contains("invoiceNo", items.GetProperty("required").EnumerateArray().Select(name => name.GetString()));
        Assert.Contains(output, run.Output, StringComparison.Ordinal);
    }

    [Fact]
    public void SchemaCommand_WithoutOutput_WritesToStandardOutput()
    {
        using var scope = new TempDirectory();
        var template = Write(scope, "invoice.md", DeclaredInvoice);

        var run = Run("template", "schema", "--template", template);

        Assert.Equal(0, run.ExitCode);
        Assert.Equal(DocumentTemplate.Parse(DeclaredInvoice).DataFileSchema(), run.Output.Replace("\r\n", "\n", StringComparison.Ordinal));
    }

    [Fact]
    public void SchemaCommand_Record_WritesTheSchemaOfOneRecord()
    {
        using var scope = new TempDirectory();
        var template = Write(scope, "invoice.md", DeclaredInvoice);

        var run = Run("template", "schema", "--template", template, "--record");

        Assert.Equal(0, run.ExitCode);
        Assert.Equal(DocumentTemplate.Parse(DeclaredInvoice).DataSchema, run.Output.Replace("\r\n", "\n", StringComparison.Ordinal));
    }

    [Fact]
    public void SchemaCommand_ExistingOutput_FailsWithoutForce_AndIsOverwrittenWithForce()
    {
        using var scope = new TempDirectory();
        var template = Write(scope, "invoice.md", DeclaredInvoice);
        var output = Write(scope, "invoice.schema.json", "keep");

        var refused = Run("template", "schema", "--template", template, "--output", output);

        Assert.Equal(1, refused.ExitCode);
        Assert.Contains("--force", refused.Error, StringComparison.Ordinal);
        Assert.Equal("keep", File.ReadAllText(output));

        var forced = Run("template", "schema", "--template", template, "--output", output, "--force", "--record");

        Assert.Equal(0, forced.ExitCode);
        Assert.Equal(DocumentTemplate.Parse(DeclaredInvoice).DataSchema, File.ReadAllText(output));
    }

    [Fact]
    public void SchemaCommand_WithoutDeclaration_WritesTheInferredSchema()
    {
        using var scope = new TempDirectory();
        var template = Write(scope, "quote.md", "Total: {{ total | currency:EUR }}\n");

        var run = Run("template", "schema", "--template", template, "--record");

        Assert.Equal(0, run.ExitCode);
        using var schema = JsonDocument.Parse(run.Output);
        Assert.Equal("number", schema.RootElement.GetProperty("properties").GetProperty("total").GetProperty("type").GetString());
    }

    [Fact]
    public void SchemaCommand_InvalidTemplate_ExitsOneWithTheError()
    {
        using var scope = new TempDirectory();
        var template = Write(scope, "bad.md", "---\ndata:\n  total: money\n---\nBody\n");

        var run = Run("template", "schema", "--template", template);

        Assert.Equal(1, run.ExitCode);
        Assert.Contains("'money'", run.Error, StringComparison.Ordinal);
        Assert.Empty(run.Output);
    }

    // ---- Examples ----

    public static TheoryData<string, string> ExampleTemplatesAndData()
    {
        var data = new TheoryData<string, string>();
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
                    data.Add(
                        string.Join('/', Path.GetFileName(example), "templates", Path.GetFileName(template)),
                        string.Join('/', Path.GetFileName(example), "data", Path.GetFileName(file)));
                }
            }
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(ExampleTemplatesAndData))]
    public void EveryExamplesRecords_PassTheTemplatesDataDeclaration(string template, string data)
    {
        var example = TemplateRenderingIntegrationTests.ExamplePath(template.Split('/')[0]);
        var parsed = DocumentTemplate.Load(
            TemplateRenderingIntegrationTests.ExamplePath(template.Split('/')),
            new TemplateOptions { Assets = new DirectoryAssetProvider(TemplateRenderingIntegrationTests.ExamplePath(), Path.Combine(example, "templates")) });
        using var records = JsonDocument.Parse(File.ReadAllText(TemplateRenderingIntegrationTests.ExamplePath(data.Split('/'))));

        var result = parsed.Validate(records.RootElement.EnumerateArray().Select(record => (object)record.Clone()).ToList());

        Assert.True(result.IsValid, string.Join(Environment.NewLine, result.Errors));
    }

    [Fact]
    public void InvoiceExample_DeclaresItsData()
    {
        var invoice = DocumentTemplate.Load(
            TemplateRenderingIntegrationTests.ExamplePath("invoices", "templates", "invoice.md"),
            new TemplateOptions
            {
                Assets = new DirectoryAssetProvider(
                    TemplateRenderingIntegrationTests.ExamplePath("invoices"),
                    TemplateRenderingIntegrationTests.ExamplePath("invoices", "templates"))
            });

        Assert.True(invoice.DataShape.Declared);
        Assert.Contains(invoice.DataShape.Fields, field => field.Name == "items" && field.Kind == DataFieldKind.Array);
    }

    private static DataShape Infer(string markdown) => DocumentTemplate.Parse(markdown).DataShape;

    private static DataField Field(DataShape shape, string name) => Assert.Single(shape.Fields, field => field.Name == name);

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
