using System.Text.Json;
using Net.Code.Pdf.Templating;
using Net.Code.Pdf.Templating.Abstractions;
using Net.Code.Pdf.Templating.Assets;
using Net.Code.Pdf.Templating.Rendering.Reporting;
using UglyToad.PdfPig;

namespace Net.Code.Pdf.UnitTests;

/// <summary>
/// The layout report (openspec layout-report): template lines and data paths kept through binding and layout, the
/// layout events, the JSON form, and the report of every example against its PDF.
/// </summary>
public sealed class LayoutReportTests
{
    private const double Cm = 72d / 2.54d;

    // --- Source: template lines ---------------------------------------------------------------------------------

    [Fact]
    public async Task Report_GivesEveryBlockKindItsTemplateLine()
    {
        var png = "data:image/png;base64," + Convert.ToBase64String(TestPng.Build(4, 4, 8, 0, (x, y) => x * 60));
        var template = DocumentTemplate.Parse(
            """
            # Title

            Plain paragraph.

            - first item
            - second item

            > quoted

            ```
            code line
            ```

            | A | B |
            |---|---|
            | 1 | 2 |

            ![logo]({{ logo }})

            ---

            :::if condition="show"
            Shown paragraph.
            :::
            """);

        var report = await template.LayoutAsync(new { logo = png, show = true }, cancellationToken: TestContext.Current.CancellationToken);

        var blocks = report.Pages.Single().Blocks.Where(block => block.Kind != LayoutBlockKind.Footer).ToArray();
        Assert.Equal(
            [
                (LayoutBlockKind.Heading, 1), (LayoutBlockKind.Paragraph, 3), (LayoutBlockKind.ListItem, 5),
                (LayoutBlockKind.ListItem, 6), (LayoutBlockKind.Quote, 8), (LayoutBlockKind.Code, 10),
                (LayoutBlockKind.Table, 14), (LayoutBlockKind.TableRow, 14), (LayoutBlockKind.TableRow, 14),
                (LayoutBlockKind.Image, 18), (LayoutBlockKind.Divider, 20), (LayoutBlockKind.Paragraph, 23)
            ],
            blocks.Select(block => (block.Kind, block.Line ?? 0)));
        Assert.Equal("logo", Assert.Single(blocks.Single(block => block.Kind == LayoutBlockKind.Image).DataPaths));
        Assert.Equal("\u2022 first item", blocks[2].Text);
        Assert.Null(blocks[7].Row);
        Assert.Equal(0, blocks[8].Row);
    }

    [Fact]
    public async Task Report_FixedHeading_HasItsLineAndNoDataPath()
    {
        var template = DocumentTemplate.Parse("Intro {{ name }}.\n\n# Invoice\n");

        var report = await template.LayoutAsync(new { name = "x" }, cancellationToken: TestContext.Current.CancellationToken);

        var heading = report.Pages[0].Blocks.Single(block => block.Kind == LayoutBlockKind.Heading);
        Assert.Equal(3, heading.Line);
        Assert.Equal("Invoice", heading.Text);
        Assert.Empty(heading.DataPaths);
        Assert.All(heading.Runs, run => Assert.Empty(run.Segments));
    }

