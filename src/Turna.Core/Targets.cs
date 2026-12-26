using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace Turna.Core;

public enum Service { Discord, Roblox, Custom }
public enum Check { Web, GatewayApi, Avatar, Socket, Tls, Manifest }
public enum Resolver { Cloudflare, Google, SystemOnly }
public enum Route { Direct, SecureDns, SecureSplit, SystemSplit, SecureRecords, SystemRecords }
public enum Outcome { Ready, HttpStatus, UnexpectedContent, Dns, Tcp, Certificate, Timeout, Socket, Transport }

public sealed record Target(Service Service, string Host, string Path = "/", Check Check = Check.Web, int Port = 443)
{
    public static readonly Target[] Discord =
    [
        new(Service.Discord, "discord.com", "/api/v10/gateway", Check.GatewayApi),
        new(Service.Discord, "gateway.discord.gg", "/?v=10&encoding=json", Check.Socket),
        new(Service.Discord, "cdn.discordapp.com", "/embed/avatars/0.png", Check.Avatar),
        new(Service.Discord, "updates.discord.com",
            "/distributions/app/manifests/latest?channel=stable&platform=win&arch=x64", Check.Manifest),
        new(Service.Discord, "stable.dl2.discordapp.net", Check: Check.Tls)
    ];

    public static readonly Target Roblox = new(Service.Roblox, "www.roblox.com");
    public static Target Custom(string host) => new(Service.Custom, Domains.Normalize(host));
}

public static class Domains
{
    public static string Normalize(string value)
    {
        var host = value.Trim();
        if (host.EndsWith('.')) host = host[..^1];
        if (host.Length is < 3 or > 253 || host.Any(c => char.IsWhiteSpace(c) || char.IsControl(c)))
            throw new FormatException("Alan adı geçersiz.");
        try { host = new IdnMapping { UseStd3AsciiRules = true }.GetAscii(host).ToLowerInvariant(); }
        catch (ArgumentException) { throw new FormatException("Alan adı geçersiz."); }

        var labels = host.Split('.');
        if (host.Length > 253 || labels.Length < 2 || labels[^1].All(char.IsAsciiDigit)
            || labels[^1] is "localhost" or "local" or "internal" or "lan" or "home" or "onion" or "arpa"
            || labels.Any(label => label.Length is 0 or > 63 || label[0] == '-' || label[^1] == '-'
                || label.Any(c => !char.IsAsciiLetterOrDigit(c) && c != '-')) || IPAddress.TryParse(host, out _))
            throw new FormatException("URL veya IP yerine bir alan adı girin.");
        return host;
    }

    private static readonly IPNetwork[] Excluded = new[]
    {
        "0.0.0.0/8", "10.0.0.0/8", "100.64.0.0/10", "127.0.0.0/8", "169.254.0.0/16",
        "172.16.0.0/12", "192.0.0.0/24", "192.0.2.0/24", "192.88.99.0/24", "192.168.0.0/16",
        "198.18.0.0/15", "198.51.100.0/24", "203.0.113.0/24", "224.0.0.0/3",
        "2001::/23", "2001:db8::/32", "2002::/16", "3fff::/20"
    }.Select(IPNetwork.Parse).ToArray();

    private static readonly IPNetwork V6Global = IPNetwork.Parse("2000::/3");

    public static bool IsPublic(IPAddress address)
    {
        if (address.IsIPv4MappedToIPv6) address = address.MapToIPv4();
        if (address.AddressFamily == AddressFamily.InterNetworkV6
            && (address.ScopeId != 0 || !V6Global.Contains(address))) return false;
        return !Excluded.Any(range => range.Contains(address));
    }
}

public sealed class Scope
{
    private static readonly string[] DiscordRoots =
    [
        "discord.com", "discord.gg", "discordapp.com", "discordapp.net", "discord.media",
        "discordcdn.com", "discord.dev", "discord.gift", "dis.gd", "discordstatus.com"
    ];

    private static readonly string[] RobloxRoots = ["roblox.com", "rbxcdn.com"];
    internal static readonly Scope Desktop = new(true, false, null);
    private readonly string[] roots;
    private readonly string? exact;

    public Scope(bool discord, bool roblox, string? custom)
    {
        HasDiscord = discord;
        roots = [.. discord ? DiscordRoots : [], .. roblox ? RobloxRoots : []];
        if (custom != null) exact = Domains.Normalize(custom);
        if (roots.Length == 0 && exact == null)
            throw new ArgumentException("En az bir hedef seçin.");
        Targets = [.. discord ? Target.Discord : [], .. roblox ? new[] { Target.Roblox } : [],
            .. exact != null && !(discord && Target.Discord.Any(t => t.Host == exact))
                && !(roblox && Target.Roblox.Host == exact) ? new[] { Target.Custom(exact) } : []];
    }

    public IReadOnlyList<Target> Targets { get; }

    private bool InFamily(string host) =>
        roots.Any(r => host == r || host.EndsWith("." + r, StringComparison.Ordinal));

    public bool HasDiscord { get; }
    public static bool IsVoiceHost(string normalizedHost) =>
        normalizedHost.EndsWith(".discord.media", StringComparison.Ordinal);

    public bool Allows(string normalizedHost, int port = 443) => port switch
    {
        443 => normalizedHost == exact || InFamily(normalizedHost),
        2048 => HasDiscord && IsVoiceHost(normalizedHost),
        _ => false
    };

    // Only DNS labels validated by Normalize() can be embedded in the PAC script.
    public string CreatePac(int port)
    {
        var script = new StringBuilder("function FindProxyForURL(url,host){\n");
        script.AppendLine("host=host.toLowerCase().replace(/\\.$/,'');");
        script.AppendLine("if(!/^(https|wss):/i.test(url))return 'DIRECT';");
        var rules = roots.Select(r => $"host==='{r}'||dnsDomainIs(host,'.{r}')").ToList();
        if (exact != null) rules.Add($"host==='{exact}'");
        script.AppendLine($"if({string.Join("||", rules)})return 'PROXY 127.0.0.1:{port}';");
        return script.Append("return 'DIRECT';\n}").ToString();
    }
}
