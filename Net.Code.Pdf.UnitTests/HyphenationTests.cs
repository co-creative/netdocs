using System.Globalization;
using Net.Code.Pdf.Templating;
using Net.Code.Pdf.Templating.Abstractions;
using Net.Code.Pdf.Templating.Assets;
using Net.Code.Pdf.Templating.Rendering.Fonts;
using Net.Code.Pdf.Templating.Rendering.Hyphenation;
using Net.Code.Pdf.Templating.Rendering.Layout;
using Net.Code.Pdf.Templating.Services;

namespace Net.Code.Pdf.UnitTests;

/// <summary>Automatic hyphenation (issue #4, openspec add-hyphenation): break points, line breaking and settings.</summary>
public sealed class HyphenationTests
{
    private const string Dutch =
        "De verantwoordelijkheid van de onderneming voor milieuvriendelijke verpakkingen en arbeidsomstandigheden " +
        "wordt vastgelegd in de overeenkomst tussen vertegenwoordigers van werknemers en werkgeversorganisaties.";

    private static string Hyphenated(string language, string text)
    {
        var hyphenator = HyphenationLanguages.For(language, heading: false, theme: null, CultureInfo.InvariantCulture)!;
        foreach (var point in hyphenator.BreakPoints(text).Reverse())
        {
            text = text.Insert(point, "|");
        }

        return text;
    }

    // The text of every line of the paragraphs (or headings) of a narrow column, 5 cm wide on a page of 21 cm.
    private static async Task<string[]> Lines(string body, string frontMatter, object? data = null, RenderSettings? settings = null)
    {
        var report = await Report(body, frontMatter, data, settings);
        return report.Pages
            .SelectMany(page => page.Blocks)
            .Where(block => block.Line is not null)
            .SelectMany(block => block.Text.Split('\n'))
            .Select(line => line.TrimEnd())
            .ToArray();
    }

    private static Task<LayoutReport> Report(string body, string frontMatter, object? data = null, RenderSettings? settings = null) =>
        DocumentTemplate
            .Parse($"---\n{frontMatter}\npage:\n  marginsCm: [2, 2, 2, 14]\n---\n{body}", new TemplateOptions { Name = "t.md" })
            .LayoutAsync(data ?? new { }, settings, TestContext.Current!.Execution.CancellationToken);

    // --- Break points --------------------------------------------------------------------------------------------

    [Test]
    [Arguments("nl", "verantwoordelijkheid", "ver|ant|woor|de|lijk|heid")]
    [Arguments("nl", "waterstaatsingenieur", "water|staats|in|ge|ni|eur")]
    [Arguments("nl", "IJslander", "IJs|lan|der")]
    [Arguments("fr", "développement", "déve|lop|pe|ment")]
    [Arguments("de", "Geschwindigkeit", "Geschwin|dig|keit")]
    [Arguments("de", "Straßenbahn", "Stra|ßen|bahn")]
    [Arguments("en-US", "hyphenation", "hyphen|ation")]
    [Arguments("en-US", "associate", "asso|ciate")]
    public async Task BreakPoints_FollowTheLanguage(string language, string word, string expected)
    {
        await Assert.That(Hyphenated(language, word)).IsEqualTo(expected);
    }

    [Test]
    public async Task BreakPoints_BritishAndAmericanEnglish_UseTheirOwnPatterns()
    {
        await Assert.That(HyphenationLanguages.PatternsOf("en-GB")).IsEqualTo("en-gb");
        await Assert.That(HyphenationLanguages.PatternsOf("en-IE")).IsEqualTo("en-gb");
        await Assert.That(HyphenationLanguages.PatternsOf("en-US")).IsEqualTo("en-us");
        await Assert.That(HyphenationLanguages.PatternsOf("en")).IsEqualTo("en-us");
        await Assert.That(HyphenationLanguages.PatternsOf("de-AT")).IsEqualTo("de-1996");
        await Assert.That(HyphenationLanguages.PatternsOf("es")).IsNull();
        await Assert.That(HyphenationLanguages.PatternsOf("")).IsNull();
        await Assert.That(Hyphenated("en-GB", "photography")).IsNotEqualTo(Hyphenated("en-US", "photography"));
    }

