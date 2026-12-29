using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Net.Code.Pdf.Templating.Rendering.Pdf;
using UglyToad.PdfPig;

namespace Net.Code.Pdf.UnitTests;

/// <summary>The PDF object writer: object syntax, cross-reference table, trailer and determinism.</summary>
public sealed partial class PdfWriterTests
{
    [Test]
    [Arguments(0d, "0")]
    [Arguments(1d, "1")]
    [Arguments(-2.5d, "-2.5")]
    [Arguments(0.000001d, "0")]
    [Arguments(0.123456789d, "0.12346")]
    [Arguments(841.8898d, "841.8898")]
    [Arguments(1e20d, "100000000000000000000")]
    [Arguments(-0.000004d, "0")]
    public async Task Real_IsInvariantWithoutExponent(double value, string expected)
    {
        await Assert.That(new PdfReal(value).ToString()).IsEqualTo(expected);
    }

    [Test]
    public async Task Real_NegativeZero_IsZero()
    {
        await Assert.That(new PdfReal(-0d).ToString()).IsEqualTo("0");
        await Assert.That(new PdfReal(double.NegativeZero).ToString()).IsEqualTo("0");
    }

    [Test]
    public async Task Real_UnderAnotherCulture_StaysInvariant()
    {
        var previous = System.Globalization.CultureInfo.CurrentCulture;
        try
        {
            System.Globalization.CultureInfo.CurrentCulture = new System.Globalization.CultureInfo("nl-BE");
            await Assert.That(new PdfReal(1234.5).ToString()).IsEqualTo("1234.5");
        }
        finally
        {
            System.Globalization.CultureInfo.CurrentCulture = previous;
        }
    }

