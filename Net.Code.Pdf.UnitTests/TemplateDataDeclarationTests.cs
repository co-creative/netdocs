using Net.Code.Pdf.Templating;
using Net.Code.Pdf.Templating.Services;

namespace Net.Code.Pdf.UnitTests;

/// <summary>
/// The front matter's <c>data:</c> section (openspec/changes/template-data-schema, requirement "Data declaration in
/// the front matter"): fields, objects, arrays of objects and of values, optional fields, and the errors for unknown
/// types, malformed lines and duplicates.
/// </summary>
public sealed class TemplateDataDeclarationTests
{
    private const string Invoice = """
        ---
        data:
          invoiceNo: string
          issueDate: date
          # optional: may be missing or null
          reference: string?
          customer:
            name: string
          items[]:
            description: string
            amount: number
          tags[]: string
          meta?:
            createdAt: datetime
          lines[]?:
            count: integer
          flags[]: boolean?
          extra: any
        ---
        Body
        """;

    [Fact]
    public void DeclaredInvoice_ParsesEveryFieldWithItsTypeOptionalityAndLine()
    {
        var shape = Parse(Invoice);

        Assert.True(shape.Declared);
        Assert.Equal(
            ["invoiceNo", "issueDate", "reference", "customer", "items", "tags", "meta", "lines", "flags", "extra"],
            shape.Fields.Select(field => field.Name));

        AssertField(shape, "invoiceNo", DataFieldKind.String, optional: false, line: 3);
        AssertField(shape, "issueDate", DataFieldKind.Date, optional: false, line: 4);
        AssertField(shape, "reference", DataFieldKind.String, optional: true, line: 6);
        AssertField(shape, "extra", DataFieldKind.Any, optional: false, line: 18);

        var customer = Field(shape, "customer");
        Assert.Equal(DataFieldKind.Object, customer.Kind);
        Assert.Null(customer.ItemKind);
        var name = Assert.Single(customer.Children);
        Assert.Equal(("name", DataFieldKind.String, 8), (name.Name, name.Kind, name.Line));

        var items = Field(shape, "items");
        Assert.Equal((DataFieldKind.Array, DataFieldKind.Object, false), (items.Kind, items.ItemKind, items.Optional));
        Assert.Equal(["description", "amount"], items.Children.Select(child => child.Name));
        Assert.Equal(DataFieldKind.Number, items.Children[1].Kind);

        var tags = Field(shape, "tags");
        Assert.Equal((DataFieldKind.Array, DataFieldKind.String, false), (tags.Kind, tags.ItemKind, tags.Optional));
        Assert.Empty(tags.Children);

        var meta = Field(shape, "meta");
        Assert.Equal((DataFieldKind.Object, true), (meta.Kind, meta.Optional));
        Assert.Equal(DataFieldKind.DateTime, Assert.Single(meta.Children).Kind);

        var lines = Field(shape, "lines");
        Assert.Equal((DataFieldKind.Array, DataFieldKind.Object, true), (lines.Kind, lines.ItemKind, lines.Optional));
        Assert.Equal(DataFieldKind.Integer, Assert.Single(lines.Children).Kind);

        var flags = Field(shape, "flags");
        Assert.Equal((DataFieldKind.Array, DataFieldKind.Boolean, true), (flags.Kind, flags.ItemKind, flags.Optional));
    }

    [Fact]
    public void WithoutDataSection_TheDefinitionHasNoDeclaration()
    {
        Assert.Null(MarkdownTemplateParser.Parse("---\nculture: nl-BE\n---\nBody\n", "t.md").Data);
    }

    [Fact]
    public void CommentsAtTheStartOfALine_DontEndTheSection()
    {
        var shape = Parse("---\ndata:\n  a: string\n# the totals\n  b: number\n# after\nculture: nl-BE\n---\nBody\n");

        Assert.Equal(["a", "b"], shape.Fields.Select(field => field.Name));
    }

    [Fact]
    public void TypesAndTheDataKey_IgnoreCase()
    {
        var shape = Parse("---\nDATA:\n  total: Number\n  when: DateTime?\n---\nBody\n");

        AssertField(shape, "total", DataFieldKind.Number, optional: false, line: 3);
        AssertField(shape, "when", DataFieldKind.DateTime, optional: true, line: 4);
    }

    [Fact]
    public void DataSection_CanComeBeforeAndAfterOtherSections()
    {
        var shape = Parse("---\nculture: nl-BE\ndata:\n  a: string\n\n  b: number\npage:\n  size: A4\n---\nBody\n");

        Assert.Equal(["a", "b"], shape.Fields.Select(field => field.Name));
    }

