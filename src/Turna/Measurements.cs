using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Turna.Core;

namespace Turna;

public partial class MainWindow
{
    private static string Size(double n) => n switch
    {
        >= 1073741824 => $"{n / 1073741824:0.0} GiB",
        >= 1048576 => $"{n / 1048576:0.0} MiB",
        >= 1024 => $"{n / 1024:0.0} KiB",
        _ => $"{n:0} B"
    };

    private void ResetStats()
    {
        history.Clear();
        Total.Text = "0 B";
        Chart.Points = [new Point(0, 42), new Point(160, 42)];
    }

    private void RefreshTraffic()
    {
        if (session == null) return;
        UpdateRepairState();
        RefreshDiscord();
        var traffic = session.Traffic;
        long now = Environment.TickCount64;
        double rate = (traffic.Bytes - lastBytes) * 1000.0 / Math.Max(1, now - lastTime);
        (lastBytes, lastTime) = (traffic.Bytes, now);
        Count.Text = traffic.Active.ToString();
        Total.Text = Size(traffic.Bytes);
        Speed.Text = Size(rate) + "/sn";
        history.Enqueue(rate);
        if (history.Count > 41) history.Dequeue();
        double peak = Math.Max(1024, history.Max());
        var graph = new PointCollection { new Point(0, 42) };
        int i = 41 - history.Count;
        foreach (var sample in history) graph.Add(new Point(i++ * 4, 42 - 40 * sample / peak));
        Chart.Points = graph;
        Chart.ToolTip = $"{traffic.Opened} bağlantı açıldı. {traffic.Failed} bağlantı kurulamadı.";
    }

    private static string TitleFor(Target target) => target.Check switch
    {
        Check.GatewayApi => "Discord API",
        Check.Socket => "Discord WebSocket",
        Check.Tls => "Paket sunucusu",
        Check.Manifest => "Güncelleme listesi",
        Check.Avatar => "Discord görseli",
        _ => target.Service == Service.Roblox ? "Roblox Web" : "Özel site"
    };

    private static string PathFor(Route route) => route switch
    {
        Route.Direct => "Sistem yolu",
        Route.SecureDns => "Şifreli DNS",
        Route.SecureSplit => "Şifreli DNS + iki yazım",
        Route.SecureRecords => "Şifreli DNS + iki TLS kaydı",
        Route.SystemRecords => "İki TLS kaydı",
        _ => "İki TCP yazımı"
    };

    private static string OutcomeFor(Attempt a) => a.Outcome switch
    {
        Outcome.Ready => a.Http switch { 101 => "WebSocket 101", null => "TLS doğrulandı", _ => $"HTTP {a.Http}" },
        Outcome.HttpStatus => $"HTTP {a.Http}",
        Outcome.UnexpectedContent => "İçerik uyuşmuyor",
        Outcome.Certificate => "TLS hatası",
        Outcome.Dns => "DNS hatası",
        Outcome.Timeout => "Zaman aşımı",
        Outcome.Tcp => "TCP hatası",
        Outcome.Socket => "WebSocket hatası",
        _ => "Bağlantı hatası"
    };

    private void AddMeasurement(Result result)
    {
        var heading = new DockPanel { LastChildFill = true, Margin = new Thickness(0, 10, 0, 10) };
        void Label(DockPanel panel, string label, double width, string color, bool bold = false)
        {
            var text = new TextBlock
            {
                Text = label, Width = width, Foreground = ColorOf(color),
                TextAlignment = TextAlignment.Right, FontSize = bold ? 14 : 13,
                FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal
            };
            DockPanel.SetDock(text, Dock.Right);
            panel.Children.Add(text);
        }
        Label(heading, $"{result.Last.Milliseconds} ms", 84, "Text", true);
        Label(heading, OutcomeFor(result.Last), 164, result.Ready ? "Mint" : "Amber", true);
        var left = new StackPanel();
        left.Children.Add(new TextBlock { Text = TitleFor(result.Target), FontWeight = FontWeights.SemiBold });
        left.Children.Add(new TextBlock
        {
            Text = !result.Last.TransportOk ? "Bağlantı kurulamadı" : result.Selected.Route switch
            {
                Route.Direct => "Sistem DNS’i",
                Route.SystemSplit or Route.SystemRecords => "Sistem DNS’i · Otomatik",
                _ => "Şifreli DNS · Otomatik"
            },
            Style = (Style)FindResource("Caption")
        });
        heading.Children.Add(left);
        var detail = new StackPanel { Margin = new Thickness(31, 0, 8, 12) };
        foreach (var score in result.Choices.OrderByDescending(c => c.Route == result.Selected.Route)
                     .ThenByDescending(c => c.Successes).ThenBy(c => c.MedianMilliseconds))
        {
            bool chosen = score.Route == result.Selected.Route && result.Last.TransportOk;
            var row = new DockPanel { Height = 24 };
            Label(row, score.MedianMilliseconds is { } ms ? $"{ms:0.#} ms" : "—", 84, "Muted");
            Label(row, score.Successes == 0 ? OutcomeFor(result.Attempts.First(a => a.Route == score.Route)) :
                $"TLS  {score.Successes}/{score.Count}", 164, score.Successes > 0 ? "Muted" : "Amber");
            row.Children.Add(new TextBlock { Text = PathFor(score.Route) + (chosen ? "  ✓" : ""),
                FontSize = 13, Foreground = ColorOf(chosen ? "Mint" : "Muted") });
            detail.Children.Add(row);
        }
        if (result.Choices.Count == 0)
            foreach (var a in result.Attempts)
                detail.Children.Add(new TextBlock { Text = $"{PathFor(a.Route)}   ·   {OutcomeFor(a)}   ·   {a.Milliseconds} ms",
                    Style = (Style)FindResource("Caption") });
        if (!result.Ready)
            detail.Children.Add(new TextBlock
            {
                Text = Diagnosis.Suggest(result), Style = (Style)FindResource("Caption"),
                Margin = new Thickness(0, 6, 0, 2), Foreground = ColorOf("Amber")
            });
        var cell = new Expander
        {
            Header = heading, Content = detail, Foreground = ColorOf("Text"),
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            BorderThickness = new Thickness(0)
        };
        System.Windows.Automation.AutomationProperties.SetName(cell, TitleFor(result.Target));
        if (Rows.Children.Count != 0) Rows.Children.Add(new Border { Background = ColorOf("Line"), Height = 1 });
        Rows.Children.Add(cell);
    }