    [Test]
    public async Task BreakPoints_SkipPunctuationAroundAWord_AndSplitAtApostrophesAndHyphens()
    {
        await Assert.That(Hyphenated("nl", "(verpakkingen),")).IsEqualTo("(ver|pak|kin|gen),");
        await Assert.That(Hyphenated("nl", "btw-aangiften")).IsEqualTo("btw-aan|gif|ten");
        await Assert.That(Hyphenated("fr", "l’économie")).StartsWith("l’éco|");
    }

    [Test]
    [Arguments("www.voorbeeldwebsite.be")]
    [Arguments("info@voorbeeldbedrijf")]
    [Arguments("werknemers/werkgevers")]
    [Arguments("artikel12bepaling")]
    [Arguments("BELASTINGDIENST")]
    [Arguments("JavaScriptbibliotheek")]
    [Arguments("ver\u00ADantwoordelijkheid")]
    [Arguments("maar")]
    [Arguments("12345678")]
    [Arguments("")]
    public async Task BreakPoints_OfAnythingButAPlainWord_AreNone(string text)
    {
        await Assert.That(Hyphenated("nl", text)).IsEqualTo(text);
    }

    [Test]
    public async Task BreakPoints_KeepThreeLettersBeforeAndAfter_AlsoInExceptions()
    {
        var hyphenator = new Hyphenator(new StringReader("% comment\n1a1\n=b-cdefg-hi-jkl\n"));

        await Assert.That(hyphenator.BreakPoints("aaaaaa")).IsEquivalentTo([3]);
        await Assert.That(hyphenator.BreakPoints("Bcdefghijkl")).IsEquivalentTo([6, 8]);
    }

    // --- Line breaking -------------------------------------------------------------------------------------------

    [Test]
    public async Task Theme_HyphenatesParagraphsInTheLanguageOfTheCulture()
    {
        var plain = await Lines(Dutch, "culture: nl-BE");
        var hyphenated = await Lines(Dutch, "culture: nl-BE\ntheme:\n  hyphenate: true");

        await Assert.That(plain).DoesNotContain(line => line.EndsWith('-'));
        await Assert.That(hyphenated).Contains(line => line.EndsWith('-'));
        await Assert.That(hyphenated.Length).IsLessThan(plain.Length);
        await Assert.That(string.Join(' ', hyphenated).Replace("- ", "", StringComparison.Ordinal)).IsEqualTo(Dutch);
    }

    [Test]
    public async Task Culture_OfTheRenderSettings_GivesTheLanguage()
    {
        const string FrontMatter = "theme:\n  hyphenate: true";
        var fromSettings = await Lines(Dutch, FrontMatter, settings: new RenderSettings { Culture = CultureInfo.GetCultureInfo("nl-BE") });

        await Assert.That(fromSettings).IsEquivalentTo(await Lines(Dutch, "theme:\n  hyphenate: nl"), TUnit.Assertions.Enums.CollectionOrdering.Matching);
    }

    [Test]
    public async Task NoMoreThanThreeLinesInARow_EndInAnAutomaticHyphen()
    {
        // Lines of ten characters: 'aa', then words of nine letters that only fit in part.
        var hyphenator = new Hyphenator(new StringReader("1a1\n"));
        var text = "aa " + string.Join(' ', Enumerable.Repeat("aaaaaaaaa", 12));
        var lines = TextLayouter.Layout(
            [new StyledText(text, FontStyle.Regular)], _ => new FixedFont(), 10, 50, TextAlignment.Left, hyphenator: hyphenator);
        var ends = string.Concat(lines.Select(line => string.Concat(line.Segments.Select(segment => segment.Text)).EndsWith('-') ? '-' : '.'));

        await Assert.That(ends).Contains("---.");
        await Assert.That(ends).DoesNotContain("----");
        await Assert.That(lines).DoesNotContain(line => line.Overflow);
    }

