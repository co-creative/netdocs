using System.Globalization;
using System.Text;
using Net.Code.Pdf.Templating;
using Net.Code.Pdf.Templating.Rendering.Layout;
using TUnit.Assertions.Enums;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Actions;

namespace Net.Code.Pdf.UnitTests;

/// <summary>Footnotes at the bottom of the page and their style (issue #4, openspec add-page-footnotes).</summary>
public sealed class PageFootnoteTests
{
    private const double Tolerance = 0.01;

    // A page 10 cm wide with a body of the given height in cm.
    private static string FrontMatter(double bodyCm = 10, string more = "") => string.Create(
        CultureInfo.InvariantCulture,
        $"---\npage:\n  width: 10\n  height: {bodyCm + 4}\n  margins: [2, 1, 2, 1]\n  footnotes: page\ntheme:\n  fontSize: 10\n{more}---\n");

    private static Task<LayoutReport> Layout(string template) =>
        DocumentTemplate.Parse(template).LayoutAsync(new { }, cancellationToken: TestContext.Current!.Execution.CancellationToken);

    private static IEnumerable<LayoutReportBlock> Notes(LayoutReportPage page) => page.Blocks.Where(block => block.Kind == LayoutBlockKind.Footnote);

    private static IEnumerable<LayoutReportBlock> Body(LayoutReportPage page) => page.Blocks.Where(block =>
        block.Kind is not (LayoutBlockKind.Footnote or LayoutBlockKind.Header or LayoutBlockKind.Footer) && block.Runs.Count != 0);

    private static string Lines(int count, string line = "Body text.") => string.Join("\n", Enumerable.Repeat(line, count));

    [Test]
    public async Task Notes_PrintAtTheBottomOfTheirPage_InOrder()
    {
        var report = await Layout(FrontMatter() + "One[^a] and two[^b].\n\n:::pageBreak\n:::\n\nThree[^c], again[^a].\n\n[^c]: note c\n[^b]: note b\n[^a]: note a\n");

        await Assert.That(Notes(report.Pages[0]).Select(note => note.Text)).IsEquivalentTo(["1. note a", "2. note b"], CollectionOrdering.Matching);
        await Assert.That(Notes(report.Pages[1]).Select(note => note.Text)).IsEquivalentTo(["3. note c", "1. note a"], CollectionOrdering.Matching);
        await Assert.That(report.Pages.SelectMany(page => page.Blocks)).DoesNotContain(block => block.Kind == LayoutBlockKind.Divider);

        // The last note ends at the bottom margin, in 0.85 times the text size.
        var last = Notes(report.Pages[0]).Last();
        await Assert.That(last.Box.Y + last.Box.Height).IsEqualTo(12 * 72 / 2.54).Within(Tolerance);
        await Assert.That(last.Runs[0].FontSize).IsEqualTo(8.5).Within(Tolerance);
        await Assert.That(last.Runs[^1].FontSize).IsEqualTo(8.5).Within(Tolerance);
    }

    [Test]
    public async Task ALine_MovesToTheNextPage_WithTheNoteThatDoesNotFit()
    {
        // The body holds a number of lines; the reference is on the last one that fits without its note.
        var plain = await Layout(FrontMatter(5) + Lines(40));
        var fitting = plain.Pages[0].Blocks[0].Text.Split('\n').Length;
        var report = await Layout(FrontMatter(5) + Lines(fitting - 1) + "\nLast line[^a].\nAfter.\n\n[^a]: note\n");

        await Assert.That(Notes(report.Pages[0])).IsEmpty();
        await Assert.That(Body(report.Pages[1]).First().Text).StartsWith("Last line1.");
        await Assert.That(Notes(report.Pages[1])).HasSingleItem();
    }

    [Test]
    public async Task AHeading_CountsTheNotesOfTheLineItStaysWith()
    {
        var plain = await Layout(FrontMatter(5) + Lines(40));
        var fitting = plain.Pages[0].Blocks[0].Text.Split('\n').Length;
        var report = await Layout(FrontMatter(5) + Lines(fitting - 4) + "\n\n##### Heading\n\nText[^a].\n\n[^a]: note\n");

        await Assert.That(report.Pages.Count).IsEqualTo(2);
        await Assert.That(Body(report.Pages[1]).Select(block => block.Text)).IsEquivalentTo(["Heading", "Text1."], CollectionOrdering.Matching);
        await Assert.That(report.Events).Contains(item => item.Cause == PageBreakCause.KeepWithNext);
    }