    [Test]
    [Arguments(double.NaN)]
    [Arguments(double.PositiveInfinity)]
    public void Real_NotFinite_IsRejected(double value)
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new PdfReal(value).ToString());
    }

    [Test]
    [Arguments("Type", "/Type")]
    [Arguments("A#B", "/A#23B")]
    [Arguments("A B", "/A#20B")]
    [Arguments("a(b)c<d>e[f]g{h}i/j%k", "/a#28b#29c#3Cd#3Ee#5Bf#5Dg#7Bh#7Di#2Fj#25k")]
    [Arguments("Café", "/Caf#C3#A9")]
    [Arguments("tab\there", "/tab#09here")]
    [Arguments("del\u007f", "/del#7F")]
    public async Task Name_EscapesDelimitersWhitespaceHashAndNonAscii(string value, string expected)
    {
        await Assert.That(new PdfName(value).ToString()).IsEqualTo(expected);
    }

    [Test]
    public async Task LiteralString_EscapesBackslashParenthesesAndLineEnds()
    {
        var text = new PdfString("a(b)c\\d\re\nf"u8);

        await Assert.That(text.ToString()).IsEqualTo(@"(a\(b\)c\\d\re\nf)");
    }

    [Test]
    public async Task TextString_NonAscii_IsUtf16BigEndianWithByteOrderMark()
    {
        await Assert.That(PdfString.FromText("Plain").ToString()).IsEqualTo("(Plain)");
        await Assert.That(PdfString.FromText("Cé\U0001D400").Bytes.ToArray()).IsEquivalentTo(new byte[] { 0xFE, 0xFF, 0x00, 0x43, 0x00, 0xE9, 0xD8, 0x35, 0xDC, 0x00 }, CollectionOrdering.Matching);
    }

    [Test]
    public async Task Containers_KeepInsertionOrder()
    {
        var dictionary = new PdfDictionary
        {
            ["Type"] = PdfName.Of("Page"),
            ["Count"] = 3,
            ["Scale"] = 0.5,
            ["Visible"] = true,
            ["Nothing"] = PdfNull.Instance,
            ["Id"] = new PdfHexString([0x01, 0xAB]),
            ["Kids"] = PdfArray.Of(1, 2.25, PdfName.Of("X")),
        };
        dictionary["Count"] = 4;

        await Assert.That(dictionary.ToString()).IsEqualTo("<</Type /Page/Count 4/Scale 0.5/Visible true/Nothing null/Id <01AB>/Kids [1 2.25 /X]>>");
    }

    [Test]
    public async Task Document_XrefOffsetsPointToTheirObjects()
    {
        var bytes = WriteSample();
        var text = Encoding.Latin1.GetString(bytes);

        await Assert.That(text).StartsWith("%PDF-1.7\n%", StringComparison.Ordinal);
        await Assert.That(bytes[10] > 127 && bytes[11] > 127 && bytes[12] > 127 && bytes[13] > 127).IsTrue().Because("No binary comment.");

        var startXref = int.Parse(XrefStart().Match(text).Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture);
        await Assert.That(text.Substring(startXref, 5)).IsEqualTo("xref\n");

        var lines = text[startXref..].Split('\n');
        var count = int.Parse(lines[1].Split(' ')[1], System.Globalization.CultureInfo.InvariantCulture);
        await Assert.That(lines[2]).IsEqualTo("0000000000 65535 f ");
        for (var number = 1; number < count; number++)
        {
            var entry = lines[2 + number];
            await Assert.That(entry.Length).IsEqualTo(19);
            await Assert.That(entry).EndsWith(" 00000 n ", StringComparison.Ordinal);
            var offset = int.Parse(entry[..10], System.Globalization.CultureInfo.InvariantCulture);
            await Assert.That(text[offset..]).StartsWith($"{number} 0 obj\n", StringComparison.Ordinal);
        }

        await Assert.That(text).Contains($"/Size {count}", StringComparison.Ordinal);
        await Assert.That(text).EndsWith("%%EOF\n", StringComparison.Ordinal);
    }

    [Test]
    public async Task Document_IdIsTheMd5OfEverythingBeforeTheTrailer()
    {
        var bytes = WriteSample();
        var trailer = bytes.AsSpan().LastIndexOf("trailer"u8);
        var expected = Convert.ToHexString(MD5.HashData(bytes.AsSpan(0, trailer)));

        await Assert.That(Encoding.Latin1.GetString(bytes)).Contains($"/ID [<{expected}> <{expected}>]", StringComparison.Ordinal);
    }

    [Test]
    public async Task Document_SameInput_GivesSameBytes()
    {
        await Assert.That(WriteSample()).IsEquivalentTo(WriteSample(), CollectionOrdering.Matching);
        await Assert.That(WriteSample("Other text")).IsNotEquivalentTo(WriteSample(), CollectionOrdering.Matching);
    }

    [Test]
    public async Task Document_PdfPigOpensItAndExtractsStandardFontText()
    {
        using var pdf = PdfDocument.Open(WriteSample("Hello (PDF) world"));

        await Assert.That(pdf.NumberOfPages).IsEqualTo(1);
        var page = pdf.GetPage(1);
        await Assert.That(Math.Round(page.Width, 0)).IsEqualTo(Math.Round((double)(595), 0));
        await Assert.That(page.Text).IsEqualTo("Hello (PDF) world");
        await Assert.That(pdf.Information.Title).IsEqualTo("Sample");
        var letter = page.Letters[0];
        await Assert.That(Math.Round(letter.StartBaseLine.X, 2)).IsEqualTo(Math.Round((double)(72), 2));
        await Assert.That(Math.Round(letter.StartBaseLine.Y, 2)).IsEqualTo(Math.Round((double)(700), 2));
        await Assert.That(letter.FontName).Contains("Helvetica", StringComparison.Ordinal);
    }

    [Test]
    public async Task EmptyStream_IsWrittenWithoutAFilter()
    {
        var bytes = MinimalPdf.Write((_, _) => new PdfContentBuilder());

        var text = Encoding.Latin1.GetString(bytes);

        await Assert.That(text).Contains("/Length 0", StringComparison.Ordinal);
        await Assert.That(text).DoesNotContain("FlateDecode", StringComparison.Ordinal);
    }

    [Test]
    public async Task Stream_IsDeflatedWithLengthAndFilter()
    {
        using var output = new MemoryStream();
        var writer = new PdfWriter(output);
        var data = Encoding.ASCII.GetBytes(string.Concat(Enumerable.Repeat("0 0 m 10 10 l S\n", 50)));
        writer.Add(new PdfStream(new PdfDictionary { ["Length"] = 999 }, data));
        writer.Add(new PdfStream(new PdfDictionary { ["Filter"] = PdfName.Of("DCTDecode") }, new byte[] { 1, 2, 3 }, compress: false));
        writer.Finish(writer.Add(new PdfDictionary { ["Type"] = PdfName.Of("Catalog") }));
        var text = Encoding.Latin1.GetString(output.ToArray());

        using var deflated = new MemoryStream();
        PdfWriter.Deflate(data, deflated);
        var compressed = deflated.ToArray();
        await Assert.That(text).Contains($"1 0 obj\n<</Filter /FlateDecode/Length {compressed.Length}>>\nstream\n", StringComparison.Ordinal);
        using (var inflate = new ZLibStream(new MemoryStream(compressed), CompressionMode.Decompress))
        using (var inflated = new MemoryStream())
        {
            inflate.CopyTo(inflated);
            await Assert.That(inflated.ToArray()).IsEquivalentTo(data, CollectionOrdering.Matching);
        }

        await Assert.That(text).Contains("2 0 obj\n<</Filter /DCTDecode/Length 3>>\nstream\n\u0001\u0002\u0003\nendstream\nendobj\n", StringComparison.Ordinal);
    }

    [Test]
    [Arguments("Filter")]
    [Arguments("DecodeParms")]
    public async Task Stream_ToCompressWithItsOwnFilter_IsRejected(string key)
    {
        // The writer only deflates unfiltered data; filtered data (DCT, PNG scanlines) is written as is.
        var dictionary = new PdfDictionary { [key] = PdfName.Of("DCTDecode") };

        var exception = Assert.ThrowsExactly<ArgumentException>(() => new PdfStream(dictionary, new byte[] { 1, 2, 3 }));

        await Assert.That(exception.Message).Contains("compress: false", StringComparison.Ordinal);
    }

    public static IEnumerable<(string, int)> LongTexts() =>
    [
        ("short text", 10),
        (new string('a', 40_000), 32_767),
        (new string('\u00E9', 20_000), 16_382),
        // U+1F600 pairs after one ASCII character: the 16382nd code unit is a high surrogate and is dropped with its pair.
        ("x" + string.Concat(Enumerable.Repeat("\U0001F600", 10_000)), 16_381),
    ];

    [Test]
    [MethodDataSource(nameof(LongTexts))]
    public async Task TruncateText_KeepsTheEncodedStringWithinThePdfALimit(string text, int expectedLength)
    {
        var truncated = PdfString.TruncateText(text);

        await Assert.That(truncated.Length).IsEqualTo(expectedLength);
        await Assert.That(text).StartsWith(truncated, StringComparison.Ordinal);
        await Assert.That(char.IsHighSurrogate(truncated[^1])).IsFalse();
        await Assert.That(PdfString.FromText(truncated).Bytes.Length <= PdfString.MaxLength).IsTrue();
        await Assert.That(PdfString.TruncateText(truncated)).IsEqualTo(truncated);
    }

    [Test]
    public void Writer_RejectsMisuse()
    {
        using var output = new MemoryStream();
        var writer = new PdfWriter(output);
        var allocated = writer.Allocate();
        var catalog = writer.Add(new PdfDictionary());

        Assert.ThrowsExactly<InvalidOperationException>(() => writer.Write(catalog, new PdfDictionary()));
        Assert.ThrowsExactly<InvalidOperationException>(() => writer.Finish(catalog));
        Assert.ThrowsExactly<InvalidOperationException>(() => new PdfArray { new PdfStream(new PdfDictionary(), Array.Empty<byte>()) }.ToString());
        Assert.ThrowsExactly<ArgumentException>(() => writer.Write(allocated, catalog));

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => writer.Write(allocated, PdfArray.Of(double.NaN)));
        writer.Write(allocated, PdfNull.Instance);
        writer.Finish(catalog);
        Assert.ThrowsExactly<InvalidOperationException>(() => writer.Allocate());
    }

    [Test]
    public async Task Writer_DoesNotCloseTheStream()
    {
        using var output = new MemoryStream();
        var writer = new PdfWriter(output);
        writer.Finish(writer.Add(new PdfDictionary()));

        await Assert.That(output.CanWrite).IsTrue();
    }

    [Test]
    public async Task ContentBuilder_WritesOperators()
    {
        var content = new PdfContentBuilder()
            .SetStrokeColor(255, 0, 0)
            .SetFillColor(0, 128, 255)
            .SetLineWidth(0.75)
            .Line(10, 20, 30, 40)
            .Rectangle(1, 2, 3, 4).Fill()
            .Rectangle(1, 2, 3, 4).Stroke()
            .BeginText()
            .SetFont("F1", 12)
            .MoveText(72, 700)
            .ShowGlyphs([0x0001, 0x01AB])
            .ShowText("(x)"u8)
            .SetTextMatrix(1, 0, 0, 1, 5, 6)
            .EndText()
            .DrawImage("Im1", 10, 20, 100, 50)
            .ToArray();

        await Assert.That(Encoding.ASCII.GetString(content)).IsEqualTo("1 0 0 RG\n0 0.50196 1 rg\n0.75 w\n10 20 m\n30 40 l\nS\n1 2 3 4 re\nf\n1 2 3 4 re\nS\nBT\n/F1 12 Tf\n" +
            "72 700 Td\n<000101AB> Tj\n(\\(x\\)) Tj\n1 0 0 1 5 6 Tm\nET\nq\n100 0 0 50 10 20 cm\n/Im1 Do\nQ\n");
    }

    [Test]
    public void ContentBuilder_Unbalanced_IsRejected()
    {
        Assert.ThrowsExactly<InvalidOperationException>(() => new PdfContentBuilder().RestoreState());
        Assert.ThrowsExactly<InvalidOperationException>(() => new PdfContentBuilder().EndText());
        Assert.ThrowsExactly<InvalidOperationException>(() => new PdfContentBuilder().SaveState().ToArray());
        Assert.ThrowsExactly<InvalidOperationException>(() => new PdfContentBuilder().BeginText().BeginText());
    }

    private static byte[] WriteSample(string text = "Hello world")
    {
        return MinimalPdf.Write((writer, resources) =>
        {
            resources["Font"] = new PdfDictionary
            {
                ["F1"] = writer.Add(new PdfDictionary
                {
                    ["Type"] = PdfName.Of("Font"),
                    ["Subtype"] = PdfName.Of("Type1"),
                    ["BaseFont"] = PdfName.Of("Helvetica"),
                }),
            };

            return new PdfContentBuilder()
                .SetFillColor(0, 0, 0)
                .BeginText()
                .SetFont("F1", 12)
                .MoveText(72, 700)
                .ShowText(Encoding.ASCII.GetBytes(text))
                .EndText();
        });
    }

    [GeneratedRegex(@"startxref\n(\d+)\n%%EOF\n$")]
    private static partial Regex XrefStart();
}

