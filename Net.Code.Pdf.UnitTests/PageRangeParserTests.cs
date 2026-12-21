using Net.Code.Pdf.Models;
using Net.Code.Pdf.Parsing;

namespace Net.Code.Pdf.UnitTests;

public sealed class PageRangeParserTests
{
    [Test]
    public async Task Parse_TokenWithTwoDashes_Throws()
    {
        var exception = Assert.ThrowsExactly<ArgumentException>(() => PageRangeParser.Parse("1-2-3"));

        await Assert.That(exception.Message).Contains("Invalid range token '1-2-3'", StringComparison.Ordinal);
    }

    [Test]
    [Arguments("+3", "+3")]
    [Arguments("1-+3", "+3")]
    [Arguments("abc", "abc")]
    [Arguments("1-x", "x")]
    [Arguments("2.5", "2.5")]
    [Arguments("0x10", "0x10")]
    [Arguments("99999999999", "99999999999")]
    public async Task Parse_NotAPageNumber_Throws(string ranges, string value)
    {
        var exception = Assert.ThrowsExactly<ArgumentException>(() => PageRangeParser.Parse(ranges));

        await Assert.That(exception.Message).Contains($"'{value}' is not a valid page number", StringComparison.Ordinal);
    }

    [Test]
    public async Task Parse_ValidCsvRanges_ReturnsExpectedRanges()
    {
        var ranges = PageRangeParser.Parse("1-3,5,8-10");

        await Assert.That(ranges.Count).IsEqualTo(3);
        await Assert.That(ranges[0]).IsEqualTo(new PageRange(1, 3));
        await Assert.That(ranges[1]).IsEqualTo(new PageRange(5, 5));
        await Assert.That(ranges[2]).IsEqualTo(new PageRange(8, 10));
    }

    [Test]
    public async Task Parse_OpenStartRange_Works()
    {
        var ranges = PageRangeParser.Parse("-5");

        await Assert.That(ranges).HasSingleItem();
        await Assert.That(ranges[0]).IsEqualTo(new PageRange(1, 5));
    }

    [Test]
    public async Task Parse_OpenEndRange_Works()
    {
        var ranges = PageRangeParser.Parse("5-");

        await Assert.That(ranges).HasSingleItem();
        await Assert.That(ranges[0]).IsEqualTo(new PageRange(5, int.MaxValue));
    }

    [Test]
    public async Task Parse_AllPagesToken_Works()
    {
        var ranges = PageRangeParser.Parse("-");

        await Assert.That(ranges).HasSingleItem();
        await Assert.That(ranges[0]).IsEqualTo(new PageRange(1, int.MaxValue));
    }

    [Test]
    public async Task Parse_TrimmedInput_Works()
    {
        var ranges = PageRangeParser.Parse(" 1 - 2 , 4 ");

        await Assert.That(ranges.Count).IsEqualTo(2);
        await Assert.That(ranges[0]).IsEqualTo(new PageRange(1, 2));
        await Assert.That(ranges[1]).IsEqualTo(new PageRange(4, 4));
    }

    [Test]
    public async Task Parse_ZeroPage_Throws()
    {
        var exception = Assert.ThrowsExactly<ArgumentException>(() => PageRangeParser.Parse("0"));
        await Assert.That(exception.Message).Contains("greater than zero", StringComparison.OrdinalIgnoreCase);
    }

    [Test]
    public async Task Parse_ReverseRange_Throws()
    {
        var exception = Assert.ThrowsExactly<ArgumentException>(() => PageRangeParser.Parse("5-2"));
        await Assert.That(exception.Message).Contains("less than or equal", StringComparison.OrdinalIgnoreCase);
    }

    [Test]
    public async Task Parse_OverlappingRanges_Throws()
    {
        var exception = Assert.ThrowsExactly<ArgumentException>(() => PageRangeParser.Parse("-5,4-"));
        await Assert.That(exception.Message).Contains("overlap", StringComparison.OrdinalIgnoreCase);
    }

    [Test]
    public async Task Parse_MalformedToken_Throws()
    {
        var exception = Assert.ThrowsExactly<ArgumentException>(() => PageRangeParser.Parse("1-2-3"));
        await Assert.That(exception.Message).Contains("Invalid range token", StringComparison.OrdinalIgnoreCase);
    }
}
