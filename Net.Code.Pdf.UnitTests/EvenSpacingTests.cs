using Net.Code.Pdf.Templating;
using Net.Code.Pdf.Templating.Rendering.Fonts;
using Net.Code.Pdf.Templating.Rendering.Hyphenation;
using Net.Code.Pdf.Templating.Rendering.Layout;

namespace Net.Code.Pdf.UnitTests;

/// <summary>Line breaks chosen together for even spaces in justified text (openspec even-justified-text).</summary>
public sealed class EvenSpacingTests
{
    private const char SoftHyphen = '\u00AD';
    private const double FontSize = 10;
    private const double HyphenCost = 2.5 * 2.5;

    private static readonly IFontMetrics Font = new StandardFontMetrics(StandardFont.TimesRoman);

    private static string[] Break(string text, double width, bool even, double indent = 0, Hyphenator? hyphenator = null) =>
        [.. TextLayouter.Layout([new StyledText(text, FontStyle.Regular)], _ => Font, FontSize, width, TextAlignment.Justify, indent, null, hyphenator, even)
            .Select(line => string.Concat(line.Segments.Select(segment => segment.Text)).TrimEnd())];

    private static double Cost(string line, double width, bool last)
    {
        var stretch = last ? 0 : Math.Max(0, width - Font.MeasureWidth(line, FontSize)) / Math.Max(1, line.Count(c => c == ' '));
        return (stretch * stretch) + (!last && line.EndsWith('-') ? HyphenCost : 0);
    }

    private static double Cost(string[] lines, double width, double indent) =>
        lines.Select((line, index) => Cost(line, index == 0 ? width - indent : width, index == lines.Length - 1)).Sum();

    // Every way to break the text, one by one: the smallest cost there is.
    private static double Cheapest(string text, double width, double indent, bool first = true)
    {
        var available = first ? width - indent : width;
        var whole = text.Replace(SoftHyphen.ToString(), string.Empty, StringComparison.Ordinal);
        var best = Font.MeasureWidth(whole, FontSize) <= available + 1e-6 ? 0 : double.PositiveInfinity;
        for (var index = 1; index < text.Length; index++)
        {
            if (text[index] is not (' ' or SoftHyphen))
            {
                continue;
            }

            var line = text[..index].Replace(SoftHyphen.ToString(), string.Empty, StringComparison.Ordinal) + (text[index] == SoftHyphen ? "-" : string.Empty);
            if (Font.MeasureWidth(line, FontSize) > available + 1e-6)
            {
                continue;
            }

            best = Math.Min(best, Cost(line, available, last: false) + Cheapest(text[(index + 1)..], width, indent, first: false));
        }

        return best;
    }

    private static string RandomText(Random random, int words, bool softHyphens) => string.Join(' ', Enumerable.Range(0, words).Select(_ =>
    {
        var word = new string([.. Enumerable.Range(0, random.Next(1, 10)).Select(_ => (char)random.Next('a', 'z' + 1))]);
        return softHyphens && word.Length > 5 ? word.Insert(3, SoftHyphen.ToString()) : word;
    }));

    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task TheBreaks_AreTheCheapestThereAre(bool softHyphens)
    {
        var random = new Random(42);
        var better = 0;
        for (var i = 0; i < 200; i++)
        {
            var text = RandomText(random, random.Next(5, 11), softHyphens);
            var width = random.Next(80, 110);
            var indent = i % 3 == 0 ? 12 : 0;

            var even = Break(text, width, even: true, indent);

            await Assert.That(Cost(even, width, indent)).IsEqualTo(Cheapest(text, width, indent)).Within(1e-6).Because($"'{text}' at {width}");
            await Assert.That(Joined(even)).IsEqualTo(text.Replace(SoftHyphen.ToString(), string.Empty, StringComparison.Ordinal).Replace(" ", string.Empty, StringComparison.Ordinal));
            better += Cost(even, width, indent) < Cost(Break(text, width, even: false, indent), width, indent) - 1e-6 ? 1 : 0;
        }

        // Filling line by line isn't always the best.
        await Assert.That(better > 0).IsTrue();
    }

