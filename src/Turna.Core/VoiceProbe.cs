using System.Buffers.Binary;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;

namespace Turna.Core;

public enum VoiceProbeStatus { Reachable, Timeout, Dns, Network, InvalidResponse }

public sealed record VoiceProbeResult(VoiceProbeStatus Status, double? Milliseconds = null)
{
    public bool Reachable => Status == VoiceProbeStatus.Reachable;
}

/// <summary>An opt-in UDP round trip to Cloudflare STUN. This does not test a Discord call.</summary>
public static class VoiceProbe
{
    private const uint Cookie = 0x2112A442;

    public static async Task<VoiceProbeResult> RunAsync(CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        using var budget = CancellationTokenSource.CreateLinkedTokenSource(ct);
        budget.CancelAfter(TimeSpan.FromSeconds(5));
        try
        {
            var addresses = await Dns.GetHostAddressesAsync("stun.cloudflare.com.", budget.Token)
                .ConfigureAwait(false);
            // Try at most one public endpoint per family. Do not send to a private DNS answer.
            var candidates = addresses.Where(Domains.IsPublic).DistinctBy(ip => ip.AddressFamily);
            VoiceProbeResult result = new(VoiceProbeStatus.Dns);
            foreach (var ip in candidates)
            {
                using var attempt = CancellationTokenSource.CreateLinkedTokenSource(budget.Token);
                attempt.CancelAfter(TimeSpan.FromMilliseconds(1800));
                try
                {
                    result = await ExchangeAsync(new IPEndPoint(ip, 3478), attempt.Token).ConfigureAwait(false);
                    if (result.Reachable) return result;
                }
                catch (OperationCanceledException) when (!budget.IsCancellationRequested)
                {
                    result = new(VoiceProbeStatus.Timeout);
                }
                catch (SocketException)
                {
                    result = new(VoiceProbeStatus.Network);
                }
            }
            budget.Token.ThrowIfCancellationRequested();
            return result;
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return new(VoiceProbeStatus.Timeout);
        }
        catch (SocketException)
        {
            ct.ThrowIfCancellationRequested();
            return new(VoiceProbeStatus.Dns);
        }
    }

    internal static async Task<VoiceProbeResult> ExchangeAsync(IPEndPoint endpoint, CancellationToken ct)
    {
        using var udp = new UdpClient(endpoint.AddressFamily);
        udp.Connect(endpoint); // Only accept replies from the selected peer.
        var request = new byte[20];
        request[1] = 1; // STUN Binding request, no attributes.
        BinaryPrimitives.WriteUInt32BigEndian(request.AsSpan(4), Cookie);
        RandomNumberGenerator.Fill(request.AsSpan(8));
        var start = Stopwatch.GetTimestamp();
        await udp.SendAsync(request, ct).ConfigureAwait(false);
        var response = await udp.ReceiveAsync(ct).ConfigureAwait(false);
        var elapsed = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
        return IsSuccess(response.Buffer, request.AsSpan(8))
            ? new(VoiceProbeStatus.Reachable, elapsed)
            : new(VoiceProbeStatus.InvalidResponse);
    }

    // RFC 8489 sections 5, 6.3.3 and 14.2. Never decode or return the mapped address.
    internal static bool IsSuccess(ReadOnlySpan<byte> reply, ReadOnlySpan<byte> transaction)
    {
        if (reply.Length < 20 || reply.Length % 4 != 0 ||
            BinaryPrimitives.ReadUInt16BigEndian(reply) != 0x0101 ||
            BinaryPrimitives.ReadUInt16BigEndian(reply[2..]) != reply.Length - 20 ||
            BinaryPrimitives.ReadUInt32BigEndian(reply[4..]) != Cookie ||
            !reply[8..20].SequenceEqual(transaction)) return false;

        bool mapped = false;
        for (var attributes = reply[20..]; !attributes.IsEmpty;)
        {
            var type = BinaryPrimitives.ReadUInt16BigEndian(attributes);
            var size = BinaryPrimitives.ReadUInt16BigEndian(attributes[2..]);
            int padded = (size + 3) & ~3;
            if (padded > attributes.Length - 4) return false;
            if (type is 0x0020 or 0x0001) // XOR-MAPPED-ADDRESS and legacy MAPPED-ADDRESS
            {
                if (size is not (8 or 20) || attributes[5] != (size == 8 ? 1 : 2)) return false;
                if (type == 0x0020) mapped = true;
            }
            else if (type < 0x8000) return false; // Unknown comprehension-required attribute.
            attributes = attributes[(4 + padded)..];
        }
        return mapped;
    }
}