    [Test]
    public async Task AWordWiderThanItsLine_KeepsBreakingAtHyphens()
    {
        var hyphenator = new Hyphenator(new StringReader("1a1\n"));
        var lines = TextLayouter.Layout(
            [new StyledText(new string('a', 60), FontStyle.Regular)], _ => new FixedFont(), 10, 50, TextAlignment.Left, hyphenator: hyphenator);

        await Assert.That(lines.Count).IsGreaterThan(5);
        await Assert.That(lines.SkipLast(1)).DoesNotContain(line => !line.Segments[^1].Text.EndsWith('-'));
        await Assert.That(lines).DoesNotContain(line => line.Overflow);
    }

    [Test]
    public async Task TheLastWord_MovesWholeToTheLastLine()
    {
        var hyphenator = new Hyphenator(new StringReader("1a1\n"));
        string[] Broken(string text) => TextLayouter
            .Layout([new StyledText(text, FontStyle.Regular)], _ => new FixedFont(), 10, 50, TextAlignment.Left, hyphenator: hyphenator)
            .Select(line => string.Concat(line.Segments.Select(segment => segment.Text)).TrimEnd())
            .ToArray();

        await Assert.That(Broken("aa aaaaaaaaa")).IsEquivalentTo(["aa", "aaaaaaaaa"], TUnit.Assertions.Enums.CollectionOrdering.Matching);
        await Assert.That(Broken("aa aaaaaaaaa\naa")).IsEquivalentTo(["aa", "aaaaaaaaa", "aa"], TUnit.Assertions.Enums.CollectionOrdering.Matching);
        await Assert.That(Broken("aa aaaaaaaaa aa")).IsEquivalentTo(["aa aaaaaa-", "aaa aa"], TUnit.Assertions.Enums.CollectionOrdering.Matching);
    }

    [Test]
    public async Task AWordAcrossStyles_BreaksInItsOwnFaces_AndCodeStaysWhole()
    {
        var styled = await Lines("De grote **verantwoorde**lijkheidsverdeling", "theme:\n  hyphenate: nl\n  fontSize: 14");
        var code = await Lines("De heel grote `verantwoordelijkheid`", "theme:\n  hyphenate: nl\n  fontSize: 14");

        await Assert.That(styled).Contains(line => line.EndsWith('-'));
        await Assert.That(string.Join(' ', styled).Replace("- ", "", StringComparison.Ordinal)).IsEqualTo("De grote verantwoordelijkheidsverdeling");
        await Assert.That(code).DoesNotContain(line => line.EndsWith('-'));
    }

    [Test]
    public async Task AValue_KeepsItsDataPath_WithoutTheHyphen()
    {
        var report = await Report("{{ text }}", "theme:\n  hyphenate: nl", new { text = Dutch });

        var runs = report.Pages[0].Blocks.Single(block => block.Kind == LayoutBlockKind.Paragraph).Runs;
        await Assert.That(runs).Contains(run => run.Text.EndsWith('-'));
        foreach (var run in runs)
        {
            var segment = await Assert.That(run.Segments).HasSingleItem();
            await Assert.That((segment.DataPath, segment.Offset)).IsEqualTo(("text", 0));
            await Assert.That(segment.Length).IsEqualTo(run.Text.EndsWith('-') ? run.Text.Length - 1 : run.Text.Length);
        }
    }

    // --- Settings ------------------------------------------------------------------------------------------------