    [Test]
    public async Task ANoteLongerThanAPage_ContinuesOnTheNextPages()
    {
        var words = string.Join(' ', Enumerable.Range(1, 400).Select(number => "w" + number.ToString(CultureInfo.InvariantCulture)));
        var report = await Layout(FrontMatter(4) + "Text[^a].\n\nMore text.\n\n[^a]: " + words + "\n");

        var parts = report.Pages.SelectMany(Notes).ToArray();
        await Assert.That(parts.Length).IsGreaterThan(2);
        await Assert.That(string.Join(' ', parts.Select(part => part.Text)).Replace('\n', ' ').Split(' ', StringSplitOptions.RemoveEmptyEntries))
            .IsEquivalentTo(("1. " + words).Split(' '), CollectionOrdering.Matching);
        await Assert.That(Body(report.Pages[^1]).Single().Text).IsEqualTo("More text.");
    }

    [Test]
    public async Task ATableRow_MovesWithItsNote_BelowTheRepeatedHeader()
    {
        var rows = string.Concat(Enumerable.Range(1, 12).Select(row => $"| row {row}[^n{row}] | x |\n"));
        var notes = string.Concat(Enumerable.Range(1, 12).Select(row => $"[^n{row}]: note {row}\n"));
        var report = await Layout(FrontMatter(6) + "| A | B |\n|---|---|\n" + rows + "\n" + notes);

        await Assert.That(report.Pages.Count).IsGreaterThan(1);
        foreach (var page in report.Pages)
        {
            var shown = page.Blocks.Where(block => block.Kind == LayoutBlockKind.TableRow && block.Row is not null).Select(block => block.Row!.Value + 1);
            await Assert.That(Notes(page).Select(note => note.Text)).IsEquivalentTo(shown.Select(row => $"{row}. note {row}"), CollectionOrdering.Matching);
        }
    }

    [Test]
    public async Task ACaption_AndPositionedText_HaveNotesToo()
    {
        const string Pixel = "data:image/png;base64,iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==";
        var report = await Layout(FrontMatter() + $":::paragraph left=1 top=1 width=5\nBox[^b]\n:::\n\n![Dot]({Pixel} \"A dot\")\n\nText[^a].\n\n[^a]: note a\n[^b]: note b\n");

        await Assert.That(Notes(report.Pages[0]).Select(note => note.Text)).IsEquivalentTo(["1. note b", "2. note a"], CollectionOrdering.Matching);
    }

    /// <summary>Every body height from 3 to 9 cm, with notes of one to many lines: the properties that must always hold.</summary>
    [Test]
    public async Task AtEveryPageHeight_NothingOverlaps_AndEveryNotePrintsOnceFromItsReferencesPage()
    {
        var body = new StringBuilder();
        var notes = new StringBuilder();
        for (var number = 1; number <= 14; number++)
        {
            if (number % 5 == 0)
            {
                body.Append(CultureInfo.InvariantCulture, $"## Heading {number}\n\n");
            }

            var words = string.Join(' ', Enumerable.Repeat("words", number * 7 % 23));
            body.Append(CultureInfo.InvariantCulture, $"{(number % 4 == 0 ? "> " : number % 3 == 0 ? "- " : "")}Paragraph {number} {words} ref{number}[^n{number}] {words}.\n\n");
            notes.Append(CultureInfo.InvariantCulture, $"[^n{number}]: note{number} {string.Join(' ', Enumerable.Repeat("text", number * 11 % 47))} end{number}\n");
        }

        for (var height = 3d; height <= 9; height += 0.25)
        {
            var report = await Layout(FrontMatter(height, "styles:\n  quote: { background: \"#EEEEEE\", padding: 0.2 }\n") + body + "\n" + notes);
            var label = string.Create(CultureInfo.InvariantCulture, $"body of {height} cm");
            foreach (var page in report.Pages)
            {
                var top = Notes(page).Select(note => note.Box.Y).DefaultIfEmpty((height + 2) * 72 / 2.54).Min();
                await Assert.That(Body(page).Select(block => block.Box.Y + block.Box.Height).DefaultIfEmpty(0).Max()).IsLessThanOrEqualTo(top + Tolerance).Because(label);
                await Assert.That(Notes(page).Select(note => note.Box.Y + note.Box.Height).DefaultIfEmpty(0).Max()).IsLessThanOrEqualTo(((height + 2) * 72 / 2.54) + Tolerance).Because(label);
            }

            for (var number = 1; number <= 14; number++)
            {
                int PageOf(string word, bool note) => report.Pages.Single(page => (note ? Notes(page) : Body(page))
                    .Any(block => block.Text.Split(' ', '\n').Any(text => text == word))).Number;
                await Assert.That(PageOf($"note{number}", note: true)).IsEqualTo(PageOf($"ref{number}{number}", note: false)).Because($"{label}, note {number}");
                await Assert.That(PageOf($"end{number}", note: true)).IsGreaterThanOrEqualTo(PageOf($"note{number}", note: true)).Because($"{label}, note {number}");
            }
        }
    }

