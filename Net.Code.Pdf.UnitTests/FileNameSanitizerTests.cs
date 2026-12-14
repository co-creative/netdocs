using System.Text.Json;
using Net.Code.Pdf.IO;
using Net.Code.Pdf.Templating.IO;

namespace Net.Code.Pdf.UnitTests;

/// <summary>The output-name rules are the same on every OS: the Windows rules, applied everywhere.</summary>
public sealed class FileNameSanitizerTests
{
    [Theory]
    [InlineData("a<b>c", "a_b_c")]
    [InlineData("a:b\"c", "a_b_c")]
    [InlineData("a/b\\c", "a_b_c")]
    [InlineData("a|b?c*d", "a_b_c_d")]
    [InlineData("a\tb\u0001c\0d", "a_b_c_d")]
    [InlineData("plain name-1.pdf", "plain name-1.pdf")]
    public void Sanitize_ReplacesWindowsInvalidAndControlCharacters(string name, string expected)
    {
        Assert.Equal(expected, FileNameSanitizer.Sanitize(name));
    }

    [Theory]
    [InlineData("report.", "report")]
    [InlineData("report . .", "report")]
    [InlineData("report.pdf. ", "report.pdf")]
    [InlineData(" . ", "")]
    public void Sanitize_TrimsTrailingDotsAndSpaces(string name, string expected)
    {
        Assert.Equal(expected, FileNameSanitizer.Sanitize(name));
    }

    [Theory]
    [InlineData("CON", "_CON")]
    [InlineData("con.pdf", "_con.pdf")]
    [InlineData("Prn.tar.gz", "_Prn.tar.gz")]
    [InlineData("aux", "_aux")]
    [InlineData("NUL.", "_NUL")]
    [InlineData("COM1.pdf", "_COM1.pdf")]
    [InlineData("com9", "_com9")]
    [InlineData("LPT1.pdf", "_LPT1.pdf")]
    [InlineData("lpt9.x", "_lpt9.x")]
    public void Sanitize_PrefixesReservedDeviceNames(string name, string expected)
    {
        Assert.Equal(expected, FileNameSanitizer.Sanitize(name));
    }

    [Theory]
    [InlineData("CONSOLE.pdf")]
    [InlineData("COM0.pdf")]
    [InlineData("COM10.pdf")]
    [InlineData("LPT.pdf")]
    [InlineData("my.CON.pdf")]
    [InlineData("NULL")]
    public void Sanitize_KeepsNamesThatOnlyResembleDeviceNames(string name)
    {
        Assert.Equal(name, FileNameSanitizer.Sanitize(name));
    }

    [Theory]
    [InlineData("a:b", "a_b")]
    [InlineData("x?", "x_")]
    [InlineData("a/b", "a_b")]
    [InlineData("v1.", "v1")]
    public void BuildSplitOutputPaths_SanitizesSuffixes(string suffix, string expected)
    {
        var basePath = Path.Combine(Path.GetTempPath(), "netpdf-unit");
        var input = Path.Combine(basePath, "source.pdf");

        var outputPaths = OutputNameBuilder.BuildSplitOutputPaths(input, null, [suffix], 1);

        Assert.Equal(Path.GetFullPath(Path.Combine(basePath, $"source.{expected}.pdf")), outputPaths[0]);
    }

    [Fact]
    public void BuildSplitOutputPaths_SuffixesThatSanitizeToTheSameName_Throw()
    {
        var input = Path.Combine(Path.GetTempPath(), "netpdf-unit", "source.pdf");

        var exception = Assert.Throws<ArgumentException>(
            () => OutputNameBuilder.BuildSplitOutputPaths(input, null, ["a?b", "a*b"], 2));

        Assert.Contains("Duplicate suffix", exception.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("INV:1|2", "INV_1_2.pdf")]
    [InlineData("CON", "_CON.pdf")]
    [InlineData("nul.pdf", "_nul.pdf")]
    [InlineData("draft.", "draft.pdf")]
    public void Plan_SanitizesBatchNames(string value, string expected)
    {
        var root = Path.Combine(Path.GetTempPath(), "netpdf-virtual");
        var fileSystem = new InMemoryTemplateFileSystem(root);
        var records = JsonSerializer.Deserialize<JsonElement[]>(
            JsonSerializer.Serialize(new[] { new { name = value }, new { name = "other" } }))!;

        var paths = OutputPathPlanner.Plan(records, Path.Combine(root, "out"), "{name}", fileSystem);

        Assert.Equal(Path.Combine(root, "out", expected), paths[0]);
    }

    [Fact]
    public void Plan_NamesDifferingOnlyInCase_AreDuplicatesOnEveryOS()
    {
        var root = Path.Combine(Path.GetTempPath(), "netpdf-virtual");
        var fileSystem = new InMemoryTemplateFileSystem(root);
        var records = JsonSerializer.Deserialize<JsonElement[]>(
            JsonSerializer.Serialize(new[] { new { name = "INV-1" }, new { name = "inv-1" } }))!;

        var exception = Assert.Throws<InvalidOperationException>(
            () => OutputPathPlanner.Plan(records, Path.Combine(root, "out"), "{name}", fileSystem));

        Assert.Contains("Duplicate output path", exception.Message, StringComparison.Ordinal);
    }
}
