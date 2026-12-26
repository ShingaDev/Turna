using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Net.Sockets;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Turna.Core;
using Forms = System.Windows.Forms;

namespace Turna;

public partial class MainWindow : Window
{
    private readonly DispatcherTimer tick = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly DispatcherTimer toast = new() { Interval = TimeSpan.FromSeconds(9) };
    private readonly Queue<double> history = new(41);
    private Forms.NotifyIcon? tray;
    private Session? session;
    private bool checking, closing;
    private long lastBytes, lastTime;
    private string? selectedSite;
    private Resolver provider;
    private bool externalTool;
    private Result[] results = [];

    public MainWindow()
    {
        InitializeComponent();
        Height = Math.Min(Height, Math.Max(MinHeight, SystemParameters.WorkArea.Height));
        tick.Tick += (_, _) => RefreshTraffic();
        toast.Tick += (_, _) => Dismiss();
        StateChanged += (_, _) =>
        {
            FrameRoot.Margin = new Thickness(WindowState == WindowState.Maximized ? 7 : 0);
            MaxButton.Content = WindowState == WindowState.Maximized ? "\uE923" : "\uE922";
        };
        ResetStats();
        UpdateControls();
        ShowComparisonRows();
        if (Environment.GetCommandLineArgs().Skip(1).Contains("--discord", StringComparer.OrdinalIgnoreCase))
            ContentRendered += LaunchOnFirstRender;
        NetworkNotice.Visibility = VisibleWhen(OtherNetworkToolRunning());
    }

    private void LaunchOnFirstRender(object? sender, EventArgs e)
    {
        ContentRendered -= LaunchOnFirstRender;
        LaunchDesktop(QuickLaunch, new RoutedEventArgs());
    }

    private static bool OtherNetworkToolRunning()
    {
        foreach (var name in new[] { "goodbyedpi", "ciadpi", "winws", "winws2", "wiresock-client" })
        {
            var processes = Process.GetProcessesByName(name);
            foreach (var p in processes) p.Dispose();
            if (processes.Length != 0) return true;
        }
        return false;
    }

    private Brush ColorOf(string key) => (Brush)FindResource(key);

    private void ChangePage(Button link)
    {
        foreach (var (button, view, title) in new[]
        {
            (HomeNav, Home, "Bağlantı"), (ResultsNav, Measurements, "Ölçümler"),
            (VoiceNav, VoicePage, "Sesli sohbet"), (CompareNav, ComparisonPage, "Gelişmiş HTTPS testi"),
            (SettingsNav, Options, "Ayarlar"), (HelpNav, Guide, "Nasıl çalışır?")
        })
        {
            bool current = button == link;
            button.Tag = current || link == CompareNav && button == ResultsNav ? "Current" : "";
            view.Visibility = current ? Visibility.Visible : Visibility.Collapsed;
            if (current) PageTitle.Text = title;
        }
        Scroll.ScrollToHome();
        Dismiss();
    }

    private void Navigate(object sender, RoutedEventArgs e) => ChangePage((Button)sender);
    private void GoHome(object sender, RoutedEventArgs e) => ChangePage(HomeNav);
    private void ShowResults(object sender, RoutedEventArgs e) => ChangePage(ResultsNav);
    private void DomainChanged(object sender, TextChangedEventArgs e) =>
        Hint.Visibility = VisibleWhen(DomainInput.Text.Length == 0);
    private static Visibility VisibleWhen(bool value) => value ? Visibility.Visible : Visibility.Collapsed;

    private void SelectTarget(object sender, RoutedEventArgs e)
    {
        Dismiss();
        int count = new[] { Discord, Roblox, Custom }.Count(c => c.IsChecked == true);
        Selection.Text = $"{count} hedef seçili";
        UpdateControls();
        CustomField.Visibility = VisibleWhen(Custom.IsChecked == true);
        if (sender == Custom && Custom.IsChecked == true) DomainInput.Focus();
    }

    private async void ToggleSession(object sender, RoutedEventArgs e)
    {
        if (session != null) await StopAsync();
        else await BeginAsync();
    }

