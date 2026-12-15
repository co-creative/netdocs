using Net.Code.Pdf.Templating.Markdown;

namespace Net.Code.Pdf.UnitTests.CommonMark;

/// <summary>The "Placeholders before Markdown" requirement of specs/markdown-templates/spec.md, at the parser level.</summary>
public sealed class PlaceholderLayerTests
{
    [Theory]
    [InlineData("**{{ name }}**", "<p><strong>{{ name }}</strong></p>\n")]
    [InlineData("a**{{ x }}**b", "<p>a<strong>{{ x }}</strong>b</p>\n")]
    [InlineData("*{{ a }}*{{ b }}", "<p><em>{{ a }}</em>{{ b }}</p>\n")]
    [InlineData("{{ a_b }} and {{ c_d }}", "<p>{{ a_b }} and {{ c_d }}</p>\n")]
    [InlineData("{{ total | number:2 }} *and* {{ x | default:\"*\" }}", "<p>{{ total | number:2 }} <em>and</em> {{ x | default:&quot;*&quot; }}</p>\n")]
    [InlineData("`{{ code }}`", "<p><code>{{ code }}</code></p>\n")]
    [InlineData("[Pay]({{ url }})", "<p><a href=\"%7B%7B%20url%20%7D%7D\">Pay</a></p>\n")]
    [InlineData("\\{{ literal \\}}", "<p>\\{{ literal \\}}</p>\n")]
    [InlineData("C:\\out\\\\{{ file }}", "<p>C:\\out\\\\{{ file }}</p>\n")]
    public void Placeholder_IsOrdinaryTextForMarkdown(string markdown, string html)
    {
        Assert.Equal(html, Render(markdown));
    }

    [Fact]
    public void Placeholder_InLinkDestination_KeepsItsSource()
    {
        var link = Parse("[Pay]({{ url }})").Descendants().Single(node => node.Kind == MdKind.Link);

        Assert.Equal("{{ url }}", link.Destination);
    }

    [Fact]
    public void FilterPipe_DoesNotSplitATableCell()
    {
        var table = Parse("| Item | Total |\n|---|---:|\n| x | {{ amount | currency:EUR }} |\n").FirstChild!;

        Assert.Equal(MdKind.Table, table.Kind);
        var cells = table.LastChild!.Children.ToList();
        Assert.Equal(2, cells.Count);
        Assert.Equal("{{ amount | currency:EUR }}", cells[1].FirstChild!.Literal);
        Assert.Equal(MdAlignment.Right, cells[1].Alignment);
    }

    [Fact]
    public void Placeholder_InCodeBlock_KeepsItsSource()
    {
        var code = Parse("```\nName: {{ name }}\n```\n").FirstChild!;

        Assert.Equal("Name: {{ name }}\n", code.Literal);
    }

    [Fact]
    public void ReservedCharacters_AreFound()
    {
        Assert.Equal(3, MdPlaceholders.IndexOfReserved("abc\uE123"));
        Assert.Equal(-1, MdPlaceholders.IndexOfReserved("abc {{ x }}"));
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
