using System.IO;
using System.Net.Sockets;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Windows;
using System.Windows.Controls;
using Turna.Core;

namespace Turna;

public partial class MainWindow
{
    private CancellationTokenSource? comparisonStop;
    private readonly Dictionary<ComparisonMode, ComparisonResult> comparisons = [];
    private Resolver SelectedResolver => SystemOnly.IsChecked == true ? Resolver.SystemOnly :
        Google.IsChecked == true ? Resolver.Google : Resolver.Cloudflare;

    private void ShowComparisonRows()
    {
        ComparisonRows.Children.Clear();
        foreach (var mode in Enum.GetValues<ComparisonMode>())
        {
            comparisons.TryGetValue(mode, out var result);
            var row = new Grid { Margin = new Thickness(0, 11, 0, 11) };
            foreach (var width in new[] { 1.2, 1, 1 })
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(width, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(95) });

            void Cell(int index, string text, string caption)
            {
                var box = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                box.Children.Add(new TextBlock
                {
                    Text = text, FontWeight = FontWeights.SemiBold, FontSize = 15,
                    Foreground = ColorOf(index == 0 || result == null ? "Text" : "Mint")
                });
                box.Children.Add(new TextBlock
                {
                    Text = caption, FontSize = 12, Foreground = ColorOf("Muted"),
                    Margin = new Thickness(0, 4, 0, 0)
                });
                Grid.SetColumn(box, index);
                row.Children.Add(box);
            }

            void Metric(int index, ComparisonStats? stats)
            {
                string main = stats?.MedianMs is { } ms ? $"{ms:0.00} ms" : "—";
                string extra = stats == null ? "" : stats.P95Ms is { } p95 ?
                    $"P95 {p95:0.0} ms  ·  {stats.Successful}/{stats.Total}" : $"0/{stats.Total} başarılı";
                Cell(index, main, extra);
            }

            Cell(0, mode.ToString(), result == null ? "Ölçülmedi" : result.StartedAt.ToString("dd.MM  ·  HH:mm:ss"));
            row.ToolTip = result?.Engine;
            Metric(1, result?.Fresh);
            Metric(2, result?.Pooled);
            var run = new Button { Content = result == null ? "Ölç" : "Tekrar ölç", VerticalAlignment = VerticalAlignment.Center };
            System.Windows.Automation.AutomationProperties.SetName(run, $"{mode} ölç");
            run.Click += async (_, _) => await CompareAsync(mode);
            Grid.SetColumn(run, 3);
            row.Children.Add(run);
            ComparisonRows.Children.Add(new Border { Background = ColorOf("Line"), Height = 1 });
            ComparisonRows.Children.Add(row);
        }
        SaveComparison.IsEnabled = comparisons.Count > 0 && comparisonStop == null;
    }

    internal async Task CompareAsync(ComparisonMode mode)
    {
        if (comparisonStop != null || closing) return;
        if (checking || repairStop != null || voiceStop != null || (session != null && (mode != ComparisonMode.Turna || Discord.IsChecked != true)))
        {
            RunLabel.Text = "Devam eden işlem var";
            RunDetail.Text = "Önce diğer testi bitir ve açık Turna oturumunu durdur.";
            return;
        }
        using var stop = new CancellationTokenSource(TimeSpan.FromMinutes(3));
        comparisonStop = stop;
        ComparisonRows.IsEnabled = SaveComparison.IsEnabled = VoiceCheck.IsEnabled = false;
        CancelComparison.Visibility = RunProgress.Visibility = Visibility.Visible;
        RunProgress.Value = 0;
        RunLabel.Text = $"{mode}  ·  Ön kontrol";
        RunDetail.Text = "Etkin ağ araçları ve örnek görsel denetleniyor.";
        UpdateControls();
        try
        {
            await using var temporary = mode == ComparisonMode.Turna && session == null
                ? new Session(new Scope(true, false, null), SelectedResolver, 0) : null;
            temporary?.Start();
            var progress = new Progress<ComparisonProgress>(p =>
            {
                if (comparisonStop != stop) return;
                RunProgress.Value = 100d * p.Completed / p.Total;
                RunLabel.Text = $"{mode}  ·  {p.Completed} / {p.Total}";
                RunDetail.Text = (p.Reuse ? "Aynı istemci" : "Yeni bağlantı") +
                    (p.Milliseconds is { } ms ? $"  ·  {ms:0.00} ms" : "  ·  İstek başarısız");
            });
            var latest = await Comparison.RunAsync(mode, temporary ?? session, progress, stop.Token);
            comparisons[mode] = latest;
            RunLabel.Text = $"{latest.Engine}  ·  {latest.Fresh.Successful + latest.Pooled.Successful}/24 başarılı istek";
            RunDetail.Text = "Diğer araçları tek tek ölç. Farklı zamanlarda yapılan ölçümler ağdaki değişimlerden etkilenir.";
        }
        catch (OperationCanceledException)
        {
            RunLabel.Text = "Ölçüm durdu";
            RunDetail.Text = "İptal edilen veya zaman aşımına uğrayan ölçüm kaydedilmedi.";
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or SocketException or System.ComponentModel.Win32Exception)
        {
            RunLabel.Text = "Ölçüm yapılamadı";
            RunDetail.Text = ex is InvalidOperationException ? ex.Message : "Yerel bağlantıyı ve ağ ayarlarını kontrol et.";
        }
        finally
        {
            comparisonStop = null;
            CancelComparison.Visibility = RunProgress.Visibility = Visibility.Collapsed;
            ComparisonRows.IsEnabled = VoiceCheck.IsEnabled = true;
            ShowComparisonRows();
            UpdateControls();
        }
    }

    private void CancelRun(object sender, RoutedEventArgs e) => comparisonStop?.Cancel();

    private void ExportComparison(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            FileName = $"Turna-HTTPS-{DateTime.Now:yyyyMMdd-HHmmss}", Filter = "JSON (*.json)|*.json"
        };
        if (dialog.ShowDialog(this) != true) return;
        try
        {
            File.WriteAllText(dialog.FileName, JsonSerializer.Serialize(comparisons.Values,
                new JsonSerializerOptions { WriteIndented = true, Converters = { new JsonStringEnumConverter() } }));
            ShowNotice("HTTPS ölçümleri kaydedildi.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            ShowNotice("Dosya yazılamadı. Farklı bir konum seç.");
        }
    }
}
