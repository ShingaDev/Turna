using System.Windows;
using Turna.Core;

namespace Turna;

public partial class MainWindow
{
    private long? desktopStart, waitingUntil;
    private DesktopTraffic desktopBaseline;
    private bool repairExpanded;

    private void ExpandRepair(object sender, RoutedEventArgs e)
    {
        repairExpanded = true;
        RefreshDiscord();
    }
    private CancellationTokenSource? voiceStop;

    private void RefreshDiscord()
    {
        bool enabled = session != null && !checking && !offline && !stale && !stopping && Discord.IsChecked == true;
        var media = enabled ? session!.Voice : default;
        VoiceTitle.Text = !enabled ? "Ses kanalına bağlan" :
            media.Active > 0 ? "Ses sunucusu bağlantısı açık" : "Discord’dan bir kanal seç";
        VoiceHint.Text = enabled
            ? media.Active > 0 ? "Ses durumunu ve görüşme gecikmesini Discord’da kontrol et." : "Turna’dan açtığın Discord’da bir ses kanalına katıl."
            : "Bağlantı ekranında Discord’u seç ve oturumu başlat.";
        VoiceSignal.Text = !enabled ? "Oturum kapalı" : media.Active > 0 ? $"{media.Active} açık bağlantı" :
            media.Failed > 0 ? "Bağlantı kurulamadı" : media.Opened > 0 ? "Bağlantı kapandı" : "Kanal bekleniyor";
        VoiceSignal.Foreground = ColorOf(media.Active > 0 ? "Mint" : media.Failed > 0 ? "Amber" : "Muted");
        VoiceDetail.Text = media.Opened == 0 && media.Failed == 0
            ? "Ses sunucusundan yanıt gelince bağlantı burada görünür."
            : $"{media.Opened} bağlantı açıldı, {media.Failed} bağlantı kurulamadı. Ses akışını Discord’da kontrol et.";

        DesktopSteps.Visibility = Visibility.Collapsed;
        UpdatePanel.Visibility = VisibleWhen(repairStop != null);
        if (enabled && waitingUntil is { } end)
        {
            if (Environment.TickCount64 >= end)
            {
                waitingUntil = null;
                UpdateControls();
                ShowNotice("Discord hâlâ açık. Sistem tepsisinden çıktıktan sonra yeniden deneyebilirsin.");
                return;
            }
            StatusTag.Text = "DISCORD AÇIK";
            HeroTitle.Text = "Önce Discord’dan çık";
            HeroDesc.Text = "Sistem tepsisindeki Discord simgesine sağ tıklayıp çık. Turna en fazla 90 sn bekler ve kapanınca Discord’u tekrar açar.";
            StatusDot.Fill = StatusTag.Foreground = ColorOf("Amber");
            DesktopButton.Content = "Beklemeyi iptal et";
            DesktopButton.IsEnabled = true;
            if (!DiscordDesktop.IsRunning() && qualityStop == null && !closing)
            {
                waitingUntil = null;
                DesktopButton.Content = "Masaüstünde aç";
                LaunchDesktop(DesktopButton, new RoutedEventArgs());
            }
            return;
        }
        if (!enabled || desktopStart is not { } started)
        {
            DesktopButton.IsEnabled = qualityStop == null;
            DesktopButton.Content = "Masaüstünde aç";
            return;
        }
        var traffic = session!.Desktop;
        long seconds = (Environment.TickCount64 - started) / 1000;
        bool running = seconds < 5 || traffic.ActiveGateways > 0 || DiscordDesktop.IsRunning();
        var progress = DesktopProgress.Observe(desktopBaseline, traffic, seconds, running);
        ShowDesktopProgress(progress, seconds);
    }

