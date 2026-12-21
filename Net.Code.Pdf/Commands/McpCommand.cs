using Net.Code.Pdf.Mcp;

namespace Net.Code.Pdf.Commands;

/// <summary>
/// The <c>mcp</c> command: runs the MCP server (<see cref="NetPdfMcpServer"/>) on stdin and stdout until stdin closes
/// or the command is cancelled. Messages go to the error writer (stderr): stdout carries the protocol only.
/// </summary>
internal sealed class McpCommand(TextWriter? error = null)
{
    private TextWriter Error => error ?? Console.Error;

    public async Task<int> RunAsync(string? root, bool allowWrite, CancellationToken cancellationToken = default)
    {
        McpRoot confinedRoot;
        try
        {
            confinedRoot = new McpRoot(string.IsNullOrWhiteSpace(root) ? Directory.GetCurrentDirectory() : root);
        }
        catch (Exception ex) when (ex is IOException or ArgumentException or UnauthorizedAccessException)
        {
            await Error.WriteLineAsync(ex.Message).ConfigureAwait(false);
            return 1;
        }

        try
        {
            await using var input = Console.OpenStandardInput();
            await using var output = Console.OpenStandardOutput();
            await NetPdfMcpServer.RunAsync(input, output, Error, confinedRoot, allowWrite, cancellationToken).ConfigureAwait(false);
            return 0;
        }
        catch (OperationCanceledException)
        {
            return 0;
        }
        catch (Exception ex)
        {
            await Error.WriteLineAsync(ex.Message).ConfigureAwait(false);
            return 1;
        }
    }
}
