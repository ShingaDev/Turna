using System.Net;
using System.Net.Sockets;
using System.Text;
using Turna.Core;

internal static partial class Suite
{
    private static async Task UpdateTests()
    {
        static MemoryStream Hosts(string body)
        {
            var file = new MemoryStream();
            file.Write(Encoding.UTF8.GetBytes(body));
            return file;
        }
        Test("Temporary update mapping round-trips hosts bytes with and without the final newline", () =>
        {
            foreach (string file in new[] { "", "# local\n", "\uFEFF# kullanıcı\r\n", "127.0.0.1 localhost",
                         "127.0.0.2 example.com # updates.discord.com" })
            {
                using var hosts = Hosts(file);
                var original = hosts.ToArray();
                UpdateHosts.Add(hosts);
                Require(Encoding.UTF8.GetString(hosts.ToArray()).Contains("127.0.0.27 updates.discord.com # Turna"));
                Reject<InvalidOperationException>(() => UpdateHosts.Add(hosts));
                Require(UpdateHosts.Remove(hosts) && !UpdateHosts.Remove(hosts));
                Require(hosts.ToArray().SequenceEqual(original));
            }
        });
        Test("Existing entries and binary files stay unchanged", () =>
        {
            foreach (var line in new[] { "0.0.0.0\tUPDATES.Discord.Com. # managed",
                         "\uFEFF10.0.0.1 alias updates.discord.com", "::1 updates.discord.com" })
            {
                using var hosts = Hosts(line);
                var original = hosts.ToArray();
                Reject<InvalidOperationException>(() => UpdateHosts.Add(hosts));
                Require(hosts.ToArray().SequenceEqual(original));
            }
            using var binary = Hosts("a\0b");
            Reject<IOException>(() => UpdateHosts.Add(binary));
        });
        Test("Cleanup keeps independent edits made during an update", () =>
        {
            using var hosts = Hosts("# Original\n");
            UpdateHosts.Add(hosts);
            hosts.Write("127.0.0.4 another.example\r\n"u8);
            hosts.Position = 0;
            hosts.Write("# Modified"u8);
            Require(UpdateHosts.Remove(hosts));
            Require(Encoding.UTF8.GetString(hosts.ToArray()) == "# Modified\n127.0.0.4 another.example\r\n");
        });

        Test("Appended entries stay on their own line when the original file lacked a newline", () =>
        {
            using var hosts = Hosts("127.0.0.1 localhost");
            UpdateHosts.Add(hosts);
            hosts.Write("127.0.0.4 another.example\r\n"u8);
            Require(UpdateHosts.Remove(hosts));
            Require(Encoding.UTF8.GetString(hosts.ToArray()) == "127.0.0.1 localhost\r\n127.0.0.4 another.example\r\n");
            using var foreign = Hosts("# Turna temporary update\r\n");
            Reject<InvalidOperationException>(() => UpdateHosts.Add(foreign));
        });

        await Test("Raw updater listener forwards only to the fixed origin and releases the port", async () =>
        {
            using var server = new TcpListener(IPAddress.Loopback, 0);
            server.Start();
            var local = new LocalDialer(((IPEndPoint)server.LocalEndpoint).Port);
            await using var session = new Session(Scope.Desktop, Resolver.Google, 0, local, Ready);
            session.Start();
            await using var bridge = session.StartBridge(Route.SecureRecords, 0);
            int port = bridge.Port;
            Require(!Domains.IsPublic(IPAddress.Parse(Session.UpdateBridge.Address)));
            using var client = new TcpClient();
            await client.ConnectAsync(IPAddress.Parse(Session.UpdateBridge.Address), port);
            using var remote = await server.AcceptTcpClientAsync();
            Require(local.LastHost == Session.UpdateBridge.Host && local.LastPort == 443);
            var bytes = new byte[] { 22, 3, 1, 0, 5, 1, 0, 0, 1, 42 };
            await client.GetStream().WriteAsync(bytes);
            var copy = new byte[bytes.Length];
            await remote.GetStream().ReadExactlyAsync(copy);
            Require(bytes.SequenceEqual(copy));
            await remote.GetStream().WriteAsync("pong"u8.ToArray());
            var reply = new byte[4];
            await client.GetStream().ReadExactlyAsync(reply);
            Require(reply.AsSpan().SequenceEqual("pong"u8));
            await bridge.DisposeAsync();
            using var replacement = new TcpListener(IPAddress.Parse(Session.UpdateBridge.Address), port);
            replacement.Start();
        });
    }
}
