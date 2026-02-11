using Net.Code.Pdf.Models;

namespace Net.Code.Pdf.UnitTests;

public class PageRangeTests
{
    [Fact]
    public void Length_ComputesInclusivePageCount()
    {
        var range = new PageRange(4, 7);

        Assert.Equal(4, range.Length);
    }
}
