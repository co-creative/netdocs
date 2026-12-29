using System.Buffers;
using System.Globalization;
using System.Text;
using Net.Code.Pdf.Templating.Rendering.Pdf;

namespace Net.Code.Pdf.UnitTests;

public sealed class PdfNumberTests
{
    [Test]
    [Arguments(0, "0")]
    [Arguments(-0.000001, "0")]
    [Arguments(0.000005, "0.00001")]
    [Arguments(-12.5, "-12.5")]
    [Arguments(841.8897637795, "841.88976")]
    [Arguments(1000000, "1000000")]
    public async Task WritesNumbersWithoutExponentAndWithFiveDecimals(double value, string expected)
    {
        await Assert.That(PdfNumber.Format(value)).IsEqualTo(expected);
    }

    // Longer than the space a number usually needs.
    [Test]
    [Arguments(1e300)]
    [Arguments(double.MinValue)]
    public async Task WritesTheLargestNumbers(double value)
    {
        var output = new ArrayBufferWriter<byte>();
        PdfNumber.Write(output, value);
        await Assert.That(Encoding.ASCII.GetString(output.WrittenSpan)).IsEqualTo(value.ToString("0.#####", CultureInfo.InvariantCulture));
    }

    [Test]
    public void RejectsWhatIsNoNumber()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => PdfNumber.Format(double.NaN));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => PdfNumber.Format(double.PositiveInfinity));
    }
}
