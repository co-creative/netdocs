using System.Text.Json;
using Net.Code.Pdf.Templating.Abstractions;
using Net.Code.Pdf.Templating.Rendering.Fonts;
using Net.Code.Pdf.Templating.Services;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Content;

namespace Net.Code.Pdf.UnitTests;

/// <summary>
/// Scenarios of specs/pdf-rendering/spec.md and specs/pdf-writer/spec.md checked on real PDFs: rendered through the
/// layout engine and the library's PDF writer, then read back with PdfPig. Positions come from the extracted letters, so these also check that
/// the layout's font metrics match what the writer draws.
/// </summary>
public sealed class PdfRenderingTests
{
    private const double Cm = 72 / 2.54;
    private const double Tolerance = 0.01;
    private static readonly double Left = 1.8 * Cm;
    private static readonly double Right = (21.0 - 1.8) * Cm;

    public static TheoryData<string> Fonts => new() { "Arial", "Lato" };

    [Fact]
    public void AccentedTextWithDeclaredFont_IsEmbeddedAndExtractsUnchanged()
    {
        const string text = "Factuur € 1.234,50 café garçon";
        using var scope = new TempDirectory();

        var output = Render(scope, Template("Lato", text));

        var bytes = File.ReadAllBytes(output);
        Assert.True(bytes.AsSpan().IndexOf("/FontFile2"u8) >= 0, "The TrueType font is not embedded.");
        using var pdf = PdfDocument.Open(output);
        var lines = Lines(pdf.GetPage(1));
        Assert.Equal(text, string.Concat(lines[0].Select(letter => letter.Value)));
        Assert.All(lines[0], letter => Assert.Contains("Lato", letter.FontName, StringComparison.Ordinal));
    }

    [Fact]
    public void DeclaredFont_WithMoreThan255DistinctCharacters_RendersEveryCharacterInPlace()
    {
        // Simple fonts hold at most 255 codes; a Type 0 font has no such limit, and positions must follow the widths.
        var lato = new TrueTypeFontMetrics(
            File.ReadAllBytes(TemplateRenderingIntegrationTests.ExamplePath("fiscal-certifications", "fonts", "Lato-Regular.ttf")),
            "Lato");
        var characters = Enumerable.Range(0x21, 0x7E - 0x20).Concat(Enumerable.Range(0xA1, 0x17F - 0xA0))
            .Select(code => (char)code)
            .Where(character => character != '­' && !@"*_`#<>[]{}|\~&:""'".Contains(character) && lato.CanRender(character))
            .ToArray();
        Assert.True(characters.Length > 255, $"Only {characters.Length} distinct characters.");
        var words = characters.Chunk(12).Select(chunk => new string(chunk)).ToArray();
        var records = JsonSerializer.Serialize(new[] { new { many = string.Join(' ', words) } });
        using var scope = new TempDirectory();

        var output = Render(scope, Template("Lato", "{{ many }}"), records);
        var first = File.ReadAllBytes(output);
        var second = File.ReadAllBytes(Render(scope, Template("Lato", "{{ many }}"), records));

        Assert.Equal(first, second);
        using var pdf = PdfDocument.Open(output);
        var lines = Lines(pdf.GetPage(1));
        Assert.Equal(new string(characters), string.Concat(lines.SelectMany(line => line).Where(letter => letter.Value != " ").Select(letter => letter.Value)));
        Assert.All(lines.SelectMany(line => line), letter => Assert.Contains("Lato", letter.FontName, StringComparison.Ordinal));
        foreach (var line in lines)
        {
            Assert.Equal(Left, line[0].StartBaseLine.X, Tolerance);
            for (var i = 1; i < line.Count; i++)
            {
                Assert.Equal(line[i - 1].EndBaseLine.X, line[i].StartBaseLine.X, Tolerance);
            }
        }
    }

