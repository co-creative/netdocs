using System.Text.Json;
using Net.Code.Pdf.IO;
using Net.Code.Pdf.Templating.IO;

namespace Net.Code.Pdf.UnitTests;

/// <summary>The output-name rules are the same on every OS: the Windows rules, applied everywhere.</summary>
public sealed class FileNameSanitizerTests
{
    [Test]
    [Arguments("a<b>c", "a_b_c")]
    [Arguments("a:b\"c", "a_b_c")]
    [Arguments("a/b\\c", "a_b_c")]
    [Arguments("a|b?c*d", "a_b_c_d")]
    [Arguments("a\tb\u0001c\0d", "a_b_c_d")]
    [Arguments("plain name-1.pdf", "plain name-1.pdf")]
    public async Task Sanitize_ReplacesWindowsInvalidAndControlCharacters(string name, string expected)
    {
        await Assert.That(FileNameSanitizer.Sanitize(name)).IsEqualTo(expected);
    }

    [Test]
    [Arguments("report.", "report")]
    [Arguments("report . .", "report")]
    [Arguments("report.pdf. ", "report.pdf")]
    [Arguments(" . ", "")]
    public async Task Sanitize_TrimsTrailingDotsAndSpaces(string name, string expected)
    {
        await Assert.That(FileNameSanitizer.Sanitize(name)).IsEqualTo(expected);
    }

    [Test]
    [Arguments("CON", "_CON")]
    [Arguments("con.pdf", "_con.pdf")]
    [Arguments("Prn.tar.gz", "_Prn.tar.gz")]
    [Arguments("aux", "_aux")]
    [Arguments("NUL.", "_NUL")]
    [Arguments("COM1.pdf", "_COM1.pdf")]
    [Arguments("com9", "_com9")]
    [Arguments("LPT1.pdf", "_LPT1.pdf")]
    [Arguments("lpt9.x", "_lpt9.x")]
    public async Task Sanitize_PrefixesReservedDeviceNames(string name, string expected)
    {
        await Assert.That(FileNameSanitizer.Sanitize(name)).IsEqualTo(expected);
    }

    [Test]
    [Arguments("CONSOLE.pdf")]
    [Arguments("COM0.pdf")]
    [Arguments("COM10.pdf")]
    [Arguments("LPT.pdf")]
    [Arguments("my.CON.pdf")]
    [Arguments("NULL")]
    public async Task Sanitize_KeepsNamesThatOnlyResembleDeviceNames(string name)
    {
        await Assert.That(FileNameSanitizer.Sanitize(name)).IsEqualTo(name);
    }

    [Test]
    [Arguments("a:b", "a_b")]
    [Arguments("x?", "x_")]
    [Arguments("a/b", "a_b")]
    [Arguments("v1.", "v1")]
    public async Task BuildSplitOutputPaths_SanitizesSuffixes(string suffix, string expected)
    {
        var basePath = Path.Combine(Path.GetTempPath(), "netpdf-unit");
        var input = Path.Combine(basePath, "source.pdf");

        var outputPaths = OutputNameBuilder.BuildSplitOutputPaths(input, null, [suffix], 1);

        await Assert.That(outputPaths[0]).IsEqualTo(Path.GetFullPath(Path.Combine(basePath, $"source.{expected}.pdf")));
    }

    [Test]
    public async Task BuildSplitOutputPaths_SuffixesThatSanitizeToTheSameName_Throw()
    {
        var input = Path.Combine(Path.GetTempPath(), "netpdf-unit", "source.pdf");

        var exception = Assert.ThrowsExactly<ArgumentException>(() => OutputNameBuilder.BuildSplitOutputPaths(input, null, ["a?b", "a*b"], 2));

        await Assert.That(exception.Message).Contains("Duplicate suffix", StringComparison.OrdinalIgnoreCase);
    }

    [Test]
    [Arguments("INV:1|2", "INV_1_2.pdf")]
    [Arguments("CON", "_CON.pdf")]
    [Arguments("nul.pdf", "_nul.pdf")]
    [Arguments("draft.", "draft.pdf")]
    public async Task Plan_SanitizesBatchNames(string value, string expected)
    {
        var root = Path.Combine(Path.GetTempPath(), "netpdf-virtual");
        var fileSystem = new InMemoryTemplateFileSystem(root);
        var records = JsonSerializer.Deserialize<JsonElement[]>(
            JsonSerializer.Serialize(new[] { new { name = value }, new { name = "other" } }))!;

        var paths = OutputPathPlanner.Plan(records, Path.Combine(root, "out"), "{name}", fileSystem);

        await Assert.That(paths[0]).IsEqualTo(Path.Combine(root, "out", expected));
    }

    [Test]
    public async Task Plan_NamesDifferingOnlyInCase_AreDuplicatesOnEveryOS()
    {
        var root = Path.Combine(Path.GetTempPath(), "netpdf-virtual");
        var fileSystem = new InMemoryTemplateFileSystem(root);
        var records = JsonSerializer.Deserialize<JsonElement[]>(
            JsonSerializer.Serialize(new[] { new { name = "INV-1" }, new { name = "inv-1" } }))!;

        var exception = Assert.ThrowsExactly<InvalidOperationException>(() => OutputPathPlanner.Plan(records, Path.Combine(root, "out"), "{name}", fileSystem));

        await Assert.That(exception.Message).Contains("Duplicate output path", StringComparison.Ordinal);
    }
}