    [Fact]
    public async Task Report_LinesCountFromTheTopOfTheFile_WithFrontMatter()
    {
        var template = DocumentTemplate.Parse("---\ntheme:\n  fontSize: 10\n---\n# Heading\n");

        var report = await template.LayoutAsync(new { }, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(5, report.Pages[0].Blocks.Single(block => block.Kind == LayoutBlockKind.Heading).Line);
    }

    // --- Source: segments ---------------------------------------------------------------------------------------

    [Fact]
    public async Task Report_PlaceholderInASentence_IsOneRunWithOneSegment()
    {
        var template = DocumentTemplate.Parse(
            """
            # Letter

            Dear {{ customer.name }},
            """);

        var report = await template.LayoutAsync(new { customer = new { name = "Alice" } }, cancellationToken: TestContext.Current.CancellationToken);

        var paragraph = report.Pages[0].Blocks.Single(block => block.Kind == LayoutBlockKind.Paragraph);
        Assert.Equal(3, paragraph.Line);
        var run = Assert.Single(paragraph.Runs);
        Assert.Equal("Dear Alice,", run.Text);
        Assert.Equal(new SourceSegment(5, 5, "customer.name"), Assert.Single(run.Segments));
        Assert.Equal(["customer.name"], paragraph.DataPaths);
    }

    [Fact]
    public async Task Report_TableRowsFromData_GiveIndexedDataPathsAndTheDirectiveLine()
    {
        var template = DocumentTemplate.Parse(
            """
            # Lines

            :::table rowsFrom=lines
            | Description | Qty |
            |---|--:|
            | {{description}} | {{ qty }} |
            :::
            """);
        var record = new
        {
            lines = new[] { new { description = "One", qty = 1 }, new { description = "Two", qty = 2 }, new { description = "Three", qty = 3 } }
        };

        var report = await template.LayoutAsync(record, cancellationToken: TestContext.Current.CancellationToken);

        var third = report.Pages[0].Blocks.Single(block => block is { Kind: LayoutBlockKind.TableRow, Row: 2 });
        Assert.Equal(3, third.Line);
        var description = third.Runs.Single(run => run.Text == "Three");
        Assert.Equal(new SourceSegment(0, 5, "lines[2].description"), Assert.Single(description.Segments));
        Assert.Equal(["lines[2].description", "lines[2].qty"], third.DataPaths);
    }

    [Fact]
    public async Task Report_DataPaths_UseTheRecordsNames_AndRecordPrefixReadsTheRecord()
    {
        var template = DocumentTemplate.Parse(
            """
            :::table rowsFrom=Items
            | A | B |
            |---|---|
            | {{ NAME }} | {{ record.title }} |
            :::
            """);
        using var data = JsonDocument.Parse("""{ "Title": "T", "items": [ { "Name": "n" } ] }""");

        var report = await template.LayoutAsync(data.RootElement, cancellationToken: TestContext.Current.CancellationToken);

        var row = report.Pages[0].Blocks.Single(block => block is { Kind: LayoutBlockKind.TableRow, Row: 0 });
        Assert.Equal(["items[0].Name", "Title"], row.DataPaths);
    }

    [Fact]
    public async Task Report_MarkdownAroundAndBeforeAValue_KeepsTheValuesRange()
    {
        var template = DocumentTemplate.Parse(
            """
            &amp; \*{{ name }} and *dear* **{{ name }}** {{ odd }}
            """);

        var report = await template.LayoutAsync(new { name = "Alice", odd = "a*b_c" }, cancellationToken: TestContext.Current.CancellationToken);

        var runs = report.Pages[0].Blocks.Single(block => block.Kind == LayoutBlockKind.Paragraph).Runs;
        Assert.Equal("& *Alice and ", runs[0].Text);
        Assert.Equal(new SourceSegment(3, 5, "name"), Assert.Single(runs[0].Segments));
        Assert.Equal("dear", runs[1].Text);
        Assert.Empty(runs[1].Segments);
        var bold = runs.Single(run => run.Bold);
        Assert.Equal("Alice", bold.Text);
        Assert.Equal(new SourceSegment(0, 5, "name"), Assert.Single(bold.Segments));
        var last = runs[^1];
        Assert.EndsWith("a*b_c", last.Text);
        Assert.Equal(new SourceSegment(last.Text.Length - 5, 5, "odd"), Assert.Single(last.Segments));
    }

    [Fact]
    public async Task Report_LineBreaksAndTabsInsideAValue_SplitTheSegmentOverTheLines()
    {
        var template = DocumentTemplate.Parse("Address: {{ address }} end\n");

        var report = await template.LayoutAsync(new { address = "Street 1\r\nCity\tX" }, cancellationToken: TestContext.Current.CancellationToken);

        var runs = report.Pages[0].Blocks.Single(block => block.Kind == LayoutBlockKind.Paragraph).Runs;
        Assert.Equal(["Address: Street 1", "City X end"], runs.Select(run => run.Text));
        Assert.Equal(new SourceSegment(9, 8, "address"), Assert.Single(runs[0].Segments));
        Assert.Equal(new SourceSegment(0, 6, "address"), Assert.Single(runs[1].Segments));
    }

    [Fact]
    public async Task Report_ValueBrokenOverLines_GivesEachLineItsPart()
    {
        var template = DocumentTemplate.Parse(
            """
            :::paragraph left=2 top=2 width=3
            Name: {{ name }}
            :::
            """);

        var report = await template.LayoutAsync(new { name = "Alexandra Bartholomew-Christiansen" }, cancellationToken: TestContext.Current.CancellationToken);

        var runs = report.Pages[0].Blocks.Single(block => block.Kind == LayoutBlockKind.Paragraph).Runs;
        Assert.True(runs.Count > 1);
        Assert.DoesNotContain(runs[0].Segments, segment => segment.Offset < "Name: ".Length);
        var bound = string.Concat(runs.SelectMany(run => run.Segments.Select(segment => run.Text.Substring(segment.Offset, segment.Length))));
        Assert.Equal("Alexandra Bartholomew-Christiansen".Replace(" ", string.Empty, StringComparison.Ordinal), bound.Replace(" ", string.Empty, StringComparison.Ordinal));
    }

    [Fact]
    public async Task Report_SoftHyphenInAValue_KeepsTheSegmentOnTheVisibleText()
    {
        var template = DocumentTemplate.Parse(
            """
            :::paragraph left=2 top=2 width=2.2
            {{ word }}
            :::
            """);

        var report = await template.LayoutAsync(new { word = "Donau\u00addampf\u00adschiff\u00adfahrt" }, cancellationToken: TestContext.Current.CancellationToken);

        var runs = report.Pages[0].Blocks.Single(block => block.Kind == LayoutBlockKind.Paragraph).Runs;
        Assert.True(runs.Count > 1);
        Assert.All(runs, run =>
        {
            var segment = Assert.Single(run.Segments);
            Assert.Equal("word", segment.DataPath);
            Assert.Equal(0, segment.Offset);

            // The hyphen added at a line break is not from the data.
            Assert.Equal(run.Text.EndsWith('-') ? run.Text.Length - 1 : run.Text.Length, segment.Length);
        });
    }

    [Fact]
    public async Task Report_JustifiedLines_GiveEveryWordRunItsSegment()
    {
        var template = DocumentTemplate.Parse(
            """
            :::paragraph left=2 top=2 width=4 alignment=justify
            {{ text }}
            :::
            """);

        var report = await template.LayoutAsync(new { text = "one two three four five six seven eight nine ten" }, cancellationToken: TestContext.Current.CancellationToken);

        var block = report.Pages[0].Blocks.Single(block => block.Kind == LayoutBlockKind.Paragraph);
        Assert.All(block.Runs, run => Assert.Equal(new SourceSegment(0, run.Text.Length, "text"), Assert.Single(run.Segments)));
        Assert.Equal("one two three four five six seven eight nine ten", block.Text.Replace("\n", " ", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Report_CodeBlockWithAPlaceholder_KeepsItsSegment()
    {
        var template = DocumentTemplate.Parse("```\nid = {{ id }}\n\tnext\n```\n");

        var report = await template.LayoutAsync(new { id = "A-1" }, cancellationToken: TestContext.Current.CancellationToken);

        var code = report.Pages[0].Blocks.Single(block => block.Kind == LayoutBlockKind.Code);
        Assert.Equal(1, code.Line);
        Assert.Equal("id = A-1", code.Runs[0].Text);
        Assert.Equal(new SourceSegment(5, 3, "id"), Assert.Single(code.Runs[0].Segments));
        Assert.Equal("    next", code.Runs[1].Text);
        Assert.Empty(code.Runs[1].Segments);
    }

    // --- Events --------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Events_LongNameInANarrowColumn_IsAnOverflowWithTheColumnsBox()
    {
        var template = DocumentTemplate.Parse(
            """
            # Customers

            :::table rowsFrom=rows widths="2.1 *"
            | Name | Note |
            |---|---|
            | {{ record.customer.name }} | {{ note }} |
            :::
            """);
        var record = new { customer = new { name = "Supercalifragilisticexpialidocious" }, rows = new[] { new { note = "n" } } };

        var report = await template.LayoutAsync(record, cancellationToken: TestContext.Current.CancellationToken);

        var overflow = Assert.Single(report.Events, e => e.Type == LayoutEventType.Overflow);
        Assert.Equal(1, overflow.Page);
        Assert.Equal(3, overflow.Line);
        Assert.Equal("customer.name", overflow.DataPath);
        Assert.Equal(2.1 * Cm, overflow.Box!.Width, 3);
    }

    [Fact]
    public async Task Events_LongWordInAFrame_AndTextTallerThanItsFrame_AreOverflows()
    {
        var template = DocumentTemplate.Parse(
            """
            :::paragraph left=2 top=2 width=1.5 height=0.5
            Short words and {{ word }} here.
            :::
            """);

        var report = await template.LayoutAsync(new { word = "Unbreakablewordthatisverylong" }, cancellationToken: TestContext.Current.CancellationToken);

        var overflows = report.Events.Where(e => e.Type == LayoutEventType.Overflow).ToArray();
        Assert.Contains(overflows, e => e.DataPath == "word" && e.Message.Contains("broken", StringComparison.Ordinal));
        Assert.Contains(overflows, e => e.Message.Contains("taller", StringComparison.Ordinal) && e.Box!.Height == 0.5 * Cm);
    }

    [Fact]
    public async Task Events_PositionedImagePastThePageEdge_IsAnOverflow()
    {
        var png = "data:image/png;base64," + Convert.ToBase64String(TestPng.Build(4, 4, 8, 0, (x, y) => x * 60));
        var template = DocumentTemplate.Parse(
            """
            :::image path="{{ logo }}" left=19 top=2 width=4
            :::
            """);

        var report = await template.LayoutAsync(new { logo = png }, cancellationToken: TestContext.Current.CancellationToken);

        var overflow = Assert.Single(report.Events, e => e.Type == LayoutEventType.Overflow);
        Assert.Equal("logo", overflow.DataPath);
        Assert.Equal(1, overflow.Line);
    }

    [Fact]
    public async Task Events_ExplicitPageBreak_HasItsCauseAndLine()
    {
        var template = DocumentTemplate.Parse("First\n\n:::pageBreak\n:::\n\nSecond\n");

        var report = await template.LayoutAsync(new { }, cancellationToken: TestContext.Current.CancellationToken);

        var pageBreak = Assert.Single(report.Events);
        Assert.Equal(LayoutEventType.PageBreak, pageBreak.Type);
        Assert.Equal(PageBreakCause.Explicit, pageBreak.Cause);
        Assert.Equal(2, pageBreak.Page);
        Assert.Equal(3, pageBreak.Line);
        Assert.Equal(2, report.Pages.Count);
    }

    [Fact]
    public async Task Events_ContentThatDoesntFit_BreaksThePage()
    {
        var template = DocumentTemplate.Parse(string.Join("\n\n", Enumerable.Range(1, 80).Select(i => $"Paragraph {i}.")));

        var report = await template.LayoutAsync(new { }, cancellationToken: TestContext.Current.CancellationToken);

        var breaks = report.Events.Where(e => e.Type == LayoutEventType.PageBreak).ToArray();
        Assert.Equal(report.Pages.Count - 1, breaks.Length);
        Assert.All(breaks, e => Assert.Equal(PageBreakCause.Content, e.Cause));
    }

    [Fact]
    public async Task Events_HeadingKeptWithTheNextBlock_IsAPageBreakWithThatCause()
    {
        var (top, lineHeight, bottom) = await MeasurePageAsync();
        _ = lineHeight;

        // Room for the heading alone (about 21 pt at 18 pt Helvetica), not for its space after (7 pt) plus a paragraph
        // line (12 pt); the bottom is known to half a line.
        var spacer = (bottom - top - 30) / Cm;
        var template = DocumentTemplate.Parse(
            $"""
            :::spacer spacingCm={spacer.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture)}
            :::

            # Heading

            A paragraph.
            """);

        var report = await template.LayoutAsync(new { }, cancellationToken: TestContext.Current.CancellationToken);

        var pageBreak = Assert.Single(report.Events);
        Assert.Equal(PageBreakCause.KeepWithNext, pageBreak.Cause);
        Assert.Equal(4, pageBreak.Line);
    }

    [Fact]
    public async Task Events_TableOverTwoPages_RepeatsItsHeader()
    {
        var template = DocumentTemplate.Parse(
            """
            :::table rowsFrom=rows
            | N |
            |---|
            | {{ n }} |
            :::
            """);

        var report = await template.LayoutAsync(
            new { rows = Enumerable.Range(1, 80).Select(n => new { n }).ToArray() },
            cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(2, report.Pages.Count);
        var repeated = Assert.Single(report.Events, e => e.Type == LayoutEventType.HeaderRepeated);
        Assert.Equal(2, repeated.Page);
        Assert.Equal(1, repeated.Line);
        var page2 = report.Pages[1].Blocks;
        Assert.Equal(LayoutBlockKind.Table, page2[0].Kind);
        Assert.Equal(LayoutBlockKind.TableRow, page2[1].Kind);
        Assert.Null(page2[1].Row);
        Assert.Equal("N", page2[1].Text);
    }

    [Fact]
    public async Task Events_FirstLineAloneAtTheBottom_IsAnOrphan()
    {
        var report = await LayoutParagraphAfterSpacerAsync(linesThatFit: 1);

        var orphan = Assert.Single(report.Events, e => e.Type == LayoutEventType.Orphan);
        Assert.Equal(1, orphan.Page);
        Assert.Equal(4, orphan.Line);
        Assert.Equal("text", orphan.DataPath);
        Assert.DoesNotContain(report.Events, e => e.Type == LayoutEventType.Widow);
    }

    [Fact]
    public async Task Events_Orphan_TakesTheDataPathOfTheFirstLine()
    {
        // The first line is fixed text, the placeholder's words start on the second line.
        var report = await LayoutParagraphAfterSpacerAsync(linesThatFit: 1, fixedWords: 22, words: 30);

        var orphan = Assert.Single(report.Events, e => e.Type == LayoutEventType.Orphan);
        Assert.Null(orphan.DataPath);
    }

    [Fact]
    public async Task Report_TableWithoutHeaderOverNoRows_HasNoBlock()
    {
        var template = DocumentTemplate.Parse(
            """
            :::table rowsFrom=rows header=false
            |  |
            |--|
            | {{ n }} |
            :::
            """);

        var report = await template.LayoutAsync(new { rows = Array.Empty<object>() }, cancellationToken: TestContext.Current.CancellationToken);

        Assert.DoesNotContain(report.Pages[0].Blocks, block => block.Kind is LayoutBlockKind.Table or LayoutBlockKind.TableRow);
    }

    [Fact]
    public async Task Events_LastLineAloneAtTheTop_IsAWidow()
    {
        var report = await LayoutParagraphAfterSpacerAsync(linesThatFit: 2);

        var widow = Assert.Single(report.Events, e => e.Type == LayoutEventType.Widow);
        Assert.Equal(2, widow.Page);
        Assert.Equal(4, widow.Line);
        Assert.DoesNotContain(report.Events, e => e.Type == LayoutEventType.Orphan);
    }

    // A three-line paragraph after a spacer that leaves room for linesThatFit of its lines on the first page.
    private static async Task<LayoutReport> LayoutParagraphAfterSpacerAsync(int linesThatFit, int fixedWords = 0, int words = 60)
    {
        var (top, lineHeight, bottom) = await MeasurePageAsync();
        var lines = (int)Math.Floor((bottom - top) / lineHeight);
        var spacer = (lines - linesThatFit) * lineHeight / Cm;
        var template = DocumentTemplate.Parse(
            $"""
            :::spacer spacingCm={spacer.ToString("0.#####", System.Globalization.CultureInfo.InvariantCulture)}
            :::

            {string.Concat(Enumerable.Repeat("fixed ", fixedWords))}{"{{ text }}"}
            """);
        var text = string.Join(" ", Enumerable.Repeat("word", words));
        var report = await template.LayoutAsync(new { text }, cancellationToken: TestContext.Current.CancellationToken);
        var parts = report.Pages.Select(page => page.Blocks.Where(block => block.Kind == LayoutBlockKind.Paragraph).Sum(block => block.Runs.Count)).ToArray();
        Assert.Equal([linesThatFit, 3 - linesThatFit], parts);
        return report;
    }

    // The top of the body, the height of a 10 pt paragraph line, and the bottom of the body (to a line), measured by
    // laying out a paragraph that fills the first page.
    private static async Task<(double Top, double LineHeight, double Bottom)> MeasurePageAsync()
    {
        var template = DocumentTemplate.Parse("{{ text }}\n");
        var report = await template.LayoutAsync(
            new { text = string.Join(" ", Enumerable.Repeat("word", 2000)) },
            cancellationToken: TestContext.Current.CancellationToken);
        var block = report.Pages[0].Blocks.Single(block => block.Kind == LayoutBlockKind.Paragraph);
        var lineHeight = block.Runs[0].Box.Height;
        return (block.Box.Y, lineHeight, block.Box.Y + block.Box.Height + (lineHeight / 2));
    }

    // --- Report and JSON -----------------------------------------------------------------------------------------

    [Fact]
    public void RenderDocument_WithTheReport_GivesTheSamePdfAsRender()
    {
        var template = DocumentTemplate.Parse("# Hello {{ name }}\n");

        var plain = template.Render(new { name = "World" });
        var withReport = template.RenderDocument(new { name = "World" }, new RenderSettings { IncludeLayoutReport = true });
        var without = template.RenderDocument(new { name = "World" });

        Assert.Equal(plain, withReport.Pdf);
        Assert.NotNull(withReport.LayoutReport);
        Assert.Equal(plain, without.Pdf);
        Assert.Null(without.LayoutReport);
    }

    [Fact]
    public async Task LayoutAsync_ReportsThePagesOfTheRender_AndTheRecordId()
    {
        var template = DocumentTemplate.Parse("First\n\n:::pageBreak\n:::\n\nSecond\n", new TemplateOptions { Name = "two-pages.md" });

        var report = await template.LayoutAsync(new { }, new RenderSettings { RecordId = "R-7" }, TestContext.Current.CancellationToken);

        Assert.Equal("two-pages.md", report.Template);
        Assert.Equal("R-7", report.Record);
        Assert.Equal(2, report.Pages.Count);
        Assert.Equal(595.28, report.PageWidth, 2);
        Assert.Equal(841.89, report.PageHeight, 2);
        using var pdf = PdfDocument.Open(template.Render(new { }));
        Assert.Equal(2, pdf.NumberOfPages);
    }

    [Fact]
    public async Task LayoutAsync_BadRecord_FailsTheTaskWithATemplateError()
    {
        var template = DocumentTemplate.Parse("Hello {{ missing }}\n");

        var error = await Assert.ThrowsAsync<DocumentTemplateException>(
            () => template.LayoutAsync(new { }, cancellationToken: TestContext.Current.CancellationToken));

        Assert.Equal(1, error.Line);
    }

    [Fact]
    public async Task Json_HasTheVersionAFixedOrderAndTwoDecimals()
    {
        var template = DocumentTemplate.Parse("# Hello {{ name }}\n", new TemplateOptions { Name = "hello.md" });

        var json = (await template.LayoutAsync(new { name = "World" }, cancellationToken: TestContext.Current.CancellationToken)).ToJson();

        Assert.DoesNotContain('\r', json);
        Assert.EndsWith("}\n", json, StringComparison.Ordinal);
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        Assert.Equal(
            ["reportVersion", "template", "record", "pageSize", "pages", "events"],
            root.EnumerateObject().Select(property => property.Name));
        Assert.Equal(1, root.GetProperty("reportVersion").GetInt32());
        var block = root.GetProperty("pages")[0].GetProperty("blocks")[0];
        Assert.Equal(
            ["kind", "line", "box", "text", "dataPaths", "runs"],
            block.EnumerateObject().Select(property => property.Name));
        Assert.Equal("heading", block.GetProperty("kind").GetString());
        Assert.Equal(
            ["text", "box", "fontSize", "bold", "italic", "code", "segments"],
            block.GetProperty("runs")[0].EnumerateObject().Select(property => property.Name));
        Assert.Equal("595.28", root.GetProperty("pageSize").GetProperty("width").GetRawText());
        Assert.All(
            Numbers(root),
            number => Assert.True(!number.Contains('.', StringComparison.Ordinal) || number.Split('.')[1].Length <= 2, number));
    }

    [Theory]
    [InlineData(0.125, "0.13")]
    [InlineData(-0.001, "0")]
    [InlineData(12.5, "12.5")]
    [InlineData(3.0, "3")]
    [InlineData(595.2755905511812, "595.28")]
    public void Json_RoundsPointsToTwoDecimals(double value, string expected)
    {
        Assert.Equal(expected, LayoutReportJson.FormatNumber(value));
    }

    [Fact]
    public async Task Json_EventsHaveTheirTypeCauseAndFixedOrder()
    {
        var template = DocumentTemplate.Parse("First\n\n:::pageBreak\n:::\n\nSecond\n");

        var json = (await template.LayoutAsync(new { }, cancellationToken: TestContext.Current.CancellationToken)).ToJson();

        using var document = JsonDocument.Parse(json);
        var pageBreak = document.RootElement.GetProperty("events")[0];
        Assert.Equal(
            ["type", "page", "line", "box", "dataPath", "cause", "message"],
            pageBreak.EnumerateObject().Select(property => property.Name));
        Assert.Equal("PAGE_BREAK", pageBreak.GetProperty("type").GetString());
        Assert.Equal("explicit", pageBreak.GetProperty("cause").GetString());
    }

    [Fact]
    public async Task Json_SameRecordTwice_GivesTheSameBytes()
    {
        var template = LoadExample("invoices", "invoice.md");
        var record = Records("invoices", "invoices.batch.json")[1];

        var first = (await template.LayoutAsync(record, cancellationToken: TestContext.Current.CancellationToken)).ToJsonUtf8();
        var second = (await template.LayoutAsync(record, cancellationToken: TestContext.Current.CancellationToken)).ToJsonUtf8();

        Assert.Equal(first, second);
    }

    // --- Every example ---------------------------------------------------------------------------------------------

    public static TheoryData<string, string, string> Examples => new()
    {
        { "invoices", "invoice.md", "invoices.batch.json" },
        { "invoices", "invoice.md", "invoices.single.json" },
        { "letterhead", "letterhead.md", "letter.json" },
        { "markdown", "release-note.md", "release.json" },
        { "typography", "typography-lato.md", "sample.json" },
        { "typography", "typography-helvetica.md", "sample.json" },
        { "typography", "typography-times.md", "sample.json" },
        { "typography", "typography-courier.md", "sample.json" },
    };

    [Theory]
    [MemberData(nameof(Examples))]
    public void Examples_ReportMatchesThePdf_HasNoOverflow_AndLeavesThePdfUnchanged(string example, string templateFile, string dataFile)
    {
        var template = LoadExample(example, templateFile);
        foreach (var record in Records(example, dataFile))
        {
            var plain = template.Render(record);
            var rendered = template.RenderDocument(record, new RenderSettings { IncludeLayoutReport = true });
            var report = rendered.LayoutReport!;

            // Asking for the report never changes the PDF.
            Assert.Equal(plain, rendered.Pdf);
            Assert.DoesNotContain(report.Events, e => e.Type == LayoutEventType.Overflow);

            using var pdf = PdfDocument.Open(rendered.Pdf);
            Assert.Equal(pdf.NumberOfPages, report.Pages.Count);
            foreach (var page in report.Pages)
            {
                var pdfText = WithoutWhitespace(pdf.GetPage(page.Number).Text);
                var reportText = WithoutWhitespace(string.Concat(page.Blocks.SelectMany(block => block.Runs).Select(run => run.Text)));

                // The same characters on the same page, whatever the order; every run's text is on that page.
                Assert.Equal(pdfText.Order().ToArray(), reportText.Order().ToArray());
                Assert.All(page.Blocks.SelectMany(block => block.Runs), run => Assert.Contains(WithoutWhitespace(run.Text), pdfText, StringComparison.Ordinal));
            }

            // Every segment lies inside its run.
            Assert.All(
                report.Pages.SelectMany(page => page.Blocks).SelectMany(block => block.Runs),
                run => Assert.All(run.Segments, segment => Assert.InRange(segment.Offset + segment.Length, segment.Length, run.Text.Length)));
        }
    }

    [Fact]
    public void Examples_InvoiceReport_TracesTheItemRowsToTheirData()
    {
        var template = LoadExample("invoices", "invoice.md");
        var record = Records("invoices", "invoices.batch.json")[1];

        var report = template.RenderDocument(record, new RenderSettings { IncludeLayoutReport = true }).LayoutReport!;

        var row = report.Pages[0].Blocks.First(block => block is { Kind: LayoutBlockKind.TableRow, Row: 1 });
        var description = record.GetProperty("items")[1].GetProperty("description").GetString()!;
        var run = row.Runs.Single(run => run.Segments.Any(segment => segment.DataPath == "items[1].description"));
        var segment = run.Segments.Single(segment => segment.DataPath == "items[1].description");
        Assert.Equal(description, run.Text.Substring(segment.Offset, segment.Length));
    }

    // Assets as the CLI reads them: relative to the template, anywhere inside example/ (fonts are shared).
    private static DocumentTemplate LoadExample(string example, string templateFile) =>
        DocumentTemplate.Load(
            TemplateRenderingIntegrationTests.ExamplePath(example, "templates", templateFile),
            new TemplateOptions
            {
                Assets = new DirectoryAssetProvider(
                    TemplateRenderingIntegrationTests.ExamplePath(),
                    TemplateRenderingIntegrationTests.ExamplePath(example, "templates"))
            });

    private static string WithoutWhitespace(string text) =>
        string.Concat(text.Where(c => !char.IsWhiteSpace(c) && c != '\u00ad'));

    private static List<JsonElement> Records(string example, string dataFile)
    {
        using var document = JsonDocument.Parse(File.ReadAllText(TemplateRenderingIntegrationTests.ExamplePath(example, "data", dataFile)));
        return document.RootElement.EnumerateArray().Select(record => record.Clone()).ToList();
    }

    private static IEnumerable<string> Numbers(JsonElement element) => element.ValueKind switch
    {
        JsonValueKind.Number => [element.GetRawText()],
        JsonValueKind.Object => element.EnumerateObject().SelectMany(property => Numbers(property.Value)),
        JsonValueKind.Array => element.EnumerateArray().SelectMany(Numbers),
        _ => []
    };
}
