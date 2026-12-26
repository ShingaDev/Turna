using System.Windows;
using Turna.Core;

namespace Turna;

public partial class MainWindow
{
    private long? desktopStart, waitingUntil;
    private DesktopTraffic desktopBaseline;
    private CancellationTokenSource? voiceStop;

    private void RefreshDiscord()
    {
        bool enabled = session != null && !checking && Discord.IsChecked == true;
        var media = enabled ? session!.Voice : default;
        VoiceTitle.Text = !enabled ? "Ses kanalına bağlan" :
            media.Active > 0 ? "Ses sunucusu bağlantısı açık" : "Discord’dan bir kanal seç";
        VoiceHint.Text = enabled
            ? "Discord açıksa sistem tepsisinden tamamen çık. Ardından aşağıdaki seçeneklerden biriyle yeniden aç."
            : "Bağlantı ekranında Discord’u seç ve oturumu başlat.";
        VoiceSignal.Text = !enabled ? "Oturum kapalı" : media.Active > 0 ? $"{media.Active} açık bağlantı" :
            media.Failed > 0 ? "Bağlantı kurulamadı" : media.Opened > 0 ? "Bağlantı kapandı" : "Kanal bekleniyor";
        VoiceSignal.Foreground = ColorOf(media.Active > 0 ? "Mint" : media.Failed > 0 ? "Amber" : "Muted");
        VoiceDetail.Text = media.Opened == 0 && media.Failed == 0
            ? "Bir kanala katıldığında Turna’dan geçen discord.media bağlantıları burada görünür."
            : $"{media.Opened} bağlantı açıldı, {media.Failed} bağlantı kurulamadı. Ses akışını Discord’da kontrol et.";

        UpdatePanel.Visibility = VisibleWhen(enabled && (repairStop != null || session!.Desktop.ActiveGateways == 0));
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
            UpdatePanel.Visibility = Visibility.Collapsed;
            if (!DiscordDesktop.IsRunning() && comparisonStop == null && !closing)
            {
                waitingUntil = null;
                DesktopButton.Content = "Masaüstünde aç";
                LaunchDesktop(DesktopButton, new RoutedEventArgs());
            }
            return;
        }
        if (!enabled || desktopStart is not { } started)
        {
            DesktopButton.IsEnabled = true;
            DesktopButton.Content = "Masaüstünde aç";
            return;
        }
        var traffic = session!.Desktop;
        long seconds = (Environment.TickCount64 - started) / 1000;
        bool gateway = traffic.ActiveGateways > 0 && traffic.GatewayReplies > desktopBaseline.GatewayReplies;
        bool updating = traffic.UpdateReplies > desktopBaseline.UpdateReplies;
        bool app = traffic.AppReplies > desktopBaseline.AppReplies;
        bool downloading = traffic.DownloadReplies > desktopBaseline.DownloadReplies;
        bool running = gateway || seconds < 5 || DiscordDesktop.IsRunning();
        bool stalled = !gateway && !updating && !downloading && seconds >= 18;
        DesktopButton.IsEnabled = !running;
        DesktopButton.Content = running ? "Başlatıldı" : "Yeniden aç";
        StatusTag.Text = !running ? "İSTEMCİ KAPANDI" : gateway ? "GEÇİT AÇIK" : stalled ? "KONTROL GEREKİYOR" :
            app ? "UYGULAMA TRAFİĞİ" : downloading ? "İNDİRME" : updating ? "GÜNCELLEME" : "BAŞLATILIYOR";
        StatusDot.Fill = StatusTag.Foreground = ColorOf(!running || stalled ? "Amber" : gateway || app ? "Mint" : "Muted");
        HeroTitle.Text = !running ? "Discord çalışmıyor" : gateway ? "Discord geçidi açık" :
            stalled ? "Güncelleme yanıtı yok" : app ? "Discord veri alıyor" : downloading ? "Paket sunucusu yanıt verdi" :
            updating ? "Güncelleyici yanıt aldı" : "Discord başlatılıyor";
        HeroDesc.Text = !running ? "Tekrar denemek için aşağıdan Yeniden aç’a bas." :
            gateway ? "Masaüstü bağlantısı Turna üzerinden geçiyor." :
            stalled ? "Discord güncellemede takıldıysa aşağıdaki geçici onarımı başlat." :
            app ? "Discord sunucusundan yanıt geldi. Giriş durumunu uygulamada kontrol et." :
            downloading ? "Discord güncellemeyi tamamlarken oturumu açık tut." :
            updating ? "Discord’un ana bağlantısı bekleniyor." :
            $"Güncelleyicinin Turna üzerinden bağlanması bekleniyor.  {seconds} sn";
        DiscordSub.Text = $"Güncelleyici  {(updating ? "✓" : "…")}     Uygulama  {(app ? "✓" : "…")}     Geçit  {(gateway ? "✓" : "…")}";
        if (repairStart != null && !gateway && !updating)
        {
            HeroTitle.Text = "Güncelleyici bekleniyor";
            HeroDesc.Text = "Discord açık kalsın. Bir sonraki güncelleme denemesi bekleniyor.";
        }
        if (running) VoiceHint.Text = "Turna’dan başlattığın Discord’da bir ses kanalı seç. Bu ekran bağlantıları izler.";
    }

    private async void CheckVoice(object sender, RoutedEventArgs e) => await CheckVoiceAsync();

    internal async Task CheckVoiceAsync()
    {
        if (voiceStop != null || comparisonStop != null || closing) return;
        using var cancel = new CancellationTokenSource();
        voiceStop = cancel;
        VoiceCheck.IsEnabled = false;
        UdpResult.Text = "Cloudflare STUN yanıtı bekleniyor…";
        UdpResult.Foreground = ColorOf("Muted");
        try
        {
            var result = await VoiceProbe.RunAsync(cancel.Token);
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
            VoiceCheck.IsEnabled = true;
        }
    }
}