    private async void Repeat(object sender, RoutedEventArgs e)
    {
        if (session != null && !checking && repairStop == null) await AssessAsync(session, true);
    }

    internal async Task BeginAsync()
    {
        if (session != null || closing || comparisonStop != null) return;
        Dismiss();
        try
        {
            selectedSite = Custom.IsChecked == true ? Domains.Normalize(DomainInput.Text) : null;
            var scope = new Scope(Discord.IsChecked == true, Roblox.IsChecked == true, selectedSite);
            provider = SelectedResolver;
            session = new Session(scope, provider);
            try { session.Start(); }
            catch (SocketException ex) when (ex.SocketErrorCode == SocketError.AddressAlreadyInUse)
            {
                await session.DisposeAsync();
                session = new Session(scope, provider, 0);
                session.Start();
            }
            Address.Text = session.PacUrl;
            ResetStats();
            await AssessAsync(session, false);
        }
        catch (Exception ex) when (ex is FormatException or ArgumentException or SocketException)
        {
            await StopAsync();
            ShowNotice(ex is SocketException
                ? "17653 numaralı port kullanılamıyor. Açık başka bir Turna oturumu varsa önce onu kapat."
                : "Özel site için yalnızca alan adı gir. Örnek olarak example.com kullanabilirsin.");
        }
    }

    private async Task AssessAsync(Session current, bool refresh)
    {
        externalTool = OtherNetworkToolRunning();
        NetworkNotice.Visibility = VisibleWhen(externalTool);
        checking = true;
        UpdateControls();
        Summary.Text = "Kontroller sürüyor";
        Stamp.Text = "Her hedef ayrı deneniyor.";
        Rows.Children.Clear();
        JsonButton.IsEnabled = CardButton.IsEnabled = false;
        try
        {
            int n = 0;
            var updates = new Progress<Result>(item =>
            {
                if (session != current || !checking) return;
                HeroDesc.Text = $"{++n} kontrol tamamlandı. Kalan hedefler sınanıyor.";
                AddMeasurement(item);
            });
            var measured = await current.CheckAsync(updates, refresh);
            if (session != current) return;
            results = measured;
            checking = false;
            ShowMeasurements();
            UpdateControls();
            if (results.All(r => !r.Last.TransportOk))
            {
                await StopAsync();
                ShowNotice("Hiçbir hedefe ulaşılamadı. Ölçümler bölümünden başarısız adımlara bakabilirsin.");
            }
            else if (results.Any(r => !r.Ready))
                ShowNotice("Bazı kontroller başarısız oldu. Ayrıntıları Ölçümler bölümünde görebilirsin.");
        }
        catch (Exception) when (session != current) { /* Already stopped. */ }
        catch (Exception)
        {
            await StopAsync();
            ShowNotice("Ölçüm tamamlanamadı. Ağ bağlantını kontrol edip yeniden dene.");
        }
    }

    internal async Task StopAsync()
    {
        if (session is not { } current) return;
        if (repairStop != null)
        {
            repairStop.Cancel();
            await repairTask;
        }
        session = null;
        desktopStart = waitingUntil = null;
        if (checking)
        {
            results = [];
            Rows.Children.Clear();
            Summary.Text = "Ölçüm durduruldu";
            Stamp.Text = "Yeni ölçüm için oturum başlat.";
        }
        checking = false;
        UpdateControls();
        Primary.IsEnabled = QuickLaunch.IsEnabled = false;
        try { await current.DisposeAsync(); }
        finally { UpdateControls(); }
    }