    [Test]
    public async Task Headings_AreHyphenatedOnlyByTheirOwnStyle()
    {
        const string Body = "# De arbeidsomstandighedenwetgeving verantwoordelijkheidsverdeling";
        const string Theme = "theme:\n  hyphenate: nl\n  fontSize: 8";

        await Assert.That(await Lines(Body, Theme + "\nstyles:\n  h1: { fontSize: 9 }")).DoesNotContain(line => line.EndsWith('-'));
        await Assert.That(await Lines(Body, Theme + "\nstyles:\n  h1: { fontSize: 9, hyphenate: true }")).Contains(line => line.EndsWith('-'));
    }

    [Test]
    public async Task AStyle_WinsOverTheTheme()
    {
        await Assert.That(await Lines("> " + Dutch, "theme:\n  hyphenate: nl")).Contains(line => line.EndsWith('-'));
        await Assert.That(await Lines("> " + Dutch, "theme:\n  hyphenate: nl\nstyles:\n  quote: { hyphenate: false }")).DoesNotContain(line => line.EndsWith('-'));
        await Assert.That(await Lines("- " + Dutch, "styles:\n  list: { hyphenate: nl }")).Contains(line => line.EndsWith('-'));
    }

    [Test]
    public async Task TableCells_StayWhole()
    {
        var lines = await Lines($"| Tekst |\n|---|\n| {Dutch} |", "theme:\n  hyphenate: nl");

        await Assert.That(lines).DoesNotContain(line => line.EndsWith('-'));
    }

    [Test]
    [Arguments("theme:\n  hyphenate: es", "theme.hyphenate", 3)]
    [Arguments("styles:\n  quote:\n    hyphenate: yes", "styles.quote.hyphenate", 4)]
    [Arguments("culture: es-ES\ntheme:\n  hyphenate: true", "theme.hyphenate", 4)]
    public async Task ALanguageWithoutPatterns_FailsParsing_NamingTheKeyAndTheLanguages(string frontMatter, string key, int line)
    {
        var error = await Assert.That(() => DocumentTemplate.Parse($"---\n{frontMatter}\n---\nTekst")).Throws<DocumentTemplateException>();

        await Assert.That(error!.Message).Contains(key).And.Contains("nl, fr, de, en-US, en-GB");
        await Assert.That(error.Line).IsEqualTo(line);
    }

    [Test]
    public async Task True_WithoutACulture_FailsRenderingWithTheRemedy()
    {
        var error = await Assert.That(async () => await Lines(Dutch, "theme:\n  hyphenate: true")).Throws<DocumentTemplateException>();

        await Assert.That(error!.Message).Contains("theme.hyphenate").And.Contains("no culture is set");
        await Assert.That(error.Line).IsEqualTo(3);
    }

    [Test]
    public async Task ABrandFile_SetsIt_AndTheTemplateReplacesIt()
    {
        var assets = new InMemoryAssetProvider(new Dictionary<string, byte[]> { ["acme.yml"] = "theme:\n  hyphenate: nl\n"u8.ToArray() });
        Dictionary<string, LookValue> Look(string theme) => EffectiveLook
            .Of(new MarkdownTemplateDocumentCompiler($"---\nbrand: acme.yml\n{theme}---\nTekst", "t.md", assets).Definition)
            .ToDictionary(value => value.Key);

        await Assert.That((Look("")["theme.hyphenate"].Value, Look("")["theme.hyphenate"].Source)).IsEqualTo(("nl", LookSource.Brand));
        await Assert.That(Look("theme:\n  hyphenate: false\n")["theme.hyphenate"].Value).IsEqualTo("false");
    }

    // Every character is half the font size wide and every line exactly the font size high.
    private sealed class FixedFont : IFontMetrics
    {
        public string DisplayName => "Fixed";

        public double Ascent => 0.8;

        public double Descent => -0.2;

        public double LineGap => 0;

        public bool CanRender(int codePoint) => true;

        public double GetAdvanceWidth(int codePoint) => 0.5;
    }
}
