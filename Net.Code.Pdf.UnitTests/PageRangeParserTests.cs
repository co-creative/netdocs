using Net.Code.Pdf.Models;
using Net.Code.Pdf.Parsing;

namespace Net.Code.Pdf.UnitTests;

public sealed class PageRangeParserTests
{
    [Fact]
    public void Parse_TokenWithTwoDashes_Throws()
    {
        var exception = Assert.Throws<ArgumentException>(() => PageRangeParser.Parse("1-2-3"));

        Assert.Contains("Invalid range token '1-2-3'", exception.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("+3", "+3")]
    [InlineData("1-+3", "+3")]
    [InlineData("abc", "abc")]
    [InlineData("1-x", "x")]
    [InlineData("2.5", "2.5")]
    [InlineData("0x10", "0x10")]
    [InlineData("99999999999", "99999999999")]
    public void Parse_NotAPageNumber_Throws(string ranges, string value)
    {
        var exception = Assert.Throws<ArgumentException>(() => PageRangeParser.Parse(ranges));

        Assert.Contains($"'{value}' is not a valid page number", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Parse_ValidCsvRanges_ReturnsExpectedRanges()
    {
        var ranges = PageRangeParser.Parse("1-3,5,8-10");

        Assert.Equal(3, ranges.Count);
        Assert.Equal(new PageRange(1, 3), ranges[0]);
        Assert.Equal(new PageRange(5, 5), ranges[1]);
        Assert.Equal(new PageRange(8, 10), ranges[2]);
    }

    [Fact]
    public void Parse_OpenStartRange_Works()
    {
        var ranges = PageRangeParser.Parse("-5");

        Assert.Single(ranges);
        Assert.Equal(new PageRange(1, 5), ranges[0]);
    }

    [Fact]
    public void Parse_OpenEndRange_Works()
    {
        var ranges = PageRangeParser.Parse("5-");

        Assert.Single(ranges);
        Assert.Equal(new PageRange(5, int.MaxValue), ranges[0]);
    }

    [Fact]
    public void Parse_AllPagesToken_Works()
    {
        var ranges = PageRangeParser.Parse("-");

        Assert.Single(ranges);
        Assert.Equal(new PageRange(1, int.MaxValue), ranges[0]);
    }

    [Fact]
    public void Parse_TrimmedInput_Works()
    {
        var ranges = PageRangeParser.Parse(" 1 - 2 , 4 ");

        Assert.Equal(2, ranges.Count);
        Assert.Equal(new PageRange(1, 2), ranges[0]);
        Assert.Equal(new PageRange(4, 4), ranges[1]);
    }

    [Fact]
    public void Parse_ZeroPage_Throws()
    {
        var exception = Assert.Throws<ArgumentException>(() => PageRangeParser.Parse("0"));
        Assert.Contains("greater than zero", exception.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Parse_ReverseRange_Throws()
    {
        var exception = Assert.Throws<ArgumentException>(() => PageRangeParser.Parse("5-2"));
        Assert.Contains("less than or equal", exception.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Parse_OverlappingRanges_Throws()
    {
        var exception = Assert.Throws<ArgumentException>(() => PageRangeParser.Parse("-5,4-"));
        Assert.Contains("overlap", exception.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Parse_MalformedToken_Throws()
    {
        var exception = Assert.Throws<ArgumentException>(() => PageRangeParser.Parse("1-2-3"));
        Assert.Contains("Invalid range token", exception.Message, StringComparison.OrdinalIgnoreCase);
    }
}
