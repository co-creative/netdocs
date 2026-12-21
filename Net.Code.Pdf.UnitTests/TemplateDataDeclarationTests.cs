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

    [Test]
    public async Task DeclaredInvoice_ParsesEveryFieldWithItsTypeOptionalityAndLine()
    {
        var shape = Parse(Invoice);

        await Assert.That(shape.Declared).IsTrue();
        await Assert.That(shape.Fields.Select(field => field.Name)).IsEquivalentTo(["invoiceNo", "issueDate", "reference", "customer", "items", "tags", "meta", "lines", "flags", "extra"], CollectionOrdering.Matching);

        await AssertField(shape, "invoiceNo", DataFieldKind.String, optional: false, line: 3);
        await AssertField(shape, "issueDate", DataFieldKind.Date, optional: false, line: 4);
        await AssertField(shape, "reference", DataFieldKind.String, optional: true, line: 6);
        await AssertField(shape, "extra", DataFieldKind.Any, optional: false, line: 18);

        var customer = await Field(shape, "customer");
        await Assert.That(customer.Kind).IsEqualTo(DataFieldKind.Object);
        Assert.Null(customer.ItemKind);
        var name = await Assert.That(customer.Children).HasSingleItem();
        await Assert.That((name.Name, name.Kind, name.Line)).IsEqualTo(("name", DataFieldKind.String, 8));

        var items = await Field(shape, "items");
        await Assert.That((items.Kind, items.ItemKind, items.Optional)).IsEqualTo((DataFieldKind.Array, DataFieldKind.Object, false));
        await Assert.That(items.Children.Select(child => child.Name)).IsEquivalentTo(["description", "amount"], CollectionOrdering.Matching);
        await Assert.That(items.Children[1].Kind).IsEqualTo(DataFieldKind.Number);

        var tags = await Field(shape, "tags");
        await Assert.That((tags.Kind, tags.ItemKind, tags.Optional)).IsEqualTo((DataFieldKind.Array, DataFieldKind.String, false));
        await Assert.That(tags.Children).IsEmpty();

        var meta = await Field(shape, "meta");
        await Assert.That((meta.Kind, meta.Optional)).IsEqualTo((DataFieldKind.Object, true));
        await Assert.That((await Assert.That(meta.Children).HasSingleItem()).Kind).IsEqualTo(DataFieldKind.DateTime);

        var lines = await Field(shape, "lines");
        await Assert.That((lines.Kind, lines.ItemKind, lines.Optional)).IsEqualTo((DataFieldKind.Array, DataFieldKind.Object, true));
        await Assert.That((await Assert.That(lines.Children).HasSingleItem()).Kind).IsEqualTo(DataFieldKind.Integer);

        var flags = await Field(shape, "flags");
        await Assert.That((flags.Kind, flags.ItemKind, flags.Optional)).IsEqualTo((DataFieldKind.Array, DataFieldKind.Boolean, true));
    }

    [Test]
    public void WithoutDataSection_TheDefinitionHasNoDeclaration()
    {
        Assert.Null(MarkdownTemplateParser.Parse("---\nculture: nl-BE\n---\nBody\n", "t.md").Data);
    }

    [Test]
    public async Task CommentsAtTheStartOfALine_DontEndTheSection()
    {
        var shape = Parse("---\ndata:\n  a: string\n# the totals\n  b: number\n# after\nculture: nl-BE\n---\nBody\n");

        await Assert.That(shape.Fields.Select(field => field.Name)).IsEquivalentTo(["a", "b"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task TypesAndTheDataKey_IgnoreCase()
    {
        var shape = Parse("---\nDATA:\n  total: Number\n  when: DateTime?\n---\nBody\n");

        await AssertField(shape, "total", DataFieldKind.Number, optional: false, line: 3);
        await AssertField(shape, "when", DataFieldKind.DateTime, optional: true, line: 4);
    }

    [Test]
    public async Task DataSection_CanComeBeforeAndAfterOtherSections()
    {
        var shape = Parse("---\nculture: nl-BE\ndata:\n  a: string\n\n  b: number\npage:\n  size: A4\n---\nBody\n");

        await Assert.That(shape.Fields.Select(field => field.Name)).IsEquivalentTo(["a", "b"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task UnknownType_FailsNamingTheTypeItsLineAndTheSupportedTypes()
    {
        var exception = ParseFails("---\ndata:\n  invoiceNo: string\n  total: money\n---\nBody\n");

        await Assert.That(exception.Line).IsEqualTo(4);
        await Assert.That(exception.Message).Contains("'money'", StringComparison.Ordinal);
        await Assert.That(exception.Message).Contains("line 4", StringComparison.Ordinal);
        await Assert.That(exception.Message).Contains("string, number, integer, boolean, date, datetime, any", StringComparison.Ordinal);
    }

    [Test]
    public async Task MisspeltType_SuggestsTheClosestType()
    {
        var exception = ParseFails("---\ndata:\n  total: numbr\n---\nBody\n");

        await Assert.That(exception.Message).Contains("Did you mean 'number'?", StringComparison.Ordinal);
    }

    [Test]
    [Arguments("  total = number")]
    [Arguments("  to tal: number")]
    [Arguments("  items[2]: number")]
    [Arguments("  - total: number")]
    public async Task MalformedLine_FailsNamingTheLine(string line)
    {
        var exception = ParseFails($"---\ndata:\n  ok: string\n{line}\n---\nBody\n");

        await Assert.That(exception.Line).IsEqualTo(4);
        await Assert.That(exception.Message).Contains("Malformed data field line", StringComparison.Ordinal);
    }

    [Test]
    [Arguments("---\ndata:\n    invoiceNo: string\n  total: number\n---\nBody\n", 4)]
    [Arguments("---\ndata:\n  customer:\n      name: string\n    vat: string\n---\nBody\n", 5)]
    public async Task MisalignedLine_FailsNamingTheLine_InsteadOfBeingDropped(string template, int line)
    {
        var exception = ParseFails(template);

        await Assert.That(exception.Line).IsEqualTo(line);
        await Assert.That(exception.Message).Contains("doesn't line up with the fields above it", StringComparison.Ordinal);
    }

    [Test]
    public async Task DuplicateField_FailsNamingTheLineOfBoth()
    {
        var exception = ParseFails("---\ndata:\n  total: number\n  customer:\n    name: string\n  Total: string\n---\nBody\n");

        await Assert.That(exception.Line).IsEqualTo(6);
        await Assert.That(exception.Message).Contains("'Total' is declared twice", StringComparison.Ordinal);
        await Assert.That(exception.Message).Contains("line 3", StringComparison.Ordinal);
    }

    [Test]
    public async Task SameNameAtDifferentLevels_IsNoDuplicate()
    {
        var shape = Parse("---\ndata:\n  name: string\n  customer:\n    name: string\n---\nBody\n");

        await Assert.That(shape.Fields.Count).IsEqualTo(2);
    }

    [Test]
    public async Task OptionalMarkOnTheNameOfATypedField_FailsShowingWhereItGoes()
    {
        var exception = ParseFails("---\ndata:\n  reference?: string\n---\nBody\n");

        await Assert.That(exception.Line).IsEqualTo(3);
        await Assert.That(exception.Message).Contains("'reference: string?'", StringComparison.Ordinal);
    }

    [Test]
    public async Task TypedFieldWithIndentedFields_Fails()
    {
        var exception = ParseFails("---\ndata:\n  customer: string\n    name: string\n---\nBody\n");

        await Assert.That(exception.Line).IsEqualTo(4);
        await Assert.That(exception.Message).Contains("can't have indented fields", StringComparison.Ordinal);
    }

    [Test]
    public async Task ObjectWithoutFields_Fails()
    {
        var exception = ParseFails("---\ndata:\n  customer:\n  total: number\n---\nBody\n");

        await Assert.That(exception.Line).IsEqualTo(3);
        await Assert.That(exception.Message).Contains("'customer' has no type and no indented fields", StringComparison.Ordinal);
    }

    [Test]
    public async Task EmptyDataSection_Fails()
    {
        var exception = ParseFails("---\ndata:\n  # nothing yet\nculture: nl-BE\n---\nBody\n");

        await Assert.That(exception.Line).IsEqualTo(2);
        await Assert.That(exception.Message).Contains("declares no fields", StringComparison.Ordinal);
    }

    [Test]
    public async Task DataWithAValue_Fails()
    {
        var exception = ParseFails("---\ndata: invoice.schema.json\n---\nBody\n");

        await Assert.That(exception.Line).IsEqualTo(2);
        await Assert.That(exception.Message).Contains("not a value", StringComparison.Ordinal);
    }

    [Test]
    public async Task SecondDataSection_Fails()
    {
        var exception = ParseFails("---\ndata:\n  a: string\ndata:\n  b: string\n---\nBody\n");

        await Assert.That(exception.Line).IsEqualTo(4);
    }

    [Test]
    public async Task TabInTheDeclaration_Fails()
    {
        var exception = ParseFails("---\ndata:\n\ttotal: number\n---\nBody\n");

        await Assert.That(exception.Line).IsEqualTo(3);
        await Assert.That(exception.Message).Contains("Tabs", StringComparison.Ordinal);
    }

    [Test]
    public async Task MisspeltDataKey_SuggestsData()
    {
        var exception = ParseFails("---\ndatta:\n  total: number\n---\nBody\n");

        await Assert.That(exception.Message).Contains("Did you mean 'data'?", StringComparison.Ordinal);
    }

    internal static DataShape Parse(string markdown)
    {
        var shape = MarkdownTemplateParser.Parse(markdown, "t.md").Data;
        Assert.NotNull(shape);
        return shape;
    }

    private static DocumentTemplateException ParseFails(string markdown)
    {
        return Assert.ThrowsExactly<DocumentTemplateException>(() => DocumentTemplate.Parse(markdown));
    }

    private static async Task<DataField> Field(DataShape shape, string name)
    {
        return await Assert.That(shape.Fields).HasSingleItem(field => field.Name == name);
    }

    private static async Task AssertField(DataShape shape, string name, DataFieldKind kind, bool optional, int line)
    {
        var field = await Field(shape, name);
        await Assert.That((field.Kind, field.Optional, field.Line)).IsEqualTo((kind, optional, line));
    }
}