    private void UpdateControls()
    {
        bool active = session != null;
        bool ready = active && !checking;
        bool partial = ready && results.Any(r => !r.Ready);
        bool discord = Discord.IsChecked == true;
        bool quick = !active && discord && Roblox.IsChecked != true && Custom.IsChecked != true;
        bool idle = comparisonStop == null && !closing;
        DnsChoices.IsEnabled = Discord.IsEnabled = Roblox.IsEnabled = Custom.IsEnabled = !active && idle;
        QuickLaunch.Visibility = VisibleWhen(quick);
        QuickLaunch.IsEnabled = idle;
        Primary.Style = quick ? (Style)FindResource(typeof(Button)) : (Style)FindResource("Accent");
        Primary.IsEnabled = idle && (active || discord || Roblox.IsChecked == true || Custom.IsChecked == true);
        OptionsHint.Text = active ? "DNS tercihini değiştirmek için oturumu durdur." :
            "Tercihler uygulama kapanana kadar saklanır.";
        Copy.IsEnabled = ready;
        Retry.IsEnabled = ready && idle && repairStop == null;
        UpdatePanel.Visibility = VisibleWhen(ready && discord);
        RepairButton.IsEnabled = idle && ready && discord && !restoring;
        CustomField.Visibility = VisibleWhen(!active && Custom.IsChecked == true);
        DiscordLaunch.Visibility = VisibleWhen(ready && Discord.IsChecked == true);
        RobloxLaunch.Visibility = VisibleWhen(ready && Roblox.IsChecked == true);
        CustomLaunch.Visibility = VisibleWhen(ready && Custom.IsChecked == true);
        DiscordSub.Text = ready ? Description(Service.Discord) : "Masaüstü, web ve sesli sohbet";
        RobloxSub.Text = ready ? Description(Service.Roblox) : "Yalnızca web sitesi";
        CustomSub.Text = ready && selectedSite != null ? selectedSite : "Tek bir HTTPS alan adı";
        Power.Text = checking ? "\uE711" : "\uE7E8";
        PrimaryLabel.Text = !active ? "Oturumu başlat" : checking ? "İptal et" : "Oturumu durdur";
        StatusTag.Text = !active ? "OTURUM KAPALI" : checking ? "ÖLÇÜLÜYOR" : partial ? "KISMİ ERİŞİM" : "OTURUM AÇIK";
        StatusDot.Fill = StatusTag.Foreground = ColorOf(!active ? "Muted" : partial || checking ? "Amber" : "Mint");
        HeroTitle.Text = !active ? quick ? "Discord masaüstü" : "Bağlantı hedeflerini seç" :
            checking ? "Bağlantılar sınanıyor" : partial ? "Bazı kontroller geçmedi" : "Yerel oturum açık";
        HeroDesc.Text = !active ? quick ? "Güncelleme ve bağlantı denetiminden sonra Discord açılır." :
            "Oturumu başlat, ardından istediğin uygulamayı Turna’dan aç." :
            checking ? "DNS, TLS ve sunucu yanıtları denetleniyor." :
            $"{results.Count(r => r.Ready)}/{results.Length} kontrol geçti. Aşağıdan bir hedef açabilirsin.";
        VoiceHome.Visibility = VisibleWhen(!ready || !discord);
        VoiceLaunch.Visibility = VisibleWhen(ready && discord);
        RefreshDiscord();
        if (ready)
        {
            lastTime = Environment.TickCount64;
            lastBytes = session!.Traffic.Bytes;
            tick.Start();
        }
        else
        {
            tick.Stop();
            Count.Text = "0";
            Speed.Text = "0 B/sn";
        }
    }

    private string Description(Service service)
    {
        var rows = results.Where(r => r.Target.Service == service).ToArray();
        if (rows.Length == 0) return service == Service.Discord ? "Masaüstü ve web" : "Yalnızca web sitesi";
        int n = rows.Count(r => r.Ready);
        string mode = n != rows.Length ? "Ayrıntılara bak" :
            rows.All(r => r.Last.Route == Route.Direct) ? "Sistem yolu" : "Uyarlanmış";
        return $"{n}/{rows.Length} kontrol geçti  ·  {mode}";
    }