    [Fact]
    public void UnknownType_FailsNamingTheTypeItsLineAndTheSupportedTypes()
    {
        var exception = ParseFails("---\ndata:\n  invoiceNo: string\n  total: money\n---\nBody\n");

        Assert.Equal(4, exception.Line);
        Assert.Contains("'money'", exception.Message, StringComparison.Ordinal);
        Assert.Contains("line 4", exception.Message, StringComparison.Ordinal);
        Assert.Contains("string, number, integer, boolean, date, datetime, any", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void MisspeltType_SuggestsTheClosestType()
    {
        var exception = ParseFails("---\ndata:\n  total: numbr\n---\nBody\n");

        Assert.Contains("Did you mean 'number'?", exception.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("  total = number")]
    [InlineData("  to tal: number")]
    [InlineData("  items[2]: number")]
    [InlineData("  - total: number")]
    public void MalformedLine_FailsNamingTheLine(string line)
    {
        var exception = ParseFails($"---\ndata:\n  ok: string\n{line}\n---\nBody\n");

        Assert.Equal(4, exception.Line);
        Assert.Contains("Malformed data field line", exception.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("---\ndata:\n    invoiceNo: string\n  total: number\n---\nBody\n", 4)]
    [InlineData("---\ndata:\n  customer:\n      name: string\n    vat: string\n---\nBody\n", 5)]
    public void MisalignedLine_FailsNamingTheLine_InsteadOfBeingDropped(string template, int line)
    {
        var exception = ParseFails(template);

        Assert.Equal(line, exception.Line);
        Assert.Contains("doesn't line up with the fields above it", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void DuplicateField_FailsNamingTheLineOfBoth()
    {
        var exception = ParseFails("---\ndata:\n  total: number\n  customer:\n    name: string\n  Total: string\n---\nBody\n");

        Assert.Equal(6, exception.Line);
        Assert.Contains("'Total' is declared twice", exception.Message, StringComparison.Ordinal);
        Assert.Contains("line 3", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void SameNameAtDifferentLevels_IsNoDuplicate()
    {
        var shape = Parse("---\ndata:\n  name: string\n  customer:\n    name: string\n---\nBody\n");

        Assert.Equal(2, shape.Fields.Count);
    }

    [Fact]
    public void OptionalMarkOnTheNameOfATypedField_FailsShowingWhereItGoes()
    {
        var exception = ParseFails("---\ndata:\n  reference?: string\n---\nBody\n");

        Assert.Equal(3, exception.Line);
        Assert.Contains("'reference: string?'", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void TypedFieldWithIndentedFields_Fails()
    {
        var exception = ParseFails("---\ndata:\n  customer: string\n    name: string\n---\nBody\n");

        Assert.Equal(4, exception.Line);
        Assert.Contains("can't have indented fields", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ObjectWithoutFields_Fails()
    {
        var exception = ParseFails("---\ndata:\n  customer:\n  total: number\n---\nBody\n");

        Assert.Equal(3, exception.Line);
        Assert.Contains("'customer' has no type and no indented fields", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void EmptyDataSection_Fails()
    {
        var exception = ParseFails("---\ndata:\n  # nothing yet\nculture: nl-BE\n---\nBody\n");

        Assert.Equal(2, exception.Line);
        Assert.Contains("declares no fields", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void DataWithAValue_Fails()
    {
        var exception = ParseFails("---\ndata: invoice.schema.json\n---\nBody\n");

        Assert.Equal(2, exception.Line);
        Assert.Contains("not a value", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void SecondDataSection_Fails()
    {
        var exception = ParseFails("---\ndata:\n  a: string\ndata:\n  b: string\n---\nBody\n");

        Assert.Equal(4, exception.Line);
    }

    [Fact]
    public void TabInTheDeclaration_Fails()
    {
        var exception = ParseFails("---\ndata:\n\ttotal: number\n---\nBody\n");

        Assert.Equal(3, exception.Line);
        Assert.Contains("Tabs", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void MisspeltDataKey_SuggestsData()
    {
        var exception = ParseFails("---\ndatta:\n  total: number\n---\nBody\n");

        Assert.Contains("Did you mean 'data'?", exception.Message, StringComparison.Ordinal);
    }

    internal static DataShape Parse(string markdown)
    {
        var shape = MarkdownTemplateParser.Parse(markdown, "t.md").Data;
        Assert.NotNull(shape);
        return shape;
    }

    private static DocumentTemplateException ParseFails(string markdown)
    {
        return Assert.Throws<DocumentTemplateException>(() => DocumentTemplate.Parse(markdown));
    }

    private static DataField Field(DataShape shape, string name)
    {
        return Assert.Single(shape.Fields, field => field.Name == name);
    }

    private static void AssertField(DataShape shape, string name, DataFieldKind kind, bool optional, int line)
    {
        var field = Field(shape, name);
        Assert.Equal((kind, optional, line), (field.Kind, field.Optional, field.Line));
    }
}
