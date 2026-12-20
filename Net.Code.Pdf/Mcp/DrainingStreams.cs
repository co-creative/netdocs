using System.Text.Json;

namespace Net.Code.Pdf.Mcp;

/// <summary>
/// Lets the server answer every request it has read before it stops at the end of its input. The SDK ends the session
/// as soon as the input ends, dropping requests still in progress; so the input stream holds back its end until every
/// request it carried is settled: answered, or cancelled by the client (<c>notifications/cancelled</c>, which the server
/// doesn't answer). Only requests with a valid id (a string or a number) are waited for: the SDK drops the others.
/// <see cref="DrainTimeout"/> is a safety net for a request that is never settled. That makes
/// <c>printf '...' | netpdf mcp</c> answer every line. Messages are read per line (newline-delimited JSON).
/// </summary>
internal sealed class DrainingStreams
{
    public static readonly TimeSpan DrainTimeout = TimeSpan.FromSeconds(30);

    // Pending request ids (raw JSON, so 1 and "1" differ), with how many requests used each.
    private readonly Dictionary<string, int> _pending = new(StringComparer.Ordinal);
    private TaskCompletionSource _settled = NewSettled();

    public DrainingStreams(Stream input, Stream output)
    {
        Input = new CountingStream(input, this, isInput: true);
        Output = new CountingStream(output, this, isInput: false);
    }

    public Stream Input { get; }

    public Stream Output { get; }

    private static TaskCompletionSource NewSettled() => new(TaskCreationOptions.RunContinuationsAsynchronously);

    private void Count(ReadOnlySpan<byte> line, bool isInput)
    {
        try
        {
            using var document = JsonDocument.Parse(line.ToArray());
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return;
            }

            var isRequest = root.TryGetProperty("method", out var method);
            if (isInput && isRequest && IdOf(root) is { } id)
            {
                Track(id);
            }
            else if (isInput && method.ValueKind == JsonValueKind.String &&
                method.ValueEquals("notifications/cancelled") &&
                root.TryGetProperty("params", out var parameters) && parameters.ValueKind == JsonValueKind.Object &&
                parameters.TryGetProperty("requestId", out var cancelled) && KeyOf(cancelled) is { } cancelledId)
            {
                Settle(cancelledId);
            }
            else if (!isInput && !isRequest && IdOf(root) is { } answered)
            {
                Settle(answered);
            }
        }
        catch (JsonException)
        {
            // Not a message; the SDK answers it with a parse error, which isn't counted on either side.
        }
    }

    private static string? IdOf(JsonElement message) =>
        message.TryGetProperty("id", out var id) ? KeyOf(id) : null;

    private static string? KeyOf(JsonElement id) =>
        id.ValueKind is JsonValueKind.String or JsonValueKind.Number ? id.GetRawText() : null;

    private void Track(string id)
    {
        lock (_pending)
        {
            if (_pending.Count == 0)
            {
                _settled = NewSettled();
            }

            _pending[id] = _pending.GetValueOrDefault(id) + 1;
        }
    }

    private void Settle(string id)
    {
        lock (_pending)
        {
            if (!_pending.TryGetValue(id, out var count))
            {
                return;
            }

            if (count > 1)
            {
                _pending[id] = count - 1;
                return;
            }

            _pending.Remove(id);
            if (_pending.Count == 0)
            {
                _settled.TrySetResult();
            }
        }
    }

    private async Task DrainAsync(CancellationToken cancellationToken)
    {
        Task settled;
        lock (_pending)
        {
            settled = _pending.Count == 0 ? Task.CompletedTask : _settled.Task;
        }

        await Task.WhenAny(settled, Task.Delay(DrainTimeout, cancellationToken)).ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();
    }

    private sealed class CountingStream(Stream inner, DrainingStreams owner, bool isInput) : Stream
    {
        private readonly List<byte> _line = [];

        public override bool CanRead => isInput;

        public override bool CanSeek => false;

        public override bool CanWrite => !isInput;

        public override long Length => throw new NotSupportedException();

        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

        public override void Flush() => inner.Flush();

        public override Task FlushAsync(CancellationToken cancellationToken) => inner.FlushAsync(cancellationToken);

        public override int Read(byte[] buffer, int offset, int count) =>
            ReadAsync(buffer.AsMemory(offset, count)).AsTask().GetAwaiter().GetResult();

        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
            ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            var read = await inner.ReadAsync(buffer, cancellationToken).ConfigureAwait(false);
            if (read == 0)
            {
                Observe(ReadOnlySpan<byte>.Empty, end: true);
                await owner.DrainAsync(cancellationToken).ConfigureAwait(false);
                return 0;
            }

            Observe(buffer.Span[..read], end: false);
            return read;
        }

        public override void Write(byte[] buffer, int offset, int count)
        {
            inner.Write(buffer, offset, count);
            Observe(buffer.AsSpan(offset, count), end: false);
        }

        public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
            WriteAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

        public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
        {
            await inner.WriteAsync(buffer, cancellationToken).ConfigureAwait(false);
            Observe(buffer.Span, end: false);
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        // Collects whole lines and counts each. A last line without its newline isn't counted: the SDK reads it only
        // after the end, which the drain holds back.
        private void Observe(ReadOnlySpan<byte> bytes, bool end)
        {
            lock (_line)
            {
                foreach (var b in bytes)
                {
                    if (b == (byte)'\n')
                    {
                        Complete();
                    }
                    else
                    {
                        _line.Add(b);
                    }
                }

                if (end)
                {
                    _line.Clear();
                }
            }
        }

        private void Complete()
        {
            if (_line.Count != 0)
            {
                owner.Count(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(_line), isInput);
                _line.Clear();
            }
        }
    }
}
