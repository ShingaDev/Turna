using System.Net;
using System.Net.Sockets;
using Turna.Core;

internal static partial class Suite
{
    private static async Task VoiceProbeTests()
    {
        var ipv4 = Convert.FromHexString("0101000C2112A442000102030405060708090A0B002000080001AF1122334455");
        var id = ipv4[8..20];
        Test("STUN validates IPv4, IPv6 and padded optional attributes", () =>
        {
            Require(VoiceProbe.IsSuccess(ipv4, id));
            byte[] ipv6 = [.. ipv4[..20], 0x80, 0x22, 0, 1, 81, 0, 0, 0, 0, 32, 0, 20, 0, 2, 1, 2, .. new byte[16]];
            ipv6[3] = 32;
            Require(VoiceProbe.IsSuccess(ipv6, id));
        });
        Test("STUN rejects wrong transactions, headers, missing addresses and malformed lengths", () =>
        {
            for (var length = 0; length < ipv4.Length; length++)
                Require(!VoiceProbe.IsSuccess(ipv4.AsSpan(0, length), id));
            foreach (int index in new[] { 0, 1, 2, 3, 4, 8, 19, 21, 22, 23, 25 })
            {
                var bad = ipv4.ToArray();
                bad[index] ^= 1;
                Require(!VoiceProbe.IsSuccess(bad, id));
            }
            byte[] truncated = [.. ipv4, 0x80, 0x22, 0, 4];
            truncated[3] = 16;
            Require(!VoiceProbe.IsSuccess(truncated, id));
            byte[] unknownRequired = [.. ipv4, 0x7f, 0xff, 0, 0];
            unknownRequired[3] = 16;
            Require(!VoiceProbe.IsSuccess(unknownRequired, id));
        });
        await Test("UDP round trip uses a fresh transaction and only reports RTT on a matching response", async () =>
        {
            using var server = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
            var endpoint = (IPEndPoint)server.Client.LocalEndPoint!;
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(3));
            byte[]? previous = null;
            foreach (var valid in new[] { true, false })
            {
                var pending = VoiceProbe.ExchangeAsync(endpoint, timeout.Token);
                var request = await server.ReceiveAsync(timeout.Token);
                Require(request.Buffer.Length == 20 && request.Buffer[..8].SequenceEqual(
                    Convert.FromHexString("000100002112A442")));
                Require(previous == null || !previous.SequenceEqual(request.Buffer));
                previous = request.Buffer;
                var reply = ipv4.ToArray();
                request.Buffer[8..].CopyTo(reply, 8);
                if (!valid) reply[8] ^= 1;
                await server.SendAsync(reply, request.RemoteEndPoint, timeout.Token);
                var result = await pending;
                Require(valid ? result.Reachable && result.Milliseconds >= 0
                    : result.Status == VoiceProbeStatus.InvalidResponse && result.Milliseconds == null);
            }
        });
        await Test("UDP preflight respects cancellation before DNS and during receive", async () =>
        {
            using var server = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
            using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(3));
            var pending = VoiceProbe.ExchangeAsync((IPEndPoint)server.Client.LocalEndPoint!, stop.Token);
            await server.ReceiveAsync(stop.Token);
            stop.Cancel();
            try { await pending; throw new InvalidOperationException(); }
            catch (OperationCanceledException) { }
            try { await VoiceProbe.RunAsync(stop.Token); throw new InvalidOperationException(); }
            catch (OperationCanceledException) { }
        });
    }
}
