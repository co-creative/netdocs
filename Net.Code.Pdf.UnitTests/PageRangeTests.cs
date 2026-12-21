using Net.Code.Pdf.Models;

namespace Net.Code.Pdf.UnitTests;

public class PageRangeTests
{
    [Test]
    public async Task Length_ComputesInclusivePageCount()
    {
        var range = new PageRange(4, 7);

        await Assert.That(range.Length).IsEqualTo(4);
    }
}
