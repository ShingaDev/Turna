using System.ComponentModel;
using System.IO;
using System.Net.Sockets;
using System.Windows;
using Turna.Core;

namespace Turna;

public partial class MainWindow
{
    private CancellationTokenSource? repairStop;
    private Task repairTask = Task.CompletedTask;
    private bool restoring;
    private long? repairStart, healthySince;

    private async void ToggleRepair(object sender, RoutedEventArgs e)
    {
        if (repairStop != null)
        {
            RepairButton.IsEnabled = false;
            repairStop.Cancel();
            return;
        }
        if (session == null || checking || stale || offline || qualityStop != null || restoring || closing) return;
        repairTask = RepairAsync(session);
        await repairTask;
    }

    private async Task RepairAsync(Session current)
    {
        string? error = null;
        using var cancel = new CancellationTokenSource();
        repairStop = cancel;
        RefreshQualityControls();
        RestoreButton.IsEnabled = Retry.IsEnabled = false;
        RepairButton.Content = "İptal et";
        RepairTitle.Text = "Yerel bağlantı hazırlanıyor";
        RepairHint.Text = "Windows’un onay penceresi açılacak. Onay vermezsen hosts dosyası değişmez.";
        try
        {
            await using var bridge = await current.StartUpdateBridgeAsync(cancel.Token);
            await UpdateHelper.RunAsync(() =>
            {
                repairStart = Environment.TickCount64;
                healthySince = null;
                RepairButton.Content = "Geri al";
                UpdateRepairState();
            }, cancel.Token);
            if (repairStart != null) ShowNotice("Güncelleme onarımı bitti. Geçici hosts kaydı kaldırıldı.");
        }
        catch (OperationCanceledException) when (cancel.IsCancellationRequested) { }
        catch (Exception ex) { error = RepairMessage(ex); }
        finally
        {
            repairStart = healthySince = null;
            repairStop = null;
            RestoreButton.IsEnabled = true;
            UpdateControls();
            RepairButton.Content = "Geçici onarımı başlat";
            RepairTitle.Text = error ?? "Discord güncellemede takıldı mı?";
            RepairTitle.TextWrapping = TextWrapping.Wrap;
            RepairHint.Text = "Yönetici onayıyla yalnızca updates.discord.com, hosts dosyasında en fazla 3 dakika Turna’ya yönlendirilir. Tüm Windows kullanıcılarını etkiler.";
        }
    }

    private void UpdateRepairState()
    {
        if (repairStart is not { } started || session == null) return;
        long now = Environment.TickCount64;
        long left = Math.Max(0, UpdateHelper.DurationSeconds - (now - started) / 1000);
        RepairTitle.Text = $"Geçici güncelleme onarımı açık  ·  {left / 60}:{left % 60:00}";
        RepairHint.Text = "Yalnızca updates.discord.com yönlendiriliyor. Discord’u aç veya güncelleyicinin yeniden denemesini bekle.";
        if (session.Desktop.ActiveGateways == 0) healthySince = null;
        else healthySince ??= now;
        if (healthySince is { } since && now - since >= 5000) repairStop?.Cancel();
    }

    private async void RestoreHosts(object sender, RoutedEventArgs e)
    {
        if (repairStop != null || restoring || closing) return;
        restoring = true;
        RestoreButton.IsEnabled = RepairButton.IsEnabled = false;
        try
        {
            await UpdateHelper.RunAsync(null, CancellationToken.None);
            ShowNotice("Denetim tamamlandı. Turna’nın geçici kaydı bulunmuyor.");
        }
        catch (Exception ex) { ShowNotice(RepairMessage(ex)); }
        finally
        {
            RestoreButton.IsEnabled = RepairButton.IsEnabled = true;
            restoring = false;
        }
    }

    private static string RepairMessage(Exception error) => error switch
    {
        Win32Exception { NativeErrorCode: 1223 } => "Windows onayı iptal edildi.",
        SocketException => "Yerel 443 numaralı port kullanılamıyor. Başka bir onarım açık olabilir.",
        InvalidOperationException => error.Message,
        IOException or TimeoutException or OperationCanceledException =>
            "Onarım doğrulanamadı. Ayarlar’dan geçici kaydı temizleyebilirsin.",
        _ => "Onarım başlatılamadı. Windows izinlerini kontrol et."
    };
}