    private static string Joined(string[] lines) => string.Concat(lines.Select(line => line.TrimEnd('-'))).Replace(" ", string.Empty, StringComparison.Ordinal);

    [Test]
    public async Task AWideGap_IsSpreadOut()
    {
        // Filled line by line, "a" stays on the first line and the second is one word with a wide gap after it.
        const string text = "aaaa bbbb a cccc dddddddd e";
        var width = Font.MeasureWidth("cccc dddddddd", FontSize) - 1;

        await Assert.That(string.Join('|', Break(text, width, even: false))).IsEqualTo("aaaa bbbb a|cccc|dddddddd e");
        await Assert.That(string.Join('|', Break(text, width, even: true))).IsEqualTo("aaaa bbbb|a cccc|dddddddd e");
    }

    [Test]
    public async Task AWordWiderThanTheLine_IsBrokenAsBefore()
    {
        const string text = "a few words and abcdefghijklmnopqrstuvwxyzabcdefghijkl and more words after it";

        await Assert.That(Break(text, 60, even: true)).IsEquivalentTo(Break(text, 60, even: false), CollectionOrdering.Matching);
    }

    [Test]
    public async Task AutomaticHyphens_KeepTheirRules()
    {
        var hyphenator = HyphenationLanguages.For("nl", heading: false, theme: null, System.Globalization.CultureInfo.InvariantCulture)!;
        const string text =
            "De verantwoordelijkheid van de onderneming voor milieuvriendelijke verpakkingen en arbeidsomstandigheden " +
            "wordt vastgelegd in de overeenkomst tussen vertegenwoordigers van werknemers en werkgeversorganisaties";
        for (var width = 100; width < 260; width += 5)
        {
            var lines = Break(text, width, even: true, hyphenator: hyphenator);

            await Assert.That(Joined(lines)).IsEqualTo(text.Replace(" ", string.Empty, StringComparison.Ordinal));
            await Assert.That(lines[^1]).EndsWith("werkgeversorganisaties", StringComparison.Ordinal);
            var inARow = 0;
            foreach (var line in lines)
            {
                inARow = line.EndsWith('-') ? inARow + 1 : 0;
                await Assert.That(inARow <= TextLayouter.MaximumHyphenatedLines).IsTrue();
            }
        }
    }

    [Test]
    [Arguments("theme:\n  evenSpacing: true\n", true)]
    [Arguments("", false)]
    [Arguments("theme:\n  evenSpacing: false\n", false)]
    [Arguments("theme:\n  evenSpacing: true\nstyles:\n  paragraph: { evenSpacing: false }\n", false)]
    [Arguments("styles:\n  paragraph: { evenSpacing: true }\n", true)]
    public async Task TheStyle_WinsOverTheTheme(string frontMatter, bool even)
    {
        const string body = "Notwithstanding the straightforward it takes a few more lines of plain text in a rather narrow column before the difference between filling every line as far as it goes and looking at all of them together really shows, because the first lines have to give up a word.";
        async Task<string> Lines(string matter) => string.Join('|', (await DocumentTemplate
            .Parse($"---\n{matter}page:\n  margins: [2, 13, 2, 2]\n---\n:::paragraph alignment=justify\n{body}\n:::\n")
            .LayoutAsync(new { }, cancellationToken: TestContext.Current!.Execution.CancellationToken)).Pages[0].Blocks.Select(block => block.Text));

        var filled = await Lines(string.Empty);
        var lines = await Lines(frontMatter);

        await Assert.That(lines == filled).IsEqualTo(!even);
    }

    [Test]
    public async Task AnotherValue_FailsNamingTheLine()
    {
        var exception = Assert.ThrowsExactly<DocumentTemplateException>(() => DocumentTemplate.Parse("---\ntheme:\n  evenSpacing: sometimes\n---\nText\n"));

        await Assert.That(exception.Line).IsEqualTo(3);
    }
}