    [Test]
    public async Task References_LinkToTheirNote_AndTaggedNotesAreAList()
    {
        const string Template = "---\npage:\n  footnotes: page\ntagged: true\n---\nText[^a].\n\n:::pageBreak\n:::\n\nAgain[^a].\n\n[^a]: note\n";
        using var document = PdfDocument.Open(DocumentTemplate.Parse(Template).Render(new { }));

        await Assert.That(document.GetPage(1).Text).Contains("note");
        await Assert.That(document.GetPage(2).Text).Contains("1.1.note").Because("the note prints again with its number, and its reference links to it");
        foreach (var page in document.GetPages())
        {
            var link = page.GetAnnotations().Single();
            await Assert.That(((GoToAction)link.Action!).Destination.PageNumber).IsEqualTo(page.Number);
        }
    }

    [Test]
    public async Task ANoteReferredToTwiceOnAPage_PrintsOnceThere()
    {
        var report = await Layout(FrontMatter() + "One[^a].\n\nTwo[^a].\n\n:::pageBreak\n:::\n\nThree[^b], four[^a], five[^a].\n\n[^a]: note a\n[^b]: note b\n");

        await Assert.That(report.Pages.Select(page => string.Join('|', Notes(page).Select(note => note.Text))))
            .IsEquivalentTo(["1. note a", "2. note b|1. note a"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task ANoteThatContinuesOnAPage_DoesNotStartAgainThere()
    {
        var words = string.Join(' ', Enumerable.Range(1, 110).Select(number => "w" + number.ToString(CultureInfo.InvariantCulture)));
        var report = await Layout(FrontMatter(4) + "One[^a].\n\nTwo[^a].\n\n[^a]: " + words + "\n");

        await Assert.That(report.Pages.Count).IsGreaterThan(1);
        await Assert.That(report.Pages.SelectMany(Notes).Count(note => note.Text.StartsWith("1. ", StringComparison.Ordinal))).IsEqualTo(1);
    }

    [Test]
    public async Task Rendering_IsDeterministic()
    {
        var template = DocumentTemplate.Parse(FrontMatter() + "Text[^a].\n\n[^a]: note\n");

        await Assert.That(template.Render(new { }).AsSpan().SequenceEqual(template.Render(new { }))).IsTrue();
    }

    // --- Page notes beside endnotes (openspec marked-footnotes) ----------------------------------------------------

    private static string Marked(string more = "", string value = "marked") => FrontMatter(more: more).Replace("footnotes: page", $"footnotes: {value}", StringComparison.Ordinal);

    private static string[] EndNotes(LayoutReport report) =>
        [.. report.Pages.SelectMany(page => page.Blocks).Where(block => block.Kind == LayoutBlockKind.ListItem).Select(block => block.Text)];

    [Test]
    public async Task MarkedNotes_PrintOnTheirPage_AndTheOthersAreNumberedEndnotes()
    {
        var report = await Layout(Marked() + "One[^a], wow![^*b] and two[^c][^*d].\n\n:::footnotes\n:::\n\nThree[^e], one[^*b].\n\n" +
            "[^a]: note a\n[^*b]: note b\n[^c]: note c\n[^*d]: note d\n[^e]: note e\n[^*f]: never\n");

        await Assert.That(Body(report.Pages[0]).First().Text).IsEqualTo("One1, wow!* and two2,**.");
        await Assert.That(Notes(report.Pages.Single()).Select(note => note.Text)).IsEquivalentTo(["* note b", "** note d"], CollectionOrdering.Matching);
        await Assert.That(EndNotes(report)).IsEquivalentTo(["1. note a", "2. note c", "3. note e"], CollectionOrdering.Matching);

        // An asterisk is small and raised by itself; a number is made so.
        var runs = Body(report.Pages[0]).First().Runs;
        await Assert.That(runs.Single(run => run.Text == "*").FontSize).IsEqualTo(10).Within(Tolerance);
        await Assert.That(runs.Single(run => run.Text == "**").FontSize).IsEqualTo(10).Within(Tolerance).Because("it follows a number and a comma");
        await Assert.That(runs.Single(run => run.Text == "1").FontSize).IsEqualTo(6.5).Within(Tolerance);
    }

    [Test]
    public async Task Marks_StartAgainOnEveryPage_AndANoteHasOneMarkOnAPage()
    {
        const string Break = "\n\n:::pageBreak\n:::\n\n";
        var report = await Layout(Marked() + "One[^*a], two[^*b], one[^*A]." + Break + "Two[^*b]." + Break + "Three[^*c], one[^*a].\n\n[^*a]: a\n[^*b]: b\n[^*c]: c\n");

        await Assert.That(report.Pages.Select(page => string.Join('|', Notes(page).Select(note => note.Text))))
            .IsEquivalentTo(["* a|** b", "* b", "* c|** a"], CollectionOrdering.Matching);
        await Assert.That(report.Pages.Select(page => Body(page).First().Text))
            .IsEquivalentTo(["One*, two**, one*.", "Two*.", "Three*, one**."], CollectionOrdering.Matching);
    }

    [Test]
    public async Task TheMarkOfARepeatedHeaderRow_IsNotUsedForAnotherNote()
    {
        var rows = string.Concat(Enumerable.Range(1, 30).Select(row => $"| x{(row % 2 == 0 ? "[^*b]" : string.Empty)} |\n"));
        var report = await Layout(Marked() + "| A[^*h] |\n|---|\n" + rows + "\n[^*h]: head\n[^*b]: b\n");

        await Assert.That(report.Pages.Select(page => string.Join('|', Notes(page).Select(note => note.Text))))
            .IsEquivalentTo(["* head|** b", "** b", "** b"], CollectionOrdering.Matching).Because("the header prints its * on every page");
    }

    [Test]
    public async Task Marks_AlwaysMatchTheNotesOnTheirPage_WhereverTheLinesBreak()
    {
        // Notes with their name as text, so a reference names its note, on pages of many widths: a mark then often moves a line to another page.
        string[] names = [.. Enumerable.Range(0, 24).Select(number => $"n{(char)('a' + number)}")];
        var body = string.Join(' ', Enumerable.Range(0, 240).Select(number => number % 5 == 0 ? $"{names[number * 7 / 5 % 24]}[^*{names[number * 7 / 5 % 24]}]" : "word"));
        var definitions = string.Concat(names.Select(name => $"[^*{name}]: {name}\n"));
        var several = 0;
        for (var width = 60; width < 100; width++)
        {
            var frontMatter = $"---\npage:\n  width: {(width / 10.0).ToString(CultureInfo.InvariantCulture)}\n  height: 7\n  margins: 1\n  footnotes: marked\n---\n";
            var report = await Layout(frontMatter + body + "\n\n" + definitions);
            foreach (var page in report.Pages)
            {
                var notes = Notes(page).Select(note => note.Text.Split(' ')).ToDictionary(parts => parts[1], parts => parts[0]);
                await Assert.That(notes.Values.Distinct().Count()).IsEqualTo(notes.Count).Because($"width {width}, page {page.Number}");
                foreach (var word in Body(page).SelectMany(block => block.Text.Split([' ', '\n'])).Where(word => word.Contains('*')))
                {
                    var name = word.TrimEnd('*');
                    if (notes.TryGetValue(name, out var mark))
                    {
                        await Assert.That(word).IsEqualTo(name + mark).Because($"width {width}, page {page.Number}");
                    }
                }

                several += notes.Count > 1 ? 1 : 0;
            }
        }

        await Assert.That(several).IsGreaterThan(40);
    }

    [Test]
    public async Task Next_WithKeep_NeverShortensAMark_AndKeepsMarksApart()
    {
        var labels = new Dictionary<string, string> { ["1"] = "a", ["2"] = "b", ["3"] = "c", ["4"] = "b" };
        var current = new Dictionary<string, int> { ["1"] = 1, ["2"] = 2, ["3"] = 1, ["4"] = 1 };
        (int, string)[] placed = [(1, "1"), (2, "2"), (2, "3"), (3, "4")];

        var free = NoteMarks.Next(placed, labels, current, keep: false);
        var kept = NoteMarks.Next(placed, labels, current, keep: true);

        await Assert.That(free.OrderBy(mark => mark.Key).Select(mark => mark.Value)).IsEquivalentTo([1, 1, 2, 1], CollectionOrdering.Matching);
        await Assert.That(kept.OrderBy(mark => mark.Key).Select(mark => mark.Value)).IsEquivalentTo([1, 2, 1, 1], CollectionOrdering.Matching);
    }

    [Test]
    public async Task Next_ANoteThatStartsOnTheNextPage_KeepsItsMarkThere()
    {
        var labels = new Dictionary<string, string> { ["1"] = "a", ["2"] = "b" };
        var next = NoteMarks.Next([(1, "1"), (2, "1"), (2, "2")], labels, new Dictionary<string, int> { ["1"] = 1, ["2"] = 1 }, keep: false);

        await Assert.That(next["1"]).IsEqualTo(1);
        await Assert.That(next["2"]).IsEqualTo(2);
    }

    [Test]
    public async Task APageNote_CanReferToEndnotes_NumberedWhereTheTextRefersToIt()
    {
        var report = await Layout(Marked() + "One[^*a], two[^c], again[^*a].\n\n[^*a]: remark[^b][^c]\n[^b]: source b\n[^c]: source c\n");

        await Assert.That(Body(report.Pages[0]).First().Text).IsEqualTo("One*, two2, again*.");
        await Assert.That(Notes(report.Pages.Single()).Select(note => note.Text)).IsEquivalentTo(["* remark1,2"], CollectionOrdering.Matching);
        await Assert.That(EndNotes(report)).IsEquivalentTo(["1. source b", "2. source c"], CollectionOrdering.Matching);
    }

    [Test]
    [Arguments("marked", "[^*a]: a[^*b]\n[^*b]: b\n")]
    [Arguments("marked", "[^*a]: a\n[^*b]: b\n[^c]: c[^*a]\n")]
    [Arguments("marked", "[^*a]: a\n[^*b]: b\n[^c]: c[^d]\n[^d]: d\n")]
    [Arguments("page", "[^*a]: a[^c]\n[^c]: c\n")]
    [Arguments("end", "[^*a]: a[^c]\n[^c]: c\n")]
    public async Task AnyOtherReferenceFromANote_Fails(string value, string notes)
    {
        var error = Assert.ThrowsExactly<DocumentTemplateException>(() => DocumentTemplate.Parse(Marked(value: value) + "Text[^*a].\n\n" + notes));

        await Assert.That(error.Message).Contains("A footnote can't refer to another footnote");
        await Assert.That(error.Line).IsNotNull();
    }

    [Test]
    [Arguments("page", "1. a|2. b")]
    [Arguments("end", "")]
    public async Task ALabelWithAnAsterisk_IsAnOrdinaryNote_WithTheOtherValues(string value, string onThePage)
    {
        var report = await Layout(Marked(value: value) + "One[^*a], two[^b].\n\n[^*a]: a\n[^b]: b\n");

        await Assert.That(string.Join('|', report.Pages.SelectMany(Notes).Select(note => note.Text))).IsEqualTo(onThePage);
        await Assert.That(Body(report.Pages[0]).First().Text).IsEqualTo("One1, two2.");
    }

    [Test]
    public async Task ALongMarkedNote_ContinuesOnTheNextPage_AndTheEndnoteStaysInTheText()
    {
        string[] words = [.. Enumerable.Range(1, 110).Select(number => "w" + number.ToString(CultureInfo.InvariantCulture))];
        var report = await Layout(FrontMatter(4).Replace("footnotes: page", "footnotes: marked", StringComparison.Ordinal) +
            "One[^*a], two[^b].\n\n[^*a]: " + string.Join(' ', words) + "\n[^b]: source\n");

        var parts = report.Pages.SelectMany(Notes).Select(note => note.Text).ToArray();
        await Assert.That(report.Pages.Count(page => Notes(page).Any())).IsGreaterThan(1);
        await Assert.That(string.Join(' ', parts).Split([' ', '\n'], StringSplitOptions.RemoveEmptyEntries)).IsEquivalentTo(["*", .. words], CollectionOrdering.Matching);
        await Assert.That(EndNotes(report)).IsEquivalentTo(["1. source"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task MarkedNotes_LinkToTheNoteOnTheirPage_AndLinksInThemWork()
    {
        var template = Marked("styles:\n  h2: { pageBreakBefore: true }\n") +
            "## One\n\nText[^*a].\n\n## Two\n\nAgain[^*a].\n\n[^*a]: see [two](#two)\n";
        using var document = PdfDocument.Open(DocumentTemplate.Parse(template).Render(new { }));

        foreach (var page in document.GetPages())
        {
            var targets = page.GetAnnotations().Select(link => ((GoToAction)link.Action!).Destination.PageNumber).Order();
            await Assert.That(targets).IsEquivalentTo(new[] { page.Number, 2 }.Order(), CollectionOrdering.Matching);
        }
    }

    [Test]
    public async Task AnExclamationMark_BeforeAReference_IsText_ButAnImageStaysOne()
    {
        var report = await Layout("Wow![^a] and ![^b].\n\n[^a]: note\n");
        var image = await Assert.That(async () => await Layout("![^a](missing.png)\n\nText[^a].\n\n[^a]: note\n")).ThrowsExactly<DocumentTemplateException>();

        await Assert.That(report.Pages[0].Blocks[0].Text).IsEqualTo("Wow!1 and ![^b].");
        await Assert.That(image!.Message).Contains("missing.png");
    }

    // --- Settings ------------------------------------------------------------------------------------------------

    [Test]
    public async Task FootnoteStyle_SetsNotesAndTheirNumbers_AlsoOfEndnotes()
    {
        const string Style = "styles:\n  footnote: { fontSize: 7, color: \"#336699\" }\n";
        var atBottom = await Layout(FrontMatter(more: Style) + "Text[^a].\n\n[^a]: note\n");
        var endnotes = await Layout($"---\n{Style}---\nText[^a].\n\n[^a]: note\n");
        var plain = await Layout("Text[^a].\n\n[^a]: note\n");

        await Assert.That(Notes(atBottom.Pages[0]).Single().Runs).DoesNotContain(run => Math.Abs(run.FontSize - 7) > Tolerance);
        await Assert.That(endnotes.Pages[0].Blocks.Single(block => block.Kind == LayoutBlockKind.ListItem).Runs).DoesNotContain(run => Math.Abs(run.FontSize - 7) > Tolerance);
        await Assert.That(plain.Pages[0].Blocks.Single(block => block.Kind == LayoutBlockKind.ListItem).Runs[^1].FontSize)
            .IsEqualTo(plain.Pages[0].Blocks[0].Runs[0].FontSize);
    }

    [Test]
    public async Task FootnotesDirective_WithPageFootnotes_Fails()
    {
        var error = Assert.ThrowsExactly<DocumentTemplateException>(() => DocumentTemplate.Parse("---\npage:\n  footnotes: page\n---\nText[^a].\n\n:::footnotes\n:::\n\n[^a]: note\n"));

        await Assert.That(error.Message).Contains("page.footnotes");
        await Assert.That(error.Line).IsEqualTo(7);
    }

    [Test]
    public async Task ANote_WithACharacterOutsideWinAnsi_FailsAtItsLine()
    {
        var error = Assert.ThrowsExactly<DocumentTemplateException>(() => DocumentTemplate.Parse("---\npage:\n  footnotes: page\n---\nText[^a].\n\n[^a]: CO₂\n").Render(new { }));

        await Assert.That(error.Line).IsEqualTo(7);
    }
}
