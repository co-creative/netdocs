using Net.Code.Pdf.Templating.Markdown;

namespace Net.Code.Pdf.UnitTests.CommonMark;

/// <summary>The "Placeholders before Markdown" requirement of specs/markdown-templates/spec.md, at the parser level.</summary>
public sealed class PlaceholderLayerTests
{
    [Test]
    [Arguments("**{{ name }}**", "<p><strong>{{ name }}</strong></p>\n")]
    [Arguments("a**{{ x }}**b", "<p>a<strong>{{ x }}</strong>b</p>\n")]
    [Arguments("*{{ a }}*{{ b }}", "<p><em>{{ a }}</em>{{ b }}</p>\n")]
    [Arguments("{{ a_b }} and {{ c_d }}", "<p>{{ a_b }} and {{ c_d }}</p>\n")]
    [Arguments("{{ total | number:2 }} *and* {{ x | default:\"*\" }}", "<p>{{ total | number:2 }} <em>and</em> {{ x | default:&quot;*&quot; }}</p>\n")]
    [Arguments("`{{ code }}`", "<p><code>{{ code }}</code></p>\n")]
    [Arguments("[Pay]({{ url }})", "<p><a href=\"%7B%7B%20url%20%7D%7D\">Pay</a></p>\n")]
    [Arguments("\\{{ literal \\}}", "<p>\\{{ literal \\}}</p>\n")]
    [Arguments("C:\\out\\\\{{ file }}", "<p>C:\\out\\\\{{ file }}</p>\n")]
    public async Task Placeholder_IsOrdinaryTextForMarkdown(string markdown, string html)
    {
        await Assert.That(Render(markdown)).IsEqualTo(html);
    }

    [Test]
    public async Task Placeholder_InLinkDestination_KeepsItsSource()
    {
        var link = Parse("[Pay]({{ url }})").Descendants().Single(node => node.Kind == MdKind.Link);

        await Assert.That(link.Destination).IsEqualTo("{{ url }}");
    }

    [Test]
    public async Task FilterPipe_DoesNotSplitATableCell()
    {
        var table = Parse("| Item | Total |\n|---|---:|\n| x | {{ amount | currency:EUR }} |\n").FirstChild!;

        await Assert.That(table.Kind).IsEqualTo(MdKind.Table);
        var cells = table.LastChild!.Children.ToList();
        await Assert.That(cells.Count).IsEqualTo(2);
        await Assert.That(cells[1].FirstChild!.Literal).IsEqualTo("{{ amount | currency:EUR }}");
        await Assert.That(cells[1].Alignment).IsEqualTo(MdAlignment.Right);
    }

    [Test]
    public async Task Placeholder_InCodeBlock_KeepsItsSource()
    {
        var code = Parse("```\nName: {{ name }}\n```\n").FirstChild!;

        await Assert.That(code.Literal).IsEqualTo("Name: {{ name }}\n");
    }

    [Test]
    public async Task ReservedCharacters_AreFound()
    {
        await Assert.That(MdPlaceholders.IndexOfReserved("abc\uE123")).IsEqualTo(3);
        await Assert.That(MdPlaceholders.IndexOfReserved("abc {{ x }}")).IsEqualTo(-1);
    }

    private static MdNode Parse(string markdown)
    {
        var placeholders = new MdPlaceholders();
        var document = MdBlockParser.Parse(placeholders.Protect(markdown));
        placeholders.Restore(document);
        return document;
    }

    private static string Render(string markdown) => CommonMarkHtml.Render(Parse(markdown));
}
