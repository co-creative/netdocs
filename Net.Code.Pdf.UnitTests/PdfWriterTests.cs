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
    [Theory]
    [InlineData(0d, "0")]
    [InlineData(1d, "1")]
    [InlineData(-2.5d, "-2.5")]
    [InlineData(0.000001d, "0")]
    [InlineData(0.123456789d, "0.12346")]
    [InlineData(841.8898d, "841.8898")]
    [InlineData(1e20d, "100000000000000000000")]
    [InlineData(-0.000004d, "0")]
    public void Real_IsInvariantWithoutExponent(double value, string expected)
    {
        Assert.Equal(expected, new PdfReal(value).ToString());
    }

    [Fact]
    public void Real_NegativeZero_IsZero()
    {
        Assert.Equal("0", new PdfReal(-0d).ToString());
        Assert.Equal("0", new PdfReal(double.NegativeZero).ToString());
    }

    [Fact]
    public void Real_UnderAnotherCulture_StaysInvariant()
    {
        var previous = System.Globalization.CultureInfo.CurrentCulture;
        try
        {
            System.Globalization.CultureInfo.CurrentCulture = new System.Globalization.CultureInfo("nl-BE");
            Assert.Equal("1234.5", new PdfReal(1234.5).ToString());
        }
        finally
        {
            System.Globalization.CultureInfo.CurrentCulture = previous;
        }
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    public void Real_NotFinite_IsRejected(double value)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new PdfReal(value).ToString());
    }

    [Theory]
    [InlineData("Type", "/Type")]
    [InlineData("A#B", "/A#23B")]
    [InlineData("A B", "/A#20B")]
    [InlineData("a(b)c<d>e[f]g{h}i/j%k", "/a#28b#29c#3Cd#3Ee#5Bf#5Dg#7Bh#7Di#2Fj#25k")]
    [InlineData("Café", "/Caf#C3#A9")]
    [InlineData("tab\there", "/tab#09here")]
    [InlineData("del\u007f", "/del#7F")]
    public void Name_EscapesDelimitersWhitespaceHashAndNonAscii(string value, string expected)
    {
        Assert.Equal(expected, new PdfName(value).ToString());
    }

    [Fact]
    public void LiteralString_EscapesBackslashParenthesesAndLineEnds()
    {
        var text = new PdfString("a(b)c\\d\re\nf"u8);

        Assert.Equal(@"(a\(b\)c\\d\re\nf)", text.ToString());
    }

    [Fact]
    public void TextString_NonAscii_IsUtf16BigEndianWithByteOrderMark()
    {
        Assert.Equal("(Plain)", PdfString.FromText("Plain").ToString());
        Assert.Equal([0xFE, 0xFF, 0x00, 0x43, 0x00, 0xE9, 0xD8, 0x35, 0xDC, 0x00], PdfString.FromText("Cé\U0001D400").Bytes.ToArray());
    }

    [Fact]
    public void Containers_KeepInsertionOrder()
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

        Assert.Equal("<</Type /Page/Count 4/Scale 0.5/Visible true/Nothing null/Id <01AB>/Kids [1 2.25 /X]>>", dictionary.ToString());
    }

    [Fact]
    public void Document_XrefOffsetsPointToTheirObjects()
    {
        var bytes = WriteSample();
        var text = Encoding.Latin1.GetString(bytes);

        Assert.StartsWith("%PDF-1.7\n%", text, StringComparison.Ordinal);
        Assert.True(bytes[10] > 127 && bytes[11] > 127 && bytes[12] > 127 && bytes[13] > 127, "No binary comment.");

        var startXref = int.Parse(XrefStart().Match(text).Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture);
        Assert.Equal("xref\n", text.Substring(startXref, 5));

        var lines = text[startXref..].Split('\n');
        var count = int.Parse(lines[1].Split(' ')[1], System.Globalization.CultureInfo.InvariantCulture);
        Assert.Equal("0000000000 65535 f ", lines[2]);
        for (var number = 1; number < count; number++)
        {
            var entry = lines[2 + number];
            Assert.Equal(19, entry.Length);
            Assert.EndsWith(" 00000 n ", entry, StringComparison.Ordinal);
            var offset = int.Parse(entry[..10], System.Globalization.CultureInfo.InvariantCulture);
            Assert.StartsWith($"{number} 0 obj\n", text[offset..], StringComparison.Ordinal);
        }

        Assert.Contains($"/Size {count}", text, StringComparison.Ordinal);
        Assert.EndsWith("%%EOF\n", text, StringComparison.Ordinal);
    }

    [Fact]
    public void Document_IdIsTheMd5OfEverythingBeforeTheTrailer()
    {
        var bytes = WriteSample();
        var trailer = bytes.AsSpan().LastIndexOf("trailer"u8);
        var expected = Convert.ToHexString(MD5.HashData(bytes.AsSpan(0, trailer)));

        Assert.Contains($"/ID [<{expected}> <{expected}>]", Encoding.Latin1.GetString(bytes), StringComparison.Ordinal);
    }

    [Fact]
    public void Document_SameInput_GivesSameBytes()
    {
        Assert.Equal(WriteSample(), WriteSample());
        Assert.NotEqual(WriteSample(), WriteSample("Other text"));
    }

    [Fact]
    public void Document_PdfPigOpensItAndExtractsStandardFontText()
    {
        using var pdf = PdfDocument.Open(WriteSample("Hello (PDF) world"));

        Assert.Equal(1, pdf.NumberOfPages);
        var page = pdf.GetPage(1);
        Assert.Equal(595, page.Width, 0);
        Assert.Equal("Hello (PDF) world", page.Text);
        Assert.Equal("Sample", pdf.Information.Title);
        var letter = page.Letters[0];
        Assert.Equal(72, letter.StartBaseLine.X, 2);
        Assert.Equal(700, letter.StartBaseLine.Y, 2);
        Assert.Contains("Helvetica", letter.FontName, StringComparison.Ordinal);
    }

    [Fact]
    public void Stream_IsDeflatedWithLengthAndFilter()
    {
        using var output = new MemoryStream();
        var writer = new PdfWriter(output);
        var data = Encoding.ASCII.GetBytes(string.Concat(Enumerable.Repeat("0 0 m 10 10 l S\n", 50)));
        writer.Add(new PdfStream(new PdfDictionary { ["Length"] = 999 }, data));
        writer.Add(new PdfStream(new PdfDictionary { ["Filter"] = PdfName.Of("DCTDecode") }, new byte[] { 1, 2, 3 }, compress: false));
        writer.Finish(writer.Add(new PdfDictionary { ["Type"] = PdfName.Of("Catalog") }));
        var text = Encoding.Latin1.GetString(output.ToArray());

        var compressed = PdfWriter.Deflate(data);
        Assert.Contains($"1 0 obj\n<</Filter /FlateDecode/Length {compressed.Length}>>\nstream\n", text, StringComparison.Ordinal);
        using (var inflate = new ZLibStream(new MemoryStream(compressed), CompressionMode.Decompress))
        using (var inflated = new MemoryStream())
        {
            inflate.CopyTo(inflated);
            Assert.Equal(data, inflated.ToArray());
        }

        Assert.Contains("2 0 obj\n<</Filter /DCTDecode/Length 3>>\nstream\n\u0001\u0002\u0003\nendstream\nendobj\n", text, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Filter")]
    [InlineData("DecodeParms")]
    public void Stream_ToCompressWithItsOwnFilter_IsRejected(string key)
    {
        // The writer only deflates unfiltered data; filtered data (DCT, PNG scanlines) is written as is.
        var dictionary = new PdfDictionary { [key] = PdfName.Of("DCTDecode") };

        var exception = Assert.Throws<ArgumentException>(() => new PdfStream(dictionary, new byte[] { 1, 2, 3 }));

        Assert.Contains("compress: false", exception.Message, StringComparison.Ordinal);
    }

    public static TheoryData<string, int> LongTexts => new()
    {
        { "short text", 10 },
        { new string('a', 40_000), 32_767 },
        { new string('\u00E9', 20_000), 16_382 },
        // U+1F600 pairs after one ASCII character: the 16382nd code unit is a high surrogate and is dropped with its pair.
        { "x" + string.Concat(Enumerable.Repeat("\U0001F600", 10_000)), 16_381 },
    };

    [Theory]
    [MemberData(nameof(LongTexts))]
    public void TruncateText_KeepsTheEncodedStringWithinThePdfALimit(string text, int expectedLength)
    {
        var truncated = PdfString.TruncateText(text);

        Assert.Equal(expectedLength, truncated.Length);
        Assert.StartsWith(truncated, text, StringComparison.Ordinal);
        Assert.False(char.IsHighSurrogate(truncated[^1]));
        Assert.True(PdfString.FromText(truncated).Bytes.Length <= PdfString.MaxLength);
        Assert.Equal(truncated, PdfString.TruncateText(truncated));
    }

    [Fact]
    public void Writer_RejectsMisuse()
    {
        using var output = new MemoryStream();
        var writer = new PdfWriter(output);
        var allocated = writer.Allocate();
        var catalog = writer.Add(new PdfDictionary());

        Assert.Throws<InvalidOperationException>(() => writer.Write(catalog, new PdfDictionary()));
        Assert.Throws<InvalidOperationException>(() => writer.Finish(catalog));
        Assert.Throws<InvalidOperationException>(() => new PdfArray { new PdfStream(new PdfDictionary(), Array.Empty<byte>()) }.ToString());
        Assert.Throws<ArgumentException>(() => writer.Write(allocated, catalog));

        Assert.Throws<ArgumentOutOfRangeException>(() => writer.Write(allocated, PdfArray.Of(double.NaN)));
        writer.Write(allocated, PdfNull.Instance);
        writer.Finish(catalog);
        Assert.Throws<InvalidOperationException>(() => writer.Allocate());
    }

    [Fact]
    public void Writer_DoesNotCloseTheStream()
    {
        using var output = new MemoryStream();
        var writer = new PdfWriter(output);
        writer.Finish(writer.Add(new PdfDictionary()));

        Assert.True(output.CanWrite);
    }

    [Fact]
    public void ContentBuilder_WritesOperators()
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

        Assert.Equal(
            "1 0 0 RG\n0 0.50196 1 rg\n0.75 w\n10 20 m\n30 40 l\nS\n1 2 3 4 re\nf\n1 2 3 4 re\nS\nBT\n/F1 12 Tf\n" +
            "72 700 Td\n<000101AB> Tj\n(\\(x\\)) Tj\n1 0 0 1 5 6 Tm\nET\nq\n100 0 0 50 10 20 cm\n/Im1 Do\nQ\n",
            Encoding.ASCII.GetString(content));
    }

    [Fact]
    public void ContentBuilder_Unbalanced_IsRejected()
    {
        Assert.Throws<InvalidOperationException>(() => new PdfContentBuilder().RestoreState());
        Assert.Throws<InvalidOperationException>(() => new PdfContentBuilder().EndText());
        Assert.Throws<InvalidOperationException>(() => new PdfContentBuilder().SaveState().ToArray());
        Assert.Throws<InvalidOperationException>(() => new PdfContentBuilder().BeginText().BeginText());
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
