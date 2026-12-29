using Net.Code.Pdf.Templating.IO;

namespace Net.Code.Pdf.UnitTests;

public sealed class ReusedBufferTests
{
    [Test]
    public async Task KeepsWhatIsWrittenWhileItGrowsPastWhatIsReused()
    {
        var expected = new byte[(ReusedBuffer.MaximumReused * 2) + 7];
        new Random(1).NextBytes(expected);

        using var buffer = new ReusedBuffer();
        for (var start = 0; start < expected.Length;)
        {
            var part = expected.AsSpan(start, Math.Min(1 + (start / 2), expected.Length - start));
            if (start % 2 == 0)
            {
                buffer.Write(part);
            }
            else
            {
                part.CopyTo(buffer.GetSpan(part.Length));
                buffer.Advance(part.Length);
            }

            start += part.Length;
        }

        await Assert.That(buffer.WrittenSpan.SequenceEqual(expected)).IsTrue();
    }

    [Test]
    public async Task StartsEmptyAfterResetAndDispose()
    {
        var buffer = new ReusedBuffer();
        buffer.Write([1, 2, 3]);
        buffer.Reset();
        await Assert.That(buffer.Length).IsEqualTo(0);

        buffer.Write([4]);
        await Assert.That(buffer.WrittenSpan.ToArray()).IsEquivalentTo(new byte[] { 4 });

        buffer.Dispose();
        buffer.Dispose();
        await Assert.That(buffer.Length).IsEqualTo(0);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => buffer.Advance(1));
    }
}
