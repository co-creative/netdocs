using System.Text.Json;

namespace Net.Code.Pdf.Mcp;

/// <summary>
/// Lets the server answer every request it has read before it stops at the end of its input. The SDK ends the session
/// as soon as the input ends, dropping requests still in progress; so the input stream holds back its end until the
/// output has carried as many responses as the input carried requests (or <see cref="DrainTimeout"/> passes). That
/// makes <c>printf '...' | netpdf mcp</c> answer every line. Messages are counted per line (newline-delimited JSON).
/// </summary>
internal sealed class DrainingStreams
{
    public static readonly TimeSpan DrainTimeout = TimeSpan.FromSeconds(30);

    private int _requests;
    private int _responses;

    public DrainingStreams(Stream input, Stream output)
    {
        Input = new CountingStream(input, this, isInput: true);
        Output = new CountingStream(output, this, isInput: false);
    }

    public Stream Input { get; }

    public Stream Output { get; }

    private void Count(ReadOnlySpan<byte> line, bool isInput)
    {
        try
        {
            using var document = JsonDocument.Parse(line.ToArray());
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("id", out _))
            {
                return;
            }

            var isRequest = root.TryGetProperty("method", out _);
            if (isInput && isRequest)
            {
                Interlocked.Increment(ref _requests);
            }
            else if (!isInput && !isRequest)
            {
                Interlocked.Increment(ref _responses);
            }
        }
        catch (JsonException)
        {
            // Not a message; the SDK answers it with a parse error, which isn't counted on either side.
        }
    }

    private async Task DrainAsync(CancellationToken cancellationToken)
    {
        var deadline = DateTime.UtcNow + DrainTimeout;
        while (Volatile.Read(ref _responses) < Volatile.Read(ref _requests) && DateTime.UtcNow < deadline)
        {
            await Task.Delay(20, cancellationToken).ConfigureAwait(false);
        }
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