    internal void ShowDesktopProgress(DesktopProgress state, long seconds)
    {
        var stage = state.Stage;
        bool closed = stage == DesktopStage.Closed;
        bool maintenance = repairStop != null;
        bool troubleshooting = !state.Gateway && stage != DesktopStage.Reconnecting && !state.App;
        DesktopSteps.Visibility = Visibility.Visible;
        UpdatePanel.Visibility = VisibleWhen(maintenance || state.OfferRepair || (troubleshooting && repairExpanded));
        ShowRepair.Visibility = VisibleWhen(troubleshooting && UpdatePanel.Visibility != Visibility.Visible);
        DesktopButton.IsEnabled = closed && qualityStop == null;
        DesktopButton.Content = closed ? "Yeniden aç" : "Başlatıldı";
        UpdaterDot.Fill = ColorOf(state.Update || state.Download ? "Mint" : "Muted");
        ApplicationDot.Fill = ColorOf(state.App ? "Mint" : "Muted");
        GatewayDot.Fill = ColorOf(state.Gateway ? "Mint" : stage == DesktopStage.Reconnecting ? "Amber" : "Muted");
        UpdaterStep.Text = state.Download ? "İndirme yanıtı" : state.Update ? "Yanıt geldi" :
            state.App || state.Gateway || closed ? "Gözlenmedi" : "Yanıt bekleniyor";
        ApplicationStep.Text = state.App ? "Yanıt geldi" : state.Gateway || closed ? "Gözlenmedi" : "Bekleniyor";
        GatewayStep.Text = state.Gateway ? "Bağlantı açık" :
            stage == DesktopStage.Reconnecting || closed ? "Kapalı" : "Bekleniyor";

        (string tag, string title, string hint) = stage switch
        {
            DesktopStage.Gateway => ("MASAÜSTÜ", "Discord geçidi açık", "Masaüstü bağlantısı Turna üzerinden geçiyor."),
            DesktopStage.Reconnecting => ("YENİDEN BAĞLANIYOR", "Geçit bağlantısı kapandı", "Discord yeniden bağlanırken oturumu açık tut."),
            DesktopStage.Closed => ("MASAÜSTÜ", "Discord kapandı", "Tekrar denemek için Yeniden aç düğmesini kullan."),
            DesktopStage.WaitingForUpdate => ("GÜNCELLEME", "Güncelleyiciden yanıt yok", "Discord takıldıysa aşağıdaki geçici onarımı kullanabilirsin."),
            DesktopStage.App => ("MASAÜSTÜ", "Discord veri alıyor", "Uygulama sunucusu yanıt verdi. Geçit bağlantısı bekleniyor."),
            DesktopStage.Downloading => ("İNDİRME", "Paket sunucusu yanıt verdi", "Güncelleme tamamlanana kadar oturumu açık tut."),
            DesktopStage.Updating => ("GÜNCELLEME", "Güncelleyici yanıt aldı", "Discord’un ana bağlantısı bekleniyor."),
            _ => ("MASAÜSTÜ", "Discord başlatılıyor", $"Güncelleyicinin bağlantısı bekleniyor.  {seconds} sn")
        };
        StatusTag.Text = tag;
        HeroTitle.Text = title;
        HeroDesc.Text = hint;
        StatusDot.Fill = StatusTag.Foreground = ColorOf(stage switch
        {
            DesktopStage.Closed or DesktopStage.WaitingForUpdate or DesktopStage.Reconnecting => "Amber",
            DesktopStage.Gateway or DesktopStage.App => "Mint",
            _ => "Muted"
        });
        if (repairStart != null && !closed && !state.Gateway && !state.Update && !state.Download && !state.App)
        {
            HeroTitle.Text = "Güncelleyici bekleniyor";
            HeroDesc.Text = "Discord açık kalsın. Bir sonraki güncelleme denemesi bekleniyor.";
        }
    }

    private async void CheckVoice(object sender, RoutedEventArgs e) => await CheckVoiceAsync();

    internal async Task CheckVoiceAsync()
    {
        if (voiceStop != null || qualityStop != null || closing || offline) return;
        using var cancel = new CancellationTokenSource();
        voiceStop = cancel;
        RefreshQualityControls();
        UdpResult.Text = "Cloudflare STUN yanıtı bekleniyor…";
        UdpResult.Foreground = ColorOf("Muted");
        try
        {
            var result = await VoiceProbe.RunAsync(cancel.Token);
            cancel.Token.ThrowIfCancellationRequested();
            UdpResult.Foreground = ColorOf(result.Reachable ? "Mint" : "Amber");
            UdpResult.Text = result.Status switch
            {
                VoiceProbeStatus.Reachable => $"Yanıt alındı  ·  {result.Milliseconds:0.0} ms  ·  {DateTime.Now:HH:mm:ss}",
                VoiceProbeStatus.Timeout => "UDP yanıtı gelmedi. Başka bir ağda tekrar deneyebilirsin.",
                VoiceProbeStatus.Dns => "STUN sunucu adresi çözülemedi.",
                VoiceProbeStatus.InvalidResponse => "Geçerli bir STUN yanıtı alınamadı.",
                _ => "UDP bağlantısı açılamadı."
            };
        }
        catch (OperationCanceledException) when (cancel.IsCancellationRequested) { }
        finally
        {
            voiceStop = null;
            RefreshQualityControls();
        }
    }
}