    private async void LaunchDesktop(object sender, RoutedEventArgs e)
    {
        if (checking || comparisonStop != null || closing || Discord.IsChecked != true) return;
        if (waitingUntil != null)
        {
            waitingUntil = null;
            UpdateControls();
            return;
        }
        if (session == null) await BeginAsync();
        if (session == null || checking || closing) return;
        if (results.Any(r => !r.Ready && r.Target.Check == Check.Manifest))
        {
            ShowNotice("Güncelleme listesi doğrulanamadı. Discord Web’i kullanabilir veya Ölçümler’den tekrar deneyebilirsin.");
            return;
        }
        if (DiscordDesktop.IsRunning())
        {
            if (desktopStart != null)
            {
                ChangePage(HomeNav);
                return;
            }
            waitingUntil = Environment.TickCount64 + 90_000;
            ChangePage(HomeNav);
            RefreshDiscord();
            return;
        }
        Launch(() =>
        {
            var previous = session.Desktop;
            DiscordDesktop.Launch(session);
            desktopBaseline = previous;
            desktopStart = Environment.TickCount64;
            ChangePage(HomeNav);
            RefreshDiscord();
        });
    }

    private void LaunchWeb(object sender, RoutedEventArgs e) => Launch(() =>
    {
        string url = ((Button)sender).Tag switch
        {
            "Discord" => "https://discord.com/app",
            "Roblox" => "https://www.roblox.com/",
            _ => $"https://{selectedSite}/"
        };
        Launcher.Browser(session!.PacUrl, url);
    });

    private void Launch(Action action)
    {
        if (session == null || checking) return;
        try { action(); Dismiss(); }
        catch (InvalidOperationException e) { ShowNotice(e.Message); }
        catch (Exception ex) when (ex is IOException or Win32Exception or UnauthorizedAccessException or SocketException)
        {
            ShowNotice("Uygulama başlatılamadı. Kurulumu ve klasör izinlerini kontrol et.");
        }
    }

    private void CopyAddress(object sender, RoutedEventArgs e)
    {
        try { Clipboard.SetText(Address.Text); ShowNotice("PAC adresi panoya kopyalandı."); }
        catch (System.Runtime.InteropServices.COMException) { ShowNotice("Pano kullanımda. Tekrar dene."); }
    }

    private void ShowNotice(string text)
    {
        Message.Text = text;
        Notice.Visibility = Visibility.Visible;
        toast.Stop();
        toast.Start();
    }

    private void Dismiss(object? sender = null, RoutedEventArgs? e = null)
    {
        toast.Stop();
        Notice.Visibility = Visibility.Collapsed;
    }

    private void ToTray(object sender, RoutedEventArgs e)
    {
        if (tray == null)
        {
            tray = new Forms.NotifyIcon
            {
                Icon = System.Drawing.Icon.ExtractAssociatedIcon(Environment.ProcessPath!) ?? System.Drawing.SystemIcons.Application,
                Text = "Turna",
                ContextMenuStrip = new Forms.ContextMenuStrip()
            };
            tray.MouseClick += (_, args) => { if (args.Button == Forms.MouseButtons.Left) Restore(); };
            tray.ContextMenuStrip.Items.Add("Turna’yı göster", null, (_, _) => Restore());
            tray.ContextMenuStrip.Items.Add("Çıkış", null, (_, _) => Close());
        }
        tray.Visible = true;
        Hide();
    }

    private void Restore()
    {
        tray!.Visible = false;
        Show();
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Activate();
    }

    private void Minimize(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;
    private void Maximize(object sender, RoutedEventArgs e) => WindowState = WindowState == WindowState.Maximized
        ? WindowState.Normal : WindowState.Maximized;
    private void ExitApp(object sender, RoutedEventArgs e) => Close();

    protected override async void OnClosing(CancelEventArgs e)
    {
        repairStop?.Cancel();
        comparisonStop?.Cancel();
        voiceStop?.Cancel();
        if (!closing && session != null)
        {
            e.Cancel = true;
            closing = true;
            Hide();
            await StopAsync();
            await Dispatcher.InvokeAsync(Close, DispatcherPriority.Background);
            return;
        }
        tick.Stop();
        toast.Stop();
        tray?.Dispose();
        base.OnClosing(e);
    }
}
