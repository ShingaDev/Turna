using System.Net;
using System.Net.Sockets;

namespace Turna.Core;

public sealed partial class Session
{
    private UpdateBridge? bridge;

    public async Task<UpdateBridge> StartUpdateBridgeAsync(CancellationToken ct)
    {
        if (!scope.HasDiscord || pump == null) throw new InvalidOperationException("Önce Discord oturumu başlat.");
        var result = await routes.ResolveAsync(UpdateBridge.Host, ct).ConfigureAwait(false);
        if (!result.Ready) throw new InvalidOperationException("Güncelleme listesi alınamadı. Önce bağlantıyı yeniden ölç.");
        // Pin a validated route independent of Windows DNS for the lifetime of the temporary mapping.
        var candidate = result.Choices
            .Where(c => (c.Route is Route.SecureDns or Route.SecureRecords or Route.SecureSplit) && c.Successes > 0
                && result.Attempts.Last(a => a.Route == c.Route).Outcome == Outcome.Ready)
            .OrderByDescending(c => c.Route == result.Selected.Route)
            .ThenByDescending(c => c.Successes).ThenBy(c => c.MedianMilliseconds).FirstOrDefault();
        if (candidate == null)
            throw new InvalidOperationException("Onarım için Cloudflare veya Google ile çalışan bir bağlantı gerekli.");
        if (candidate.Route != result.Selected.Route &&
            (await new Probes(dialer).MeasureAsync(result.Target, candidate.Route, ct).ConfigureAwait(false)).Outcome != Outcome.Ready)
            throw new InvalidOperationException("Şifreli DNS ile güncelleme listesi doğrulanamadı.");
        return StartBridge(candidate.Route, 443);
    }

    internal UpdateBridge StartBridge(Route route, int port)
    {
        lock (sync)
        {
            ObjectDisposedException.ThrowIf(disposed != 0, this);
            if (bridge is { IsStopped: false }) throw new InvalidOperationException("Onarım zaten açık.");
            return bridge = new UpdateBridge(this, route, port);
        }
    }

    public sealed class UpdateBridge : IAsyncDisposable
    {
        public const string Host = "updates.discord.com";
        public const string Address = "127.0.0.27";
        private readonly TcpListener local;
        private readonly Task accept;
        private readonly CancellationTokenSource cancel;
        private int stopped;

        internal bool IsStopped => Volatile.Read(ref stopped) != 0;
        internal int Port => ((IPEndPoint)local.LocalEndpoint).Port;

        internal UpdateBridge(Session owner, Route route, int port)
        {
            local = new TcpListener(IPAddress.Parse(Address), port) { ExclusiveAddressUse = true };
            try { local.Start(16); }
            catch { local.Dispose(); throw; }
            cancel = CancellationTokenSource.CreateLinkedTokenSource(owner.stop.Token);
            accept = owner.AcceptAsync(local, true, cancel.Token, route);
        }

        public async ValueTask DisposeAsync()
        {
            if (Interlocked.Exchange(ref stopped, 1) != 0) return;
            await cancel.CancelAsync().ConfigureAwait(false);
            local.Stop();
            await accept.ConfigureAwait(false);
            cancel.Dispose();
        }
    }
}
