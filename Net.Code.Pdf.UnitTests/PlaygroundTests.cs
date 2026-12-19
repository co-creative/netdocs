using System.Text.Json;
using Net.Code.Pdf.Playground;
using Net.Code.Pdf.Templating.Abstractions;

namespace Net.Code.Pdf.UnitTests;

/// <summary>
/// The browser playground's logic, run on the desktop: every sample renders, bad input gives a message instead of an
/// exception, share links round-trip and assets resolve by file name.
/// </summary>
public sealed class PlaygroundTests
{
    public static TheoryData<string, PdfConformance> SamplesAndConformance()
    {
        var data = new TheoryData<string, PdfConformance>();
        foreach (var sample in Samples.All)
        {
            data.Add(sample.Name, PdfConformance.None);
        }

        // PDF/A needs embedded fonts: the samples that declare Lato (and JetBrains Mono for code).
        foreach (var name in new[] { "invoice", "typography", "letterhead", "markdown", "helix", "aurora", "maison" })
        {
            data.Add(name, PdfConformance.PdfA2B);
            data.Add(name, PdfConformance.PdfA3B);
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(SamplesAndConformance))]
    public void Render_EverySampleAndRecord_Succeeds(string name, PdfConformance conformance)
    {
        var sample = Samples.Find(name)!;
        var records = JsonDocument.Parse(sample.Data).RootElement.GetArrayLength();

        for (var record = 0; record < records; record++)
        {
            var result = PlaygroundRenderer.Render(sample.Template, sample.Data, record, conformance);

            Assert.True(result.Succeeded, result.Error);
            Assert.Equal(records, result.RecordCount);
            Assert.StartsWith("%PDF-", System.Text.Encoding.ASCII.GetString(result.Pdf!, 0, 5), StringComparison.Ordinal);
        }
    }

    [Fact]
    public void Samples_IncludeTheQuoteInvoiceAndTypography_WithTheirAssets()
    {
        Assert.Equal(["quote", "invoice", "typography", "letterhead", "markdown", "helix", "aurora", "maison", "vandam"], Samples.All.Select(sample => sample.Name));
        Assert.Contains("Lato-Regular.ttf", Samples.Assets.Keys);
        Assert.Contains("JetBrainsMono-Regular.ttf", Samples.Assets.Keys);
        Assert.Contains("mark.svg", Samples.Assets.Keys);
        Assert.Contains("logo.png", Samples.Assets.Keys);
        Assert.All(Samples.All, sample => Assert.DoesNotContain('\r', sample.Template + sample.Data));
    }

    [Fact]
    public void Render_StandardFontAsPdfA_ExplainsThatFontsMustBeEmbedded()
    {
        var quote = Samples.Find("quote")!;

        var result = PlaygroundRenderer.Render(quote.Template, quote.Data, 0, PdfConformance.PdfA3B);

        Assert.False(result.Succeeded);
        Assert.Contains("embedded", result.Error, StringComparison.Ordinal);
    }

    [Fact]
    public void Render_ObjectData_IsOneRecord()
    {
        var result = PlaygroundRenderer.Render("# Hello {{ name }}", """{ "name": "World" }""", 0, PdfConformance.None);

        Assert.True(result.Succeeded, result.Error);
        Assert.Equal(1, result.RecordCount);
    }

    [Theory]
    [InlineData("[{ \"name\": ")]
    [InlineData("42")]
    [InlineData("[]")]
    [InlineData("[1, 2]")]
    public void Render_InvalidData_GivesADataMessage(string data)
    {
        var result = PlaygroundRenderer.Render("# Hello", data, 0, PdfConformance.None);

        Assert.False(result.Succeeded);
        Assert.StartsWith("Data:", result.Error, StringComparison.Ordinal);
    }

    [Fact]
    public void Render_TemplateError_GivesTheLibraryMessageWithTheLine()
    {
        var result = PlaygroundRenderer.Render("# Hello\n\n{{ missing }}", "[{}]", 0, PdfConformance.None);

        Assert.False(result.Succeeded);
        Assert.Contains("line 3", result.Error, StringComparison.Ordinal);
        Assert.Contains("missing", result.Error, StringComparison.Ordinal);
    }

    [Fact]
    public void Render_RecordIndexOutOfRange_IsClamped()
    {
        var result = PlaygroundRenderer.Render("# {{ n }}", """[{ "n": 1 }, { "n": 2 }]""", 9, PdfConformance.None);

        Assert.True(result.Succeeded, result.Error);
        Assert.Equal(2, result.RecordCount);
    }

    [Fact]
    public void Link_Text_RoundTrips()
    {
        const string text = "# Offerte {{ number }}\n\nÉén regel, 🙂 en \"quotes\" & ampersands?=";

        var encoded = PlaygroundLink.Encode(text);

        Assert.DoesNotContain('+', encoded);
        Assert.DoesNotContain('/', encoded);
        Assert.DoesNotContain('=', encoded);
        Assert.True(PlaygroundLink.TryDecode(encoded, out var decoded));
        Assert.Equal(text, decoded);
    }

    [Fact]
    public void Link_CustomState_RoundTripsThroughTheQuery()
    {
        var link = new PlaygroundLink(Template: "# {{ a }}", Data: """[{ "a": 1 }, { "a": 2 }]""", Record: 2, Conformance: PdfConformance.PdfA3B);

        var parsed = PlaygroundLink.Parse(link.ToQuery());

        Assert.Equal(link, parsed);
    }

    [Fact]
    public void Link_Sample_IsNamedNotEncoded()
    {
        var query = new PlaygroundLink(Sample: "invoice", Conformance: PdfConformance.PdfA2B).ToQuery();

        Assert.Equal("?sample=invoice&conformance=pdfa-2b", query);
        Assert.Equal("invoice", PlaygroundLink.Parse(query).Sample);
    }

    [Theory]
    [InlineData("?sample=nope")]
    [InlineData("?template=%%%not-base64")]
    [InlineData("?record=0&conformance=pdfa-9z")]
    [InlineData("")]
    [InlineData(null)]
    public void Link_UnknownOrBadParameters_AreIgnored(string? query)
    {
        Assert.Equal(new PlaygroundLink(), PlaygroundLink.Parse(query));
    }

    [Theory]
    [InlineData("../fonts/Lato-Regular.ttf", true)]
    [InlineData("..\\..\\fonts\\Lato-Bold.ttf", true)]
    [InlineData("logo.png", true)]
    [InlineData("assets/unknown.png", false)]
    public void Assets_ResolveByFileName(string path, bool found)
    {
        var provider = new FileNameAssetProvider(Samples.Assets);

        Assert.Equal(found, provider.TryOpen(path, out var stream));
        stream?.Dispose();
    }
}
