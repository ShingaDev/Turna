using System.Net.NetworkInformation;
using System.Windows.Threading;
using Turna.Core;

namespace Turna;

public partial class MainWindow
{
    private readonly DispatcherTimer refreshTimer = new() { Interval = TimeSpan.FromSeconds(3) };
    private bool monitoring;
    private bool offline, stale;
    private bool queuedRefresh;
    private long generation;

    private void WatchNetwork()
    {
        if (monitoring || preferencesFile == null) return;
        monitoring = true;
        NetworkChange.NetworkAvailabilityChanged += NetworkAvailable;
        NetworkChange.NetworkAddressChanged += AddressChanged;
        offline = !NetworkInterface.GetIsNetworkAvailable();
    }

    private void StopMonitoring()
    {
        if (monitoring)
        {
            NetworkChange.NetworkAvailabilityChanged -= NetworkAvailable;
            NetworkChange.NetworkAddressChanged -= AddressChanged;
            monitoring = false;
        }
        refreshTimer.Stop();
        offline = stale = queuedRefresh = false;
        generation++;
    }

    private void NetworkAvailable(object? sender, NetworkAvailabilityEventArgs e) => QueueChange(e.IsAvailable);
    private void AddressChanged(object? sender, EventArgs e) => QueueChange(null);

    private void QueueChange(bool? available)
    {
        if (Dispatcher.HasShutdownStarted) return;
        Dispatcher.InvokeAsync(() =>
        {
            if (!monitoring || closing || session == null) return;
            OnNetworkChanged(available ?? NetworkInterface.GetIsNetworkAvailable());
        });
    }

    internal void OnNetworkChanged(bool available)
    {
        if (session == null || closing || stopping) return;
        offline = !available;
        generation++;
        if (!stale) session.InvalidateNetwork();
        stale = true;
        results = [];
        Rows.Children.Clear();
        JsonButton.IsEnabled = CardButton.IsEnabled = false;
        Trouble.Visibility = System.Windows.Visibility.Collapsed;
        Summary.Text = offline ? "Ağ bağlantısı yok" : "Ağ değişti";
        qualityStop?.Cancel();
        voiceStop?.Cancel();
        UdpResult.Text = "Henüz ölçülmedi";
        UdpResult.Foreground = ColorOf("Muted");
        if (recent.Count > 0) QualityStatus.Text = "Önceki ağın son testi";
        ScheduleRefresh();
    }

    private void ScheduleRefresh()
    {
        Stamp.Text = AutoRefresh.IsChecked == true ? "Yeni bağlantı bekleniyor." : "Bağlantı geldiğinde yeniden ölç.";
        refreshTimer.Stop();
        queuedRefresh = AutoRefresh.IsChecked == true;
        if (!offline && queuedRefresh) refreshTimer.Start();
        ShowNetworkStatus();
        UpdateControls();
    }

    private void ShowNetworkStatus()
    {
        NetworkNotice.Visibility = VisibleWhen(offline || stale);
        NetworkStatus.Text = offline ? "Ağ bağlantısı yok" : "Ağ değişti";
    }

    private async void RecheckNetwork(object? sender, EventArgs e) => await RecheckNetworkAsync();

    internal async Task RecheckNetworkAsync()
    {
        if (checking || repairStop != null || qualityStop != null || stopping) return;
        refreshTimer.Stop();
        if (closing || session == null || offline || !queuedRefresh) return;
        queuedRefresh = false;
        ShowNetworkStatus();
        if (AutoRefresh.IsChecked == true)
            await AssessAsync(session, true);
    }
}
