using System.Buffers.Binary;
using System.Text;

namespace Turna.Core;

// Two ways of delivering the opening handshake. TLS remains end-to-end.
// All following writes pass through unchanged.
internal sealed class OpeningStream(Stream inner, string host, bool records = false) : Stream
{
    private bool first = true;
    private MemoryStream? pending;

    // RFC 8446 §5.1. Reframe only the initial plaintext ClientHello.
    // The handshake bytes, supported versions and cryptographic parameters never change.
    internal static byte[]? Reframe(ReadOnlySpan<byte> input, string host)
    {
        if (input.Length < 10 || input[0] != 22 || input[1] != 3 || input[2] > 3 || input[5] != 1)
            return null;
        int length = BinaryPrimitives.ReadUInt16BigEndian(input[3..]);
        if (length is < 5 or > 16384 || input.Length < length + 5) return null;
        int cut = Cut(input[..(5 + length)], host) - 5;
        if (cut <= 0 || cut >= length) cut = Math.Min(6, length / 2);
        byte[] output = new byte[input.Length + 5];
        input[..(5 + cut)].CopyTo(output);
        BinaryPrimitives.WriteUInt16BigEndian(output.AsSpan(3), (ushort)cut);
        var second = output.AsSpan(5 + cut);
        input[..3].CopyTo(second);
        BinaryPrimitives.WriteUInt16BigEndian(second[3..], (ushort)(length - cut));
        input[(5 + cut)..].CopyTo(second[5..]);
        return output;
    }

    private static bool MoreNeeded(ReadOnlySpan<byte> input)
    {
        if (input[0] != 22) return false;
        if (input.Length < 5) return true;
        int len = BinaryPrimitives.ReadUInt16BigEndian(input[3..]);
        return len is >= 5 and <= 16384 && input.Length < len + 5;
    }

    internal static int Cut(ReadOnlySpan<byte> bytes, string host)
    {
        if (bytes.Length < 3 || bytes[0] != 0x16 || bytes[1] != 0x03) return 0;
        var name = Encoding.ASCII.GetBytes(host);
        int i = bytes[..Math.Min(16384, bytes.Length)].IndexOf(name);
        return i < 0 ? 2 : i + name.Length / 2;
    }

    public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken ct = default)
    {
        if (first && !buffer.IsEmpty)
        {
            if (records)
            {
                if (pending != null)
                {
                    pending.Write(buffer.Span);
                    buffer = pending.GetBuffer().AsMemory(0, (int)pending.Length);
                }
                if (MoreNeeded(buffer.Span))
                {
                    if (pending == null)
                    {
                        pending = new MemoryStream();
                        pending.Write(buffer.Span);
                    }
                    return;
                }
                first = false;
                var framed = Reframe(buffer.Span, host);
                await inner.WriteAsync(framed ?? buffer, ct).ConfigureAwait(false);
                pending?.Dispose();
                pending = null;
                return;
            }
            first = false;
            var at = Cut(buffer.Span, host);
            if (at > 0)
            {
                await inner.WriteAsync(buffer[..at], ct).ConfigureAwait(false);
                await Task.Delay(2, ct).ConfigureAwait(false);
                buffer = buffer[at..];
            }
        }
        await inner.WriteAsync(buffer, ct).ConfigureAwait(false);
    }

    public override void Write(byte[] buffer, int offset, int count) =>
        WriteAsync(buffer.AsMemory(offset, count)).AsTask().GetAwaiter().GetResult();
    public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken ct) =>
        WriteAsync(buffer.AsMemory(offset, count), ct).AsTask();
    public override int Read(byte[] buffer, int offset, int count) => inner.Read(buffer, offset, count);
    public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken ct = default) =>
        inner.ReadAsync(buffer, ct);
    public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken ct) =>
        inner.ReadAsync(buffer, offset, count, ct);
    public override bool CanRead => inner.CanRead;
    public override bool CanWrite => inner.CanWrite;
    public override bool CanSeek => false;
    public override long Length => throw new NotSupportedException();
    public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
    public override void SetLength(long value) => throw new NotSupportedException();
    public override void Flush() => inner.Flush();
    public override Task FlushAsync(CancellationToken ct) => inner.FlushAsync(ct);
    protected override void Dispose(bool disposing)
    {
        if (disposing) { pending?.Dispose(); inner.Dispose(); }
        base.Dispose(disposing);
    }
}