    private void ShowMeasurements()
    {
        Rows.Children.Clear();
        foreach (var result in results) AddMeasurement(result);
        Summary.Text = $"{results.Count(r => r.Ready)}/{results.Length} kontrol geçti";
        Stamp.Text = $"Son ölçüm  ·  {DateTime.Now:HH:mm:ss}";
        var failed = results.FirstOrDefault(r => !r.Ready);
        Trouble.Visibility = VisibleWhen(failed != null);
        Suggestion.Text = failed == null ? "" : $"{TitleFor(failed.Target)}  ·  {Diagnosis.Suggest(failed)}";
        JsonButton.IsEnabled = CardButton.IsEnabled = true;
    }

    private void SaveReport(object sender, RoutedEventArgs e) => Save(false);
    private void SaveCard(object sender, RoutedEventArgs e) => Save(true);
    private void Save(bool card)
    {
        if (results.Length == 0) return;
        var snapshot = results;
        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            FileName = $"Turna-{DateTime.Now:yyyyMMdd-HHmmss}",
            Filter = card ? "Ölçüm kartı (*.png)|*.png" : "Ölçüm raporu (*.json)|*.json"
        };
        if (dialog.ShowDialog(this) != true) return;
        if (snapshot != results) { ShowNotice("Ölçümler değişti. Yeni sonuçları gözden geçirip tekrar kaydet."); return; }
        try
        {
            if (card) WriteCard(dialog.FileName);
            else File.WriteAllText(dialog.FileName, Report.Export(results, provider));
            ShowNotice("Rapor bilgisayarına kaydedildi.");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            ShowNotice("Dosya kaydedilemedi. Farklı bir konum seç.");
        }
    }

    internal void WriteCard(string path)
    {
        int height = 203 + results.Length * 56;
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            void Label(string text, int x, int y, int size, string color = "Text", bool bold = false)
            {
                var type = new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal,
                    bold ? FontWeights.SemiBold : FontWeights.Normal, FontStretches.Normal);
                var line = new FormattedText(text, System.Globalization.CultureInfo.GetCultureInfo("tr-TR"),
                    FlowDirection.LeftToRight, type, size, ColorOf(color), 2.0);
                dc.DrawText(line, new Point(x, y));
            }
            dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(14, 21, 33)), null, new Rect(0, 0, 820, height));
            dc.DrawRectangle((Brush)FindResource("Horizon"), null, new Rect(0, 0, 820, 132));
            dc.DrawImage((ImageSource)FindResource("Crane"), new Rect(642, 22, 110, 69));
            Label("Turna   /   Bağlantı ölçümü", 32, 24, 17, "Mint", true);
            Label(Summary.Text, 32, 57, 31, bold: true);
            int y = 149;
            foreach (var r in results)
            {
                Label(TitleFor(r.Target), 32, y, 16, bold: true);
                Label(PathFor(r.Last.Route), 262, y, 15, "Muted");
                Label(OutcomeFor(r.Last), 511, y, 15, r.Ready ? "Mint" : "Amber");
                Label($"{r.Last.Milliseconds} ms", 700, y, 15);
                y += 56;
                dc.DrawLine(new Pen(ColorOf("Line"), 1), new Point(32, y - 17), new Point(788, y - 17));
            }
            Label($"Turna {BuildNumber.Text}   ·   Son kontrol süreleri   ·   Özel alan adı ve IP adresleri gizli", 32, y + 4, 14, "Muted");
        }
        var png = new RenderTargetBitmap(1640, height * 2, 192, 192, PixelFormats.Pbgra32);
        png.Render(visual);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(png));
        using var file = File.Create(path);
        encoder.Save(file);
    }
}
