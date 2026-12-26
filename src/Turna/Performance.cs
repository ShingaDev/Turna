using System.IO;
using System.Net.Http;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using Turna.Core;

namespace Turna;

public partial class MainWindow
{
    private CancellationTokenSource? qualityStop;
    private readonly List<TransferRun> recent = [];
    private readonly List<TransferSample> samples = [];
    private static readonly Brush PoolColor = new SolidColorBrush(Color.FromRgb(130, 185, 255));

    private bool CanMeasure => session?.IncludesDiscord == true;
    private static string Duration(double? value) => value is double ms ? $"{ms:0.#} ms" : "—";

    private void RefreshQualityControls()
    {
        bool running = qualityStop != null;
        StartQuality.Visibility = VisibleWhen(!running);
        CancelQuality.Visibility = VisibleWhen(running);
        StartQuality.IsEnabled = !running && !checking && repairStop == null && !stopping && !closing &&
            voiceStop == null && !offline && !stale && !queuedRefresh;
        StartQuality.Content = CanMeasure ? "Testi başlat" : "Bağlantıya git";
        SaveQuality.IsEnabled = !running && recent.Count != 0;
        ClearQuality.IsEnabled = !running && recent.Count != 0;
        if (!running && recent.Count == 0 && samples.Count == 0)
            QualityStatus.Text = CanMeasure ? "24 istek  ·  12 tur" : "Discord’u seçip bir oturum başlat.";
        VoiceCheck.IsEnabled = !running && voiceStop == null && !closing && !offline;
    }

    private void ResetQuality()
    {
        recent.Clear();
        samples.Clear();
        QualityHistory.Children.Clear();
        QualityHistory.Children.Add(new TextBlock
        {
            Text = "Son üç test uygulama kapanana kadar burada kalır.",
            Style = (Style)FindResource("Caption"), Margin = new Thickness(0, 6, 0, 6)
        });
        UpdateSamples();
        RefreshQualityControls();
    }

    private void ClearTests(object sender, RoutedEventArgs e)
    {
        if (qualityStop == null) ResetQuality();
    }

    private void CancelTest(object sender, RoutedEventArgs e) => qualityStop?.Cancel();

    private async void StartTest(object sender, RoutedEventArgs e)
    {
        if (!CanMeasure) ChangePage(HomeNav);
        else await MeasureQualityAsync();
    }

    internal async Task MeasureQualityAsync()
    {
        if (session is not { IncludesDiscord: true } current || !StartQuality.IsEnabled || qualityStop != null) return;
        using var cancel = new CancellationTokenSource();
        qualityStop = cancel;
        samples.Clear();
        QualityStatus.Text = "İlk bağlantı kuruluyor…";
        UpdateControls();
        UpdateSamples();
        Dismiss();
        var progress = new Progress<TransferSample>(sample =>
        {
            if (qualityStop != cancel || cancel.IsCancellationRequested || current != session) return;
            samples.Add(sample);
            QualityStatus.Text = $"Ölçülüyor  ·  {sample.Index}/{sample.Total} istek";
            UpdateSamples();
        });
        try
        {
            var run = await PerformanceTest.RunAsync(current, progress, cancel.Token);
            cancel.Token.ThrowIfCancellationRequested();
            recent.Insert(0, run);
            if (recent.Count > 3) recent.RemoveAt(3);
            ShowHistory();
            QualityStatus.Text = $"Tamamlandı  ·  {DateTime.Now:HH:mm:ss}";
        }
        catch (OperationCanceledException)
        {
            QualityStatus.Text = cancel.IsCancellationRequested ? "Test durduruldu" : "Süre sınırı aşıldı";
        }
        catch (Exception ex) when (ex is InvalidOperationException or IOException or HttpRequestException)
        {
            QualityStatus.Text = "Test tamamlanamadı";
            ShowNotice(ex is InvalidOperationException ? ex.Message : "Sunucuya ulaşılamadı. Bağlantıyı kontrol et.");
        }
        finally
        {
            qualityStop = null;
            samples.Clear();
            if (recent.Count > 0) samples.AddRange(recent[0].Samples);
            UpdateSamples();
            string status = QualityStatus.Text;
            UpdateControls();
            QualityStatus.Text = status + (recent.Count > 0 && !status.StartsWith("Tamamlandı", StringComparison.Ordinal)
                ? "  ·  Son tamamlanan test gösteriliyor" : "");
        }
    }