    [Fact]
    public void DeclaredFont_WithSixHundredDistinctCharacters_EmbedsTheFaceOnceAndExtractsTheText()
    {
        var lato = new TrueTypeFontMetrics(
            File.ReadAllBytes(TemplateRenderingIntegrationTests.ExamplePath("fiscal-certifications", "fonts", "Lato-Regular.ttf")),
            "Lato");
        var characters = Enumerable.Range(0x21, 0xD7FF - 0x20)
            .Where(code => lato.CanRender(code) && !@"*_`#<>[]{}|\~&:""'".Contains((char)code))
            .Where(code => System.Globalization.CharUnicodeInfo.GetUnicodeCategory(code) is not
                (System.Globalization.UnicodeCategory.Control or System.Globalization.UnicodeCategory.Format or
                 System.Globalization.UnicodeCategory.SpaceSeparator or System.Globalization.UnicodeCategory.NonSpacingMark or
                 System.Globalization.UnicodeCategory.EnclosingMark or System.Globalization.UnicodeCategory.LineSeparator or
                 System.Globalization.UnicodeCategory.ParagraphSeparator))
            .Take(600)
            .Select(code => (char)code)
            .ToArray();
        Assert.Equal(600, characters.Length);
        var records = JsonSerializer.Serialize(new[] { new { many = string.Join(' ', characters.Chunk(12).Select(chunk => new string(chunk))) } });
        using var scope = new TempDirectory();

        var output = Render(scope, Template("Lato", "{{ many }}"), records);

        var bytes = File.ReadAllBytes(output);
        Assert.Equal(1, Count(bytes, "/FontFile2"u8));
        Assert.Equal(1, Count(bytes, "/Subtype /Type0"u8));
        using var pdf = PdfDocument.Open(output);
        var letters = pdf.GetPages().SelectMany(BodyLetters).Where(letter => letter.Value != " ");
        Assert.Equal(new string(characters), string.Concat(letters.Select(letter => letter.Value)));
    }

    [Fact]
    public void StandardFont_WritesWinAnsiTextThatExtractsUnchanged()
    {
        const string text = "Café – 12 € “quoted” l'été";
        using var scope = new TempDirectory();

        var output = Render(scope, Template("Arial", text));

        var bytes = File.ReadAllBytes(output);
        Assert.True(bytes.AsSpan().IndexOf("/BaseFont /Helvetica/Encoding /WinAnsiEncoding"u8) >= 0, "Helvetica is not written with WinAnsi.");
        using var pdf = PdfDocument.Open(output);
        var line = Lines(pdf.GetPage(1))[0];
        Assert.Equal(text, string.Concat(line.Select(letter => letter.Value)));
        Assert.All(line, letter => Assert.Equal("Helvetica", letter.FontName));
        Assert.Equal(Left, line[0].StartBaseLine.X, Tolerance);
        for (var i = 1; i < line.Count; i++)
        {
            Assert.Equal(line[i - 1].EndBaseLine.X, line[i].StartBaseLine.X, Tolerance);
        }
    }

    [Theory]
    [MemberData(nameof(Fonts))]
    public void LongParagraph_WrapsWithinTheMargins_WithoutLosingWords(string font)
    {
        var words = Enumerable.Range(1, 250).Select(i => $"word{i}").ToArray();
        using var scope = new TempDirectory();

        var output = Render(scope, Template(font, string.Join(' ', words)));

        using var pdf = PdfDocument.Open(output);
        var body = BodyLetters(pdf.GetPage(1));
        Assert.True(Lines(pdf.GetPage(1)).Count > 3);
        Assert.All(body, letter =>
        {
            Assert.True(letter.StartBaseLine.X >= Left - Tolerance);
            Assert.True(letter.EndBaseLine.X <= Right + Tolerance);
        });
        Assert.Equal(string.Concat(words), string.Concat(body.Where(letter => letter.Value != " ").Select(letter => letter.Value)));
    }

