using Net.Code.Pdf.Templating;
using Net.Code.Pdf.Templating.Rendering.Fonts;

namespace Net.Code.Pdf.UnitTests;

/// <summary>
/// Scripts the layout can't set (openspec reject-complex-scripts) fail with the script, the field and the line, whatever
/// the font, instead of printing in the wrong order.
/// </summary>
public sealed class ComplexScriptTests
{
    private const string Plain = "Dear\n\n{{ name }}\n";

    // The synthetic font has the letters: the script fails, not a missing glyph.
    private static DocumentTemplate WithFont(string characters, string body = Plain, string theme = "")
    {
        var font = new SyntheticTrueTypeFont();
        foreach (var rune in (characters + " Dear-").EnumerateRunes().Distinct())
        {
            font.Map(rune.Value);
        }

        return DocumentTemplate.Parse(
            $"---\nfonts:\n  Test:\n    regular: test.ttf\ntheme:\n  fontName: Test\n  pageNumberText: \"\"\n{theme}---\n{body}",
            new TemplateOptions { Assets = new InMemoryAssetProvider(new Dictionary<string, byte[]> { ["test.ttf"] = font.Build() }) });
    }

    [Test]
    [Arguments("\u05E9\u05DC\u05D5\u05DD", "Hebrew")]
    [Arguments("\u0645\u0631\u062D\u0628\u0627", "Arabic")]
    [Arguments("\uFEF3", "Arabic")]
    [Arguments("\u0928\u092E", "Devanagari")]
    [Arguments("\u0E2A\u0E27", "Thai")]
    public async Task DeclaredFontWithTheLetters_FailsNamingTheScriptTheFieldAndTheLine(string text, string script)
    {
        var template = WithFont(text);

        var error = Assert.ThrowsExactly<DocumentTemplateException>(() => template.Render(new { name = text }));

        await Assert.That(error.Message).Contains($"in 'name' is {script} text, which isn't supported", StringComparison.Ordinal);
        await Assert.That(error.Message).DoesNotContain("no glyph", StringComparison.Ordinal);
        await Assert.That(error.Line).IsEqualTo(11);
    }

    [Test]
    public async Task StandardFont_FailsNamingTheScript_NotAFontToDeclare()
    {
        var template = DocumentTemplate.Parse(Plain);

        var error = Assert.ThrowsExactly<DocumentTemplateException>(() => template.Render(new { name = "\u05E9" }));

        await Assert.That(error.Message).Contains("is Hebrew text, which isn't supported", StringComparison.Ordinal);
        await Assert.That(error.Message).DoesNotContain("declare a font", StringComparison.Ordinal);
    }

    [Test]
    public async Task FallbackFontWithTheLetters_FailsToo()
    {
        var template = WithFont("\u05E9", theme: "  fallbackFonts: [Test]\n");

        var error = Assert.ThrowsExactly<DocumentTemplateException>(() => template.Render(new { name = "\u05E9" }));

        await Assert.That(error.Message).Contains("Hebrew", StringComparison.Ordinal);
    }

    [Test]
    [Arguments("\u0E3F")] // baht
    [Arguments("\u17DB")] // riel
    [Arguments("\u20AA")] // new shekel
    public async Task CurrencySign_IsFine(string sign)
    {
        await Assert.That(WithFont(sign).Render(new { name = sign })).IsNotEmpty();
    }

    [Test]
    [Arguments('a')]
    [Arguments('\u03A9')]
    [Arguments('\u0416')]
    [Arguments('\u5C71')]
    [Arguments('\uD55C')]
    [Arguments('\uFEFF')]
    public async Task OtherScripts_AreSupported(char character)
    {
        await Assert.That(ComplexScripts.NameOf(character)).IsNull();
    }
}