    private void ShowHistory()
    {
        QualityHistory.Children.Clear();
        foreach (var run in recent)
        {
            var row = new Grid { Height = 34 };
            string[] columns = [$"{run.StartedAt:HH:mm:ss}", $"Yeni   {Duration(run.Fresh.MedianMs)}",
                $"Ortak   {Duration(run.Pooled.MedianMs)}", $"{run.Fresh.Successful + run.Pooled.Successful}/{run.Samples.Count} başarılı"];
            for (int i = 0; i < columns.Length; i++)
            {
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(i == 0 ? .72 : 1, GridUnitType.Star) });
                var label = new TextBlock
                {
                    Text = columns[i], FontSize = 13, Foreground = ColorOf(i == 0 ? "Muted" : "Text"),
                    TextAlignment = i == 3 ? TextAlignment.Right : TextAlignment.Left
                };
                Grid.SetColumn(label, i);
                row.Children.Add(label);
            }
            if (QualityHistory.Children.Count != 0)
                QualityHistory.Children.Add(new Border { Background = ColorOf("Line"), Height = 1 });
            QualityHistory.Children.Add(row);
        }
    }

    private void UpdateSamples()
    {
        TransferStats Group(bool pooled) => TransferStats.Summarize(samples.Where(s => s.Pooled == pooled)
            .Select(s => s.Milliseconds));
        var fresh = Group(false);
        var pooled = Group(true);
        FreshTime.Text = Duration(fresh.MedianMs);
        PooledTime.Text = Duration(pooled.MedianMs);
        FreshTail.Text = $"P95   {Duration(fresh.P95Ms)}";
        PooledTail.Text = $"P95   {Duration(pooled.P95Ms)}";
        int success = fresh.Successful + pooled.Successful, count = samples.Count;
        ResponseCount.Text = count == 0 ? "—" : $"{success} / {count}";
        ResponseCount.Foreground = ColorOf(success == count ? "Text" : "Amber");
        FailureCount.Text = count == 0 ? "24 istek" : $"{count - success} başarısız";
        SampleCount.Text = $"{count / 2} / 12 tur";
        EmptyPlot.Visibility = VisibleWhen(count == 0);
        EmptyPlot.Text = qualityStop == null ? "Test başladığında süreler burada görünür." : "İlk istek bekleniyor…";
        DrawTimeline();
    }

    private void ResizeTimeline(object sender, SizeChangedEventArgs e) => DrawTimeline();

    private void DrawTimeline()
    {
        Timeline.Children.Clear();
        const double left = 50, top = 12;
        double w = Timeline.ActualWidth - left - 12, h = Timeline.ActualHeight - top - 24;
        if (w <= 0 || h <= 0 || samples.Count == 0) return;
        void Put(UIElement element, double x, double y)
        {
            Canvas.SetLeft(element, x);
            Canvas.SetTop(element, y);
            Timeline.Children.Add(element);
        }
        TextBlock Label(string text) => new() { Text = text, Foreground = ColorOf("Muted"), FontSize = 11 };
        double high = samples.Max(s => s.Milliseconds ?? 0);
        double step = Math.Max(5, Math.Ceiling(high / 20) * 5);
        for (int i = 0; i <= 4; i++)
        {
            double y = top + i * h / 4;
            Put(new Line { X2 = w, Stroke = ColorOf("Line"), StrokeThickness = 1 }, left, y);
            var mark = Label($"{step * (4 - i):0}");
            mark.Width = left - 12;
            mark.TextAlignment = TextAlignment.Right;
            Put(mark, 0, y - 8);
        }
        for (int i = 0; i < 12; i++) Put(Label($"{i + 1}"), left + w * i / 11 - (i >= 9 ? 6 : 3), top + h + 7);
        foreach (bool pooled in new[] { false, true })
        {
            Point? last = null;
            int round = 0;
            Brush brush = pooled ? PoolColor : ColorOf("Mint");
            foreach (var sample in samples.Where(s => s.Pooled == pooled))
            {
                double x = left + round++ * w / 11;
                string message = $"{round}. tur  ·  {(pooled ? "Ortak" : "Yeni")}  ·  ";
                if (sample.Milliseconds is not { } value)
                {
                    Put(new TextBlock { Text = "×", Foreground = ColorOf("Amber"),
                        ToolTip = message + "Yanıt alınamadı" }, x - 5, top + h - (pooled ? 24 : 15));
                    last = null;
                    continue;
                }
                double y = top + h - value * h / (4 * step);
                if (last is { } p)
                    Put(new Line { X1 = p.X, Y1 = p.Y, X2 = x, Y2 = y, Stroke = brush,
                        StrokeThickness = 2, IsHitTestVisible = false }, 0, 0);
                Put(new Ellipse { Width = 8, Height = 8, Fill = brush, Stroke = ColorOf("Card"),
                    ToolTip = message + Duration(value) }, x - 4, y - 4);
                last = new Point(x, y);
            }
        }
    }

    private void ExportQuality(object sender, RoutedEventArgs e)
    {
        if (recent.Count == 0 || qualityStop != null) return;
        var run = recent[0];
        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            FileName = $"Turna-performans-{run.StartedAt:yyyyMMdd-HHmmss}", Filter = "Performans testi (*.json)|*.json"
        };
        if (dialog.ShowDialog(this) != true) return;
        try
        {
            File.WriteAllText(dialog.FileName, JsonSerializer.Serialize(new { schema = 1, run },
                new JsonSerializerOptions { WriteIndented = true }));
            ShowNotice("Son test kaydedildi.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            ShowNotice("Dosya kaydedilemedi. Başka bir konum seç.");
        }
    }
}
