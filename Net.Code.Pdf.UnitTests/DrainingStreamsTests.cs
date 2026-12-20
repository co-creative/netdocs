using System.Diagnostics;
using System.Text;
using Net.Code.Pdf.Mcp;

namespace Net.Code.Pdf.UnitTests;

public sealed class DrainingStreamsTests
{
    private static readonly TimeSpan Quick = TimeSpan.FromSeconds(5);

    [Theory]
    [InlineData("""{"jsonrpc":"2.0","id":null,"method":"tools/list"}""")]
    [InlineData("""{"jsonrpc":"2.0","method":"tools/list"}""")]
    [InlineData("""[{"jsonrpc":"2.0","id":1,"method":"tools/list"}]""")]
    public async Task EndOfInput_AfterARequestWithoutAValidId_IsNotHeldBack(string line)
    {
        var streams = new DrainingStreams(Input(line), new MemoryStream());

        var elapsed = await ReadToEndAsync(streams.Input);

        Assert.True(elapsed < Quick, $"the end of the input was held back for {elapsed}");
    }

    [Fact]
    public async Task EndOfInput_AfterACancelledRequest_IsNotHeldBack()
    {
        var streams = new DrainingStreams(
            Input(
                """{"jsonrpc":"2.0","id":"r-1","method":"tools/call"}""",
                """{"jsonrpc":"2.0","method":"notifications/cancelled","params":{"requestId":"r-1"}}"""),
            new MemoryStream());

        var elapsed = await ReadToEndAsync(streams.Input);

        Assert.True(elapsed < Quick, $"the end of the input was held back for {elapsed}");
    }

    [Fact]
    public async Task EndOfInput_IsHeldBackUntilTheRequestIsAnswered()
    {
        var streams = new DrainingStreams(Input("""{"jsonrpc":"2.0","id":7,"method":"tools/list"}"""), new MemoryStream());

        var reading = ReadToEndAsync(streams.Input);
        await Task.Delay(200, TestContext.Current.CancellationToken);
        Assert.False(reading.IsCompleted);

        // An answer to another id ("7" is not 7) settles nothing.
        await WriteLineAsync(streams.Output, """{"jsonrpc":"2.0","id":"7","result":{}}""");
        await Task.Delay(100, TestContext.Current.CancellationToken);
        Assert.False(reading.IsCompleted);

        await WriteLineAsync(streams.Output, """{"jsonrpc":"2.0","id":7,"result":{}}""");
        Assert.True(await reading < Quick);
    }

    private static MemoryStream Input(params string[] lines) =>
        new(Encoding.UTF8.GetBytes(string.Concat(lines.Select(line => line + "\n"))));

    private static Task WriteLineAsync(Stream output, string line) =>
        output.WriteAsync(Encoding.UTF8.GetBytes(line + "\n"), TestContext.Current.CancellationToken).AsTask();

    private static async Task<TimeSpan> ReadToEndAsync(Stream input)
    {
        var watch = Stopwatch.StartNew();
        var buffer = new byte[256];
        while (await input.ReadAsync(buffer, TestContext.Current.CancellationToken) != 0)
        {
        }

        return watch.Elapsed;
    }
}
