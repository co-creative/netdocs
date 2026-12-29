using System.Text.Json;
using Net.Code.Pdf.Templating;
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

    // Data paths are worked out when they are read, but a report doesn't need the record any more.
    [Test]
    public async Task ReportOutlivesTheJsonOfItsRecord()
    {
        var template = DocumentTemplate.Parse("{{ title }}\n\n:::table rowsFrom=\"lines\"\n| A |\n|---|\n| {{ text }} of {{ record.title }} |\n:::\n");
        LayoutReport report;
        using (var json = JsonDocument.Parse("""{ "title": "Order", "lines": [{ "text": "one" }, { "text": "two" }] }"""))
        {
            report = await template.LayoutAsync(json.RootElement);
        }

        var paths = report.Pages.SelectMany(page => page.Blocks).SelectMany(block => block.Runs).SelectMany(run => run.Segments).Select(segment => segment.DataPath);
        await Assert.That(paths).IsEquivalentTo(["title", "lines[0].text", "title", "lines[1].text", "title"], CollectionOrdering.Matching);
        await Assert.That(report.ToString()).IsNotNull();
    }

    [Test]
    [Arguments("""{ "Größe": 1, "customer": "x" }""", "customer")]
    [Arguments("""{ "other": 1, "CUSTOMER": "x" }""", "CUSTOMER")]
    [Arguments("""{ "cust\u006Fmer": "x" }""", "customer")]
    [Arguments("""{ "Customer": "x", "customer": "y" }""", "Customer")]
    public async Task DataPathHasTheNameOfTheRecord(string json, string expected)
    {
        using var record = JsonDocument.Parse(json);
        var report = await DocumentTemplate.Parse("{{ customer }}").LayoutAsync(record.RootElement);
        var run = report.Pages[0].Blocks[0].Runs[0];
        await Assert.That(run.Text).IsEqualTo("x");
        await Assert.That(run.Segments[0].DataPath).IsEqualTo(expected);
    }

    [Test]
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

        var report = await template.LayoutAsync(new { logo = png, show = true }, cancellationToken: TestContext.Current!.Execution.CancellationToken);

        var blocks = report.Pages.Single().Blocks.Where(block => block.Kind != LayoutBlockKind.Footer).ToArray();
        await Assert.That(blocks.Select(block => (block.Kind, block.Line ?? 0))).IsEquivalentTo(new (LayoutBlockKind Kind, int)[] { (LayoutBlockKind.Heading, 1), (LayoutBlockKind.Paragraph, 3), (LayoutBlockKind.ListItem, 5),
                (LayoutBlockKind.ListItem, 6), (LayoutBlockKind.Quote, 8), (LayoutBlockKind.Code, 10),
                (LayoutBlockKind.Table, 14), (LayoutBlockKind.TableRow, 14), (LayoutBlockKind.TableRow, 14),
                (LayoutBlockKind.Image, 18), (LayoutBlockKind.Divider, 20), (LayoutBlockKind.Paragraph, 23) }, CollectionOrdering.Matching);
        await Assert.That(await Assert.That(blocks.Single(block => block.Kind == LayoutBlockKind.Image).DataPaths).HasSingleItem()).IsEqualTo("logo");
        await Assert.That(blocks[2].Text).IsEqualTo("\u2022 first item");
        Assert.Null(blocks[7].Row);
        await Assert.That(blocks[8].Row).IsEqualTo(0);
    }

    [Test]
    public async Task Report_FixedHeading_HasItsLineAndNoDataPath()
    {
        var template = DocumentTemplate.Parse("Intro {{ name }}.\n\n# Invoice\n");

        var report = await template.LayoutAsync(new { name = "x" }, cancellationToken: TestContext.Current!.Execution.CancellationToken);

        var heading = report.Pages[0].Blocks.Single(block => block.Kind == LayoutBlockKind.Heading);
        await Assert.That(heading.Line).IsEqualTo(3);
        await Assert.That(heading.Text).IsEqualTo("Invoice");
        await Assert.That(heading.DataPaths).IsEmpty();
        foreach (var run in heading.Runs)
        {
            await Assert.That(run.Segments).IsEmpty();
        }
    }

    [Test]
    public async Task Report_LinesCountFromTheTopOfTheFile_WithFrontMatter()
    {
        var template = DocumentTemplate.Parse("---\ntheme:\n  fontSize: 10\n---\n# Heading\n");

        var report = await template.LayoutAsync(new { }, cancellationToken: TestContext.Current!.Execution.CancellationToken);

        await Assert.That(report.Pages[0].Blocks.Single(block => block.Kind == LayoutBlockKind.Heading).Line).IsEqualTo(5);
    }

    // --- Source: segments ---------------------------------------------------------------------------------------

    [Test]
    public async Task Report_PlaceholderInASentence_IsOneRunWithOneSegment()
    {
        var template = DocumentTemplate.Parse(
            """
            # Letter

            Dear {{ customer.name }},
            """);

        var report = await template.LayoutAsync(new { customer = new { name = "Alice" } }, cancellationToken: TestContext.Current!.Execution.CancellationToken);

        var paragraph = report.Pages[0].Blocks.Single(block => block.Kind == LayoutBlockKind.Paragraph);
        await Assert.That(paragraph.Line).IsEqualTo(3);
        var run = await Assert.That(paragraph.Runs).HasSingleItem();
        await Assert.That(run.Text).IsEqualTo("Dear Alice,");
        await Assert.That(await Assert.That(run.Segments).HasSingleItem()).IsEqualTo(new SourceSegment(5, 5, "customer.name"));
        await Assert.That(paragraph.DataPaths).IsEquivalentTo(["customer.name"], CollectionOrdering.Matching);
    }

    [Test]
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

        var report = await template.LayoutAsync(record, cancellationToken: TestContext.Current!.Execution.CancellationToken);

        var third = report.Pages[0].Blocks.Single(block => block is { Kind: LayoutBlockKind.TableRow, Row: 2 });
        await Assert.That(third.Line).IsEqualTo(3);
        var description = third.Runs.Single(run => run.Text == "Three");
        await Assert.That(await Assert.That(description.Segments).HasSingleItem()).IsEqualTo(new SourceSegment(0, 5, "lines[2].description"));
        await Assert.That(third.DataPaths).IsEquivalentTo(["lines[2].description", "lines[2].qty"], CollectionOrdering.Matching);
    }

    [Test]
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

        var report = await template.LayoutAsync(data.RootElement, cancellationToken: TestContext.Current!.Execution.CancellationToken);

        var row = report.Pages[0].Blocks.Single(block => block is { Kind: LayoutBlockKind.TableRow, Row: 0 });
        await Assert.That(row.DataPaths).IsEquivalentTo(["items[0].Name", "Title"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task Report_MarkdownAroundAndBeforeAValue_KeepsTheValuesRange()
    {
        var template = DocumentTemplate.Parse(
            """
            &amp; \*{{ name }} and *dear* **{{ name }}** {{ odd }}
            """);

        var report = await template.LayoutAsync(new { name = "Alice", odd = "a*b_c" }, cancellationToken: TestContext.Current!.Execution.CancellationToken);

        var runs = report.Pages[0].Blocks.Single(block => block.Kind == LayoutBlockKind.Paragraph).Runs;
        await Assert.That(runs[0].Text).IsEqualTo("& *Alice and ");
        await Assert.That(await Assert.That(runs[0].Segments).HasSingleItem()).IsEqualTo(new SourceSegment(3, 5, "name"));
        await Assert.That(runs[1].Text).IsEqualTo("dear");
        await Assert.That(runs[1].Segments).IsEmpty();
        var bold = runs.Single(run => run.Bold);
        await Assert.That(bold.Text).IsEqualTo("Alice");
        await Assert.That(await Assert.That(bold.Segments).HasSingleItem()).IsEqualTo(new SourceSegment(0, 5, "name"));
        var last = runs[^1];
        await Assert.That(last.Text).EndsWith("a*b_c");
        await Assert.That(await Assert.That(last.Segments).HasSingleItem()).IsEqualTo(new SourceSegment(last.Text.Length - 5, 5, "odd"));
    }

    [Test]
    public async Task Report_LineBreaksAndTabsInsideAValue_SplitTheSegmentOverTheLines()
    {
        var template = DocumentTemplate.Parse("Address: {{ address }} end\n");

        var report = await template.LayoutAsync(new { address = "Street 1\r\nCity\tX" }, cancellationToken: TestContext.Current!.Execution.CancellationToken);

        var runs = report.Pages[0].Blocks.Single(block => block.Kind == LayoutBlockKind.Paragraph).Runs;
        await Assert.That(runs.Select(run => run.Text)).IsEquivalentTo(["Address: Street 1", "City X end"], CollectionOrdering.Matching);
        await Assert.That(await Assert.That(runs[0].Segments).HasSingleItem()).IsEqualTo(new SourceSegment(9, 8, "address"));
        await Assert.That(await Assert.That(runs[1].Segments).HasSingleItem()).IsEqualTo(new SourceSegment(0, 6, "address"));
    }

    [Test]
    public async Task Report_ValueBrokenOverLines_GivesEachLineItsPart()
    {
        var template = DocumentTemplate.Parse(
            """
            :::paragraph left=2 top=2 width=3
            Name: {{ name }}
            :::
            """);

        var report = await template.LayoutAsync(new { name = "Alexandra Bartholomew-Christiansen" }, cancellationToken: TestContext.Current!.Execution.CancellationToken);

        var runs = report.Pages[0].Blocks.Single(block => block.Kind == LayoutBlockKind.Paragraph).Runs;
        await Assert.That(runs.Count > 1).IsTrue();
        await Assert.That(runs[0].Segments).DoesNotContain(segment => segment.Offset < "Name: ".Length);
        var bound = string.Concat(runs.SelectMany(run => run.Segments.Select(segment => run.Text.Substring(segment.Offset, segment.Length))));
        await Assert.That(bound.Replace(" ", string.Empty, StringComparison.Ordinal)).IsEqualTo("Alexandra Bartholomew-Christiansen".Replace(" ", string.Empty, StringComparison.Ordinal));
    }

    [Test]
    public async Task Report_SoftHyphenInAValue_KeepsTheSegmentOnTheVisibleText()
    {
        var template = DocumentTemplate.Parse(
            """
            :::paragraph left=2 top=2 width=2.2
            {{ word }}
            :::
            """);

        var report = await template.LayoutAsync(new { word = "Donau\u00addampf\u00adschiff\u00adfahrt" }, cancellationToken: TestContext.Current!.Execution.CancellationToken);

        var runs = report.Pages[0].Blocks.Single(block => block.Kind == LayoutBlockKind.Paragraph).Runs;
        await Assert.That(runs.Count > 1).IsTrue();
        foreach (var run in runs)
        {
            var segment = await Assert.That(run.Segments).HasSingleItem();
            await Assert.That(segment.DataPath).IsEqualTo("word");
            await Assert.That(segment.Offset).IsEqualTo(0);

            // The hyphen added at a line break is not from the data.
            await Assert.That(segment.Length).IsEqualTo(run.Text.EndsWith('-') ? run.Text.Length - 1 : run.Text.Length);
        }
    }

    [Test]
    public async Task Report_JustifiedLines_GiveEveryWordRunItsSegment()
    {
        var template = DocumentTemplate.Parse(
            """
            :::paragraph left=2 top=2 width=4 alignment=justify
            {{ text }}
            :::
            """);

        var report = await template.LayoutAsync(new { text = "one two three four five six seven eight nine ten" }, cancellationToken: TestContext.Current!.Execution.CancellationToken);

        var block = report.Pages[0].Blocks.Single(block => block.Kind == LayoutBlockKind.Paragraph);
        foreach (var run in block.Runs)
        {
            await Assert.That(await Assert.That(run.Segments).HasSingleItem()).IsEqualTo(new SourceSegment(0, run.Text.Length, "text"));
        }
        await Assert.That(block.Text.Replace("\n", " ", StringComparison.Ordinal)).IsEqualTo("one two three four five six seven eight nine ten");
    }

    [Test]
    public async Task Report_CodeBlockWithAPlaceholder_KeepsItsSegment()
    {
        var template = DocumentTemplate.Parse("```\nid = {{ id }}\n\tnext\n```\n");

        var report = await template.LayoutAsync(new { id = "A-1" }, cancellationToken: TestContext.Current!.Execution.CancellationToken);

        var code = report.Pages[0].Blocks.Single(block => block.Kind == LayoutBlockKind.Code);
        await Assert.That(code.Line).IsEqualTo(1);
        await Assert.That(code.Runs[0].Text).IsEqualTo("id = A-1");
        await Assert.That(await Assert.That(code.Runs[0].Segments).HasSingleItem()).IsEqualTo(new SourceSegment(5, 3, "id"));
        await Assert.That(code.Runs[1].Text).IsEqualTo("    next");
        await Assert.That(code.Runs[1].Segments).IsEmpty();
    }

    // --- Events --------------------------------------------------------------------------------------------------

    [Test]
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

        var report = await template.LayoutAsync(record, cancellationToken: TestContext.Current!.Execution.CancellationToken);

        var overflow = await Assert.That(report.Events).HasSingleItem(e => e.Type == LayoutEventType.Overflow);
        await Assert.That(overflow.Page).IsEqualTo(1);
        await Assert.That(overflow.Line).IsEqualTo(3);
        await Assert.That(overflow.DataPath).IsEqualTo("customer.name");
        await Assert.That(Math.Round(overflow.Box!.Width, 3)).IsEqualTo(Math.Round(2.1 * Cm, 3));
    }

    [Test]
    public async Task Events_LongWordInAFrame_AndTextTallerThanItsFrame_AreOverflows()
    {
        var template = DocumentTemplate.Parse(
            """
            :::paragraph left=2 top=2 width=1.5 height=0.5
            Short words and {{ word }} here.
            :::
            """);

        var report = await template.LayoutAsync(new { word = "Unbreakablewordthatisverylong" }, cancellationToken: TestContext.Current!.Execution.CancellationToken);

        var overflows = report.Events.Where(e => e.Type == LayoutEventType.Overflow).ToArray();
        await Assert.That(overflows).Contains(e => e.DataPath == "word" && e.Message.Contains("broken", StringComparison.Ordinal));
        await Assert.That(overflows).Contains(e => e.Message.Contains("taller", StringComparison.Ordinal) && e.Box!.Height == 0.5 * Cm);
    }

    [Test]
    public async Task Events_PositionedImagePastThePageEdge_IsAnOverflow()
    {
        var png = "data:image/png;base64," + Convert.ToBase64String(TestPng.Build(4, 4, 8, 0, (x, y) => x * 60));
        var template = DocumentTemplate.Parse(
            """
            :::image path="{{ logo }}" left=19 top=2 width=4
            :::
            """);

        var report = await template.LayoutAsync(new { logo = png }, cancellationToken: TestContext.Current!.Execution.CancellationToken);

        var overflow = await Assert.That(report.Events).HasSingleItem(e => e.Type == LayoutEventType.Overflow);
        await Assert.That(overflow.DataPath).IsEqualTo("logo");
        await Assert.That(overflow.Line).IsEqualTo(1);
    }

    [Test]
    public async Task Events_ExplicitPageBreak_HasItsCauseAndLine()
    {
        var template = DocumentTemplate.Parse("First\n\n:::pageBreak\n:::\n\nSecond\n");

        var report = await template.LayoutAsync(new { }, cancellationToken: TestContext.Current!.Execution.CancellationToken);

        var pageBreak = await Assert.That(report.Events).HasSingleItem();
        await Assert.That(pageBreak.Type).IsEqualTo(LayoutEventType.PageBreak);
        await Assert.That(pageBreak.Cause).IsEqualTo(PageBreakCause.Explicit);
        await Assert.That(pageBreak.Page).IsEqualTo(2);
        await Assert.That(pageBreak.Line).IsEqualTo(3);
        await Assert.That(report.Pages.Count).IsEqualTo(2);
    }

    [Test]
    public async Task Events_ContentThatDoesntFit_BreaksThePage()
    {
        var template = DocumentTemplate.Parse(string.Join("\n\n", Enumerable.Range(1, 80).Select(i => $"Paragraph {i}.")));

        var report = await template.LayoutAsync(new { }, cancellationToken: TestContext.Current!.Execution.CancellationToken);

        var breaks = report.Events.Where(e => e.Type == LayoutEventType.PageBreak).ToArray();
        await Assert.That(breaks.Length).IsEqualTo(report.Pages.Count - 1);
        foreach (var e in breaks)
        {
            await Assert.That(e.Cause).IsEqualTo(PageBreakCause.Content);
        }
    }

    [Test]
    public async Task Events_HeadingKeptWithTheNextBlock_IsAPageBreakWithThatCause()
    {
        var (top, lineHeight, bottom) = await MeasurePageAsync();
        _ = lineHeight;

        // Room for the heading alone (0.5 cm space before and about 21 pt at 18 pt Helvetica), not for its space after (7 pt) plus a paragraph
        // line (12 pt); the bottom is known to half a line.
        var spacer = (bottom - top - 44) / Cm;
        var template = DocumentTemplate.Parse(
            $"""
            :::spacer height={spacer.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture)}
            :::

            # Heading

            A paragraph.
            """);

        var report = await template.LayoutAsync(new { }, cancellationToken: TestContext.Current!.Execution.CancellationToken);

        var pageBreak = await Assert.That(report.Events).HasSingleItem();
        await Assert.That(pageBreak.Cause).IsEqualTo(PageBreakCause.KeepWithNext);
        await Assert.That(pageBreak.Line).IsEqualTo(4);
    }

    [Test]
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
            cancellationToken: TestContext.Current!.Execution.CancellationToken);

        await Assert.That(report.Pages.Count).IsEqualTo(2);
        var repeated = await Assert.That(report.Events).HasSingleItem(e => e.Type == LayoutEventType.HeaderRepeated);
        await Assert.That(repeated.Page).IsEqualTo(2);
        await Assert.That(repeated.Line).IsEqualTo(1);
        var page2 = report.Pages[1].Blocks;
        await Assert.That(page2[0].Kind).IsEqualTo(LayoutBlockKind.Table);
        await Assert.That(page2[1].Kind).IsEqualTo(LayoutBlockKind.TableRow);
        Assert.Null(page2[1].Row);
        await Assert.That(page2[1].Text).IsEqualTo("N");
    }

    [Test]
    [Arguments(1)]
    [Arguments(2)]
    public async Task AParagraphOfThreeLines_IsNotSplit(int linesThatFit)
    {
        var report = await LayoutParagraphAfterSpacerAsync(linesThatFit);

        await Assert.That(report.Events).DoesNotContain(e => e.Type is LayoutEventType.Orphan or LayoutEventType.Widow);
        await Assert.That(report.Pages[0].Blocks).DoesNotContain(block => block.Kind == LayoutBlockKind.Paragraph);
        await Assert.That(report.Pages[1].Blocks.Single(block => block.Kind == LayoutBlockKind.Paragraph).Text.Split('\n').Length).IsEqualTo(3);
    }

    [Test]
    public async Task Events_OnAPageWithRoomForOneLine_AreAnOrphanAndAWidow()
    {
        var template = DocumentTemplate.Parse("---\npage:\n  width: 10\n  height: 5\n  margins: [2.2, 1, 2.2, 1]\ntheme:\n  pageNumberText: \"\"\n---\nfixed\n{{ text }}\nlast");

        var report = await template.LayoutAsync(new { text = "value" }, cancellationToken: TestContext.Current!.Execution.CancellationToken);

        await Assert.That(report.Pages.Count).IsEqualTo(3);
        var orphan = await Assert.That(report.Events).HasSingleItem(e => e.Type == LayoutEventType.Orphan);
        var widow = await Assert.That(report.Events).HasSingleItem(e => e.Type == LayoutEventType.Widow);
        await Assert.That((orphan.Page, orphan.Line, orphan.DataPath)).IsEqualTo((1, 9, null));
        await Assert.That((widow.Page, widow.Line)).IsEqualTo((3, 9));
    }

    [Test]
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

        var report = await template.LayoutAsync(new { rows = Array.Empty<object>() }, cancellationToken: TestContext.Current!.Execution.CancellationToken);

        await Assert.That(report.Pages[0].Blocks).DoesNotContain(block => block.Kind is LayoutBlockKind.Table or LayoutBlockKind.TableRow);
    }

    // A three-line paragraph after a spacer that leaves room for linesThatFit of its lines on the first page.
    private static async Task<LayoutReport> LayoutParagraphAfterSpacerAsync(int linesThatFit)
    {
        var (top, lineHeight, bottom) = await MeasurePageAsync();
        var lines = (int)Math.Floor((bottom - top) / lineHeight);
        var spacer = (lines - linesThatFit) * lineHeight / Cm;
        var template = DocumentTemplate.Parse(
            $"""
            :::spacer height={spacer.ToString("0.#####", System.Globalization.CultureInfo.InvariantCulture)}
            :::

            {"{{ text }}"}
            """);
        var text = string.Join(" ", Enumerable.Repeat("word", 60));
        return await template.LayoutAsync(new { text }, cancellationToken: TestContext.Current!.Execution.CancellationToken);
    }

    // The top of the body, the height of a 10 pt paragraph line, and the bottom of the body (to a line), measured by
    // laying out a paragraph that fills the first page.
    private static async Task<(double Top, double LineHeight, double Bottom)> MeasurePageAsync()
    {
        var template = DocumentTemplate.Parse("{{ text }}\n");
        var report = await template.LayoutAsync(
            new { text = string.Join(" ", Enumerable.Repeat("word", 2000)) },
            cancellationToken: TestContext.Current!.Execution.CancellationToken);
        var block = report.Pages[0].Blocks.Single(block => block.Kind == LayoutBlockKind.Paragraph);
        var lineHeight = block.Runs[0].Box.Height;
        return (block.Box.Y, lineHeight, block.Box.Y + block.Box.Height + (lineHeight / 2));
    }

    // --- Report and JSON -----------------------------------------------------------------------------------------

    [Test]
    public async Task RenderDocument_WithTheReport_GivesTheSamePdfAsRender()
    {
        var template = DocumentTemplate.Parse("# Hello {{ name }}\n");

        var plain = template.Render(new { name = "World" });
        var withReport = template.RenderDocument(new { name = "World" }, new RenderSettings { IncludeLayoutReport = true });
        var without = template.RenderDocument(new { name = "World" });

        await Assert.That(withReport.Pdf).IsEquivalentTo(plain, CollectionOrdering.Matching);
        Assert.NotNull(withReport.LayoutReport);
        await Assert.That(without.Pdf).IsEquivalentTo(plain, CollectionOrdering.Matching);
        Assert.Null(without.LayoutReport);
    }

    [Test]
    public async Task LayoutAsync_ReportsThePagesOfTheRender_AndTheRecordId()
    {
        var template = DocumentTemplate.Parse("First\n\n:::pageBreak\n:::\n\nSecond\n", new TemplateOptions { Name = "two-pages.md" });

        var report = await template.LayoutAsync(new { }, new RenderSettings { RecordId = "R-7" }, TestContext.Current!.Execution.CancellationToken);

        await Assert.That(report.Template).IsEqualTo("two-pages.md");
        await Assert.That(report.Record).IsEqualTo("R-7");
        await Assert.That(report.Pages.Count).IsEqualTo(2);
        await Assert.That(Math.Round(report.PageWidth, 2)).IsEqualTo(Math.Round(595.28, 2));
        await Assert.That(Math.Round(report.PageHeight, 2)).IsEqualTo(Math.Round(841.89, 2));
        using var pdf = PdfDocument.Open(template.Render(new { }));
        await Assert.That(pdf.NumberOfPages).IsEqualTo(2);
    }

    [Test]
    public async Task LayoutAsync_BadRecord_FailsTheTaskWithATemplateError()
    {
        var template = DocumentTemplate.Parse("Hello {{ missing }}\n");

        var error = await Assert.ThrowsExactlyAsync<DocumentTemplateException>(() => template.LayoutAsync(new { }, cancellationToken: TestContext.Current!.Execution.CancellationToken));

        await Assert.That(error!.Line).IsEqualTo(1);
    }

    [Test]
    public async Task Json_HasTheVersionAFixedOrderAndTwoDecimals()
    {
        var template = DocumentTemplate.Parse("# Hello {{ name }}\n", new TemplateOptions { Name = "hello.md" });

        var json = (await template.LayoutAsync(new { name = "World" }, cancellationToken: TestContext.Current!.Execution.CancellationToken)).ToJson();

        await Assert.That(json).DoesNotContain("\r");
        await Assert.That(json).EndsWith("}\n", StringComparison.Ordinal);
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        await Assert.That(root.EnumerateObject().Select(property => property.Name)).IsEquivalentTo(["reportVersion", "template", "record", "pageSize", "pages", "events"], CollectionOrdering.Matching);
        await Assert.That(root.GetProperty("reportVersion").GetInt32()).IsEqualTo(1);
        var block = root.GetProperty("pages")[0].GetProperty("blocks")[0];
        await Assert.That(block.EnumerateObject().Select(property => property.Name)).IsEquivalentTo(["kind", "line", "box", "text", "dataPaths", "runs"], CollectionOrdering.Matching);
        await Assert.That(block.GetProperty("kind").GetString()).IsEqualTo("heading");
        await Assert.That(block.GetProperty("runs")[0].EnumerateObject().Select(property => property.Name)).IsEquivalentTo(["text", "box", "fontSize", "bold", "italic", "code", "segments"], CollectionOrdering.Matching);
        await Assert.That(root.GetProperty("pageSize").GetProperty("width").GetRawText()).IsEqualTo("595.28");
        foreach (var number in Numbers(root))
        {
            await Assert.That(!number.Contains('.', StringComparison.Ordinal) || number.Split('.')[1].Length <= 2).IsTrue().Because(number);
        }
    }

    [Test]
    [Arguments(0.125, "0.13")]
    [Arguments(-0.001, "0")]
    [Arguments(12.5, "12.5")]
    [Arguments(3.0, "3")]
    [Arguments(595.2755905511812, "595.28")]
    public async Task Json_RoundsPointsToTwoDecimals(double value, string expected)
    {
        await Assert.That(LayoutReportJson.FormatNumber(value)).IsEqualTo(expected);
    }

    [Test]
    public async Task Json_EventsHaveTheirTypeCauseAndFixedOrder()
    {
        var template = DocumentTemplate.Parse("First\n\n:::pageBreak\n:::\n\nSecond\n");

        var json = (await template.LayoutAsync(new { }, cancellationToken: TestContext.Current!.Execution.CancellationToken)).ToJson();

        using var document = JsonDocument.Parse(json);
        var pageBreak = document.RootElement.GetProperty("events")[0];
        await Assert.That(pageBreak.EnumerateObject().Select(property => property.Name)).IsEquivalentTo(["type", "page", "line", "box", "dataPath", "cause", "message"], CollectionOrdering.Matching);
        await Assert.That(pageBreak.GetProperty("type").GetString()).IsEqualTo("PAGE_BREAK");
        await Assert.That(pageBreak.GetProperty("cause").GetString()).IsEqualTo("explicit");
    }

    [Test]
    public async Task Json_SameRecordTwice_GivesTheSameBytes()
    {
        var template = LoadExample("invoices", "invoice.md");
        var record = Records("invoices", "invoices.batch.json")[1];

        var first = (await template.LayoutAsync(record, cancellationToken: TestContext.Current!.Execution.CancellationToken)).ToJsonUtf8();
        var second = (await template.LayoutAsync(record, cancellationToken: TestContext.Current!.Execution.CancellationToken)).ToJsonUtf8();

        await Assert.That(second).IsEquivalentTo(first, CollectionOrdering.Matching);
    }

    // --- Every example ---------------------------------------------------------------------------------------------

    public static IEnumerable<(string, string, string)> Examples() =>
    [
        ("invoices", "invoice.md", "invoices.batch.json"),
        ("invoices", "invoice.md", "invoices.single.json"),
        ("letterhead", "letterhead.md", "letter.json"),
        ("markdown", "release-note.md", "release.json"),
        ("typography", "typography-lato.md", "sample.json"),
        ("typography", "typography-helvetica.md", "sample.json"),
        ("typography", "typography-times.md", "sample.json"),
        ("typography", "typography-courier.md", "sample.json"),
    ];

    [Test]
    [MethodDataSource(nameof(Examples))]
    public async Task Examples_ReportMatchesThePdf_HasNoOverflow_AndLeavesThePdfUnchanged(string example, string templateFile, string dataFile)
    {
        var template = LoadExample(example, templateFile);
        foreach (var record in Records(example, dataFile))
        {
            var plain = template.Render(record);
            var rendered = template.RenderDocument(record, new RenderSettings { IncludeLayoutReport = true });
            var report = rendered.LayoutReport!;

            // Asking for the report never changes the PDF.
            await Assert.That(rendered.Pdf).IsEquivalentTo(plain, CollectionOrdering.Matching);
            await Assert.That(report.Events).DoesNotContain(e => e.Type == LayoutEventType.Overflow);

            using var pdf = PdfDocument.Open(rendered.Pdf);
            await Assert.That(report.Pages.Count).IsEqualTo(pdf.NumberOfPages);
            foreach (var page in report.Pages)
            {
                var pdfText = WithoutWhitespace(pdf.GetPage(page.Number).Text);
                var reportText = WithoutWhitespace(string.Concat(page.Blocks.SelectMany(block => block.Runs).Select(run => run.Text)));

                // The same characters on the same page, whatever the order; every run's text is on that page.
                await Assert.That(reportText.Order().ToArray()).IsEquivalentTo(pdfText.Order().ToArray(), CollectionOrdering.Matching);
                foreach (var run in page.Blocks.SelectMany(block => block.Runs))
                {
                    await Assert.That(pdfText).Contains(WithoutWhitespace(run.Text), StringComparison.Ordinal);
                }
            }

            // Every segment lies inside its run.
            foreach (var run in report.Pages.SelectMany(page => page.Blocks).SelectMany(block => block.Runs))
            {
                foreach (var segment in run.Segments)
                {
                    await Assert.That(segment.Offset + segment.Length).IsBetween(segment.Length, run.Text.Length);
                }
            }
        }
    }

    [Test]
    public async Task Examples_InvoiceReport_TracesTheItemRowsToTheirData()
    {
        var template = LoadExample("invoices", "invoice.md");
        var record = Records("invoices", "invoices.batch.json")[1];

        var report = template.RenderDocument(record, new RenderSettings { IncludeLayoutReport = true }).LayoutReport!;

        var row = report.Pages[0].Blocks.First(block => block is { Kind: LayoutBlockKind.TableRow, Row: 1 });
        var description = record.GetProperty("items")[1].GetProperty("description").GetString()!;
        var run = row.Runs.Single(run => run.Segments.Any(segment => segment.DataPath == "items[1].description"));
        var segment = run.Segments.Single(segment => segment.DataPath == "items[1].description");
        await Assert.That(run.Text.Substring(segment.Offset, segment.Length)).IsEqualTo(description);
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