    [Theory]
    [MemberData(nameof(Fonts))]
    public void JustifiedParagraph_EndsLinesAtTheRightMargin_AndLeavesTheLastLineUnstretched(string font)
    {
        using var scope = new TempDirectory();
        var text = string.Join(' ', Enumerable.Repeat("Justified text fills the line from margin to margin.", 7));

        var output = Render(scope, Template(font, text, "alignment=justify"));

        using var pdf = PdfDocument.Open(output);
        var lines = Lines(pdf.GetPage(1)).ToArray();
        Assert.True(lines.Length >= 3);
        foreach (var line in lines[..^1])
        {
            Assert.Equal(Left, line[0].StartBaseLine.X, Tolerance);
            Assert.Equal(Right, line[^1].EndBaseLine.X, Tolerance);
        }

        var last = lines[^1];
        Assert.Equal(Left, last[0].StartBaseLine.X, Tolerance);
        for (var i = 1; i < last.Count; i++)
        {
            Assert.Equal(last[i - 1].EndBaseLine.X, last[i].StartBaseLine.X, Tolerance);
        }
    }

    [Fact]
    public void Paragraphs_ContinueOnTheNextPage_InOrder()
    {
        using var scope = new TempDirectory();
        var paragraphs = string.Join("\n\n", Enumerable.Range(1, 120).Select(i => $"Paragraph number {i}."));

        var output = Render(scope, Template("Arial", paragraphs));

        using var pdf = PdfDocument.Open(output);
        Assert.Equal(3, pdf.NumberOfPages);
        var text = string.Concat(pdf.GetPages().Select(page => page.Text));
        var positions = Enumerable.Range(1, 120).Select(i => text.IndexOf($"Paragraph number {i}.", StringComparison.Ordinal)).ToArray();
        Assert.All(positions, position => Assert.True(position >= 0));
        Assert.Equal(positions.Order(), positions);
    }

    [Fact]
    public void TableAcrossPages_RepeatsTheHeaderRowOnEveryPage()
    {
        using var scope = new TempDirectory();
        var rows = string.Join(",", Enumerable.Range(1, 120).Select(i => $$"""{ "name": "Item {{i}}", "amount": "{{i}},00" }"""));

        var output = Render(scope, TableTemplate("Arial"), $$"""[{ "items": [{{rows}}] }]""");

        using var pdf = PdfDocument.Open(output);
        Assert.Equal(3, pdf.NumberOfPages);
        foreach (var page in pdf.GetPages())
        {
            var topLine = Lines(page)[0];
            Assert.Equal("Description", string.Concat(topLine.Where(letter => letter.StartBaseLine.X < Left + (8 * Cm)).Select(letter => letter.Value)));
            Assert.Equal("Amount", string.Concat(topLine.Where(letter => letter.StartBaseLine.X > Left + (8 * Cm)).Select(letter => letter.Value)));
        }
    }

    [Theory]
    [MemberData(nameof(Fonts))]
    public void RightAlignedColumn_PutsEveryValueAtTheRightPaddingEdge(string font)
    {
        using var scope = new TempDirectory();
        var output = Render(
            scope,
            TableTemplate(font),
            """[{ "items": [{ "name": "A", "amount": "1,00" }, { "name": "B", "amount": "1.234,50" }, { "name": "C", "amount": "7" }] }]""");

        using var pdf = PdfDocument.Open(output);
        var paddingEdge = Left + (8 * Cm) + (4 * Cm) - (0.12 * Cm);
        var amountLines = Lines(pdf.GetPage(1))
            .Select(line => line.Where(letter => letter.StartBaseLine.X > Left + (8 * Cm)).ToArray())
            .Where(letters => letters.Length != 0)
            .ToArray();

        Assert.Equal(["Amount", "1,00", "1.234,50", "7"], amountLines.Select(letters => string.Concat(letters.Select(letter => letter.Value))));
        Assert.All(amountLines, letters => Assert.Equal(paddingEdge, letters[^1].EndBaseLine.X, Tolerance));
    }