/// <summary>Writes a one-page A4 document around a content stream, for tests of the writer and fonts.</summary>
internal static class MinimalPdf
{
    public static byte[] Write(Func<PdfWriter, PdfDictionary, PdfContentBuilder> buildPage)
    {
        using var output = new MemoryStream();
        var writer = new PdfWriter(output);
        var catalog = writer.Allocate();
        var pages = writer.Allocate();

        var resources = new PdfDictionary();
        var content = buildPage(writer, resources);
        var contents = writer.Add(new PdfStream(new PdfDictionary(), content.ToArray()));
        var page = writer.Add(new PdfDictionary
        {
            ["Type"] = PdfName.Of("Page"),
            ["Parent"] = pages,
            ["MediaBox"] = PdfArray.Of(0, 0, 595.27559, 841.88976),
            ["Resources"] = resources,
            ["Contents"] = contents,
        });

        writer.Write(pages, new PdfDictionary
        {
            ["Type"] = PdfName.Of("Pages"),
            ["Kids"] = PdfArray.Of(page),
            ["Count"] = 1,
        });
        writer.Write(catalog, new PdfDictionary { ["Type"] = PdfName.Of("Catalog"), ["Pages"] = pages });
        var info = writer.Add(new PdfDictionary { ["Title"] = PdfString.FromText("Sample") });
        writer.Finish(catalog, info);
        return output.ToArray();
    }
}