    [Fact]
    public void ThreePageDocument_ShowsPageXOfYOnEveryPage()
    {
        using var scope = new TempDirectory();
        var output = Render(scope, Template("Arial", "one\n\n:::pageBreak\n:::\n\ntwo\n\n:::pageBreak\n:::\n\nthree"));

        using var pdf = PdfDocument.Open(output);
        Assert.Equal(3, pdf.NumberOfPages);
        for (var number = 1; number <= 3; number++)
        {
            Assert.Contains($"{number} / 3", pdf.GetPage(number).Text);
        }
    }

    [Fact]
    public void Render_WithCreationDate_WritesThatDate()
    {
        var renderer = new Net.Code.Pdf.Templating.Rendering.DocumentTemplateRenderer(
            new Net.Code.Pdf.Templating.IO.TemplateFileSystem(),
            new PdfRenderSettings(new DateTimeOffset(2026, 3, 31, 12, 0, 0, TimeSpan.FromHours(2))));
        using var stream = new MemoryStream();

        renderer.Render(new Net.Code.Pdf.Templating.Models.DocumentTemplateSpec
        {
            Blocks = [new() { Type = "Paragraph", Text = "dated" }]
        }, stream);

        using var pdf = PdfDocument.Open(stream.ToArray());
        Assert.Equal("D:20260331100000Z", pdf.Information.CreationDate);
    }

    private static string Template(string font, string body, string? paragraphAttributes = null)
    {
        var fonts = font == "Lato"
            ? "fonts:\n  Lato:\n    regular: Lato-Regular.ttf\n    bold: Lato-Bold.ttf\n"
            : string.Empty;
        var content = paragraphAttributes is null ? body : $":::paragraph {paragraphAttributes}\n{body}\n:::";
        return $"---\ndocumentTitle: \"Test\"\n{fonts}theme:\n  fontName: \"{font}\"\n---\n\n{content}\n";
    }

    private static string TableTemplate(string font)
    {
        return Template(font, """
            :::table rowsFrom=items
            columns:
              - header: "Description"
                widthCm: 8
              - header: "Amount"
                align: right
                widthCm: 4
            cells:
              - "{{ name }}"
              - "{{ amount }}"
            :::
            """);
    }

    private static string Render(TempDirectory scope, string template, string records = "[{}]")
    {
        foreach (var file in new[] { "Lato-Regular.ttf", "Lato-Bold.ttf" })
        {
            File.Copy(TemplateRenderingIntegrationTests.ExamplePath("fiscal-certifications", "fonts", file), Path.Combine(scope.Path, file), overwrite: true);
        }

        var templatePath = Path.Combine(scope.Path, "template.md");
        File.WriteAllText(templatePath, template);
        var output = Path.Combine(scope.Path, "output.pdf");

        using var data = JsonDocument.Parse(records);
        new TemplateRenderService().Render(new RenderOptions(template, templatePath, data.RootElement.Clone(), output, Force: true));
        return output;
    }

    private static int Count(byte[] bytes, ReadOnlySpan<byte> value)
    {
        var count = 0;
        var span = bytes.AsSpan();
        for (var index = span.IndexOf(value); index >= 0; index = span.IndexOf(value))
        {
            count++;
            span = span[(index + value.Length)..];
        }

        return count;
    }

    // Letters of the body (footer band excluded), in reading order.
    private static Letter[] BodyLetters(Page page)
    {
        return Lines(page).SelectMany(line => line).ToArray();
    }

    // Body lines (footer excluded), top to bottom, each left to right.
    private static List<List<Letter>> Lines(Page page)
    {
        return page.Letters
            .Where(letter => letter.StartBaseLine.Y > 2 * Cm)
            .GroupBy(letter => Math.Round(letter.StartBaseLine.Y, 2))
            .OrderByDescending(group => group.Key)
            .Select(group => group.OrderBy(letter => letter.StartBaseLine.X).ToList())
            .ToList();
    }
}
