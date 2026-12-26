using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Turna;
using Turna.Core;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        if (args.Length == 2 && args[0] == UpdateHelper.Command)
        {
            Environment.ExitCode = UpdateHelper.RunElevatedAsync(Guid.Parse(args[1])).GetAwaiter().GetResult();
            return;
        }
        if (args.Contains("--verify-helper"))
        {
            UpdateHelper.RunAsync(null, CancellationToken.None, dryRun: true).GetAwaiter().GetResult();
            Console.WriteLine("PASS: helper handshake, no elevation or hosts access");
            return;
        }

        var app = new App();
        app.InitializeComponent();
        Directory.CreateDirectory("artifacts/preview");
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
        var task = Run(app, args.Contains("--live"), args.Contains("--quality"));
        var frame = new DispatcherFrame();
        task.GetAwaiter().OnCompleted(() => frame.Continue = false);
        Dispatcher.PushFrame(frame);
        task.GetAwaiter().GetResult();
    }

    private static async Task Run(App app, bool live, bool quality)
    {
        var win = new MainWindow(null);
        var grid = win.FrameRoot;
        void Capture(string name, int w = 1060, int h = 746)
        {
            grid.Measure(new Size(w, h));
            grid.Arrange(new Rect(0, 0, w, h));
            grid.UpdateLayout();
            File.WriteAllBytes($"artifacts/preview/{name}.png", Render(grid, w, h));
        }
        static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

        Capture("home");
        if (win.QuickLaunch.Visibility != Visibility.Visible || win.RepairButton.IsEnabled)
            throw new InvalidOperationException("Unexpected startup controls.");
        Click(win.VoiceNav);
        Capture("voice");
        Click(win.QualityNav);
        Capture("quality");
        if (win.SaveQuality.IsEnabled || win.ClearQuality.IsEnabled || win.QualityPage.Visibility != Visibility.Visible)
            throw new InvalidOperationException("Unexpected performance defaults.");
        Click(win.StartQuality);
        if (win.Home.Visibility != Visibility.Visible || win.Activity.Visibility != Visibility.Collapsed)
            throw new InvalidOperationException("Idle test must lead to the target selector.");
        Click(win.SettingsNav);
        Capture("settings");
        win.SystemOnly.IsChecked = true;
        win.SystemOnly.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        if (win.ResolverLabel.Text != "Sistem DNS’i") throw new InvalidOperationException("Stale DNS label.");
        win.Cloud.IsChecked = true;
        win.Cloud.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        win.Custom.IsChecked = true;
        win.Custom.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        if (win.CustomField.Visibility != Visibility.Visible || win.QuickLaunch.Visibility != Visibility.Collapsed)
            throw new InvalidOperationException("Unexpected target controls.");
        win.Custom.IsChecked = false;
        win.Custom.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Click(win.HelpNav);
        Capture("help");
        Click(win.HomeNav);

        var icon = (ImageSource)app.FindResource("Crane");
        using (var file = new BinaryWriter(File.Create("artifacts/preview/Turna.ico")))
        {
            int[] sizes = [16, 24, 32, 48, 64, 128, 256];
            var blobs = new List<byte[]>();
            file.Write((ushort)0);
            file.Write((ushort)1);
            file.Write((ushort)sizes.Length);
            foreach (int s in sizes)
            {
                var visual = new DrawingVisual();
                using (var dc = visual.RenderOpen())
                {
                    dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromRgb(16, 38, 49)), null,
                        new Rect(0, 0, s, s), s * .23, s * .23);
                    dc.DrawImage(icon, new Rect(.055 * s, .19 * s, .89 * s, .61 * s));
                }
                var bytes = Render(visual, s, s);
                file.Write((byte)s);
                file.Write((byte)s);
                file.Write((ushort)0);
                file.Write((ushort)1);
                file.Write((ushort)32);
                file.Write(bytes.Length);
                file.Write(6 + 16 * sizes.Length + blobs.Sum(b => b.Length));
                blobs.Add(bytes);
            }
            blobs.ForEach(file.Write);
        }
        var steps = new MainWindow(null);
        steps.ShowDesktopProgress(new DesktopProgress(DesktopStage.WaitingForUpdate, false, false, false, false), 20);
        if (steps.UpdatePanel.Visibility != Visibility.Visible || steps.DesktopSteps.Visibility != Visibility.Visible)
            throw new InvalidOperationException("Missing desktop repair when no update reply was seen.");
        steps.ShowDesktopProgress(new DesktopProgress(DesktopStage.Gateway, false, false, true, true), 21);
        if (steps.UpdatePanel.Visibility != Visibility.Collapsed || steps.GatewayStep.Text != "Bağlantı açık")
            throw new InvalidOperationException("Stale repair after the gateway replied.");
        steps.Close();
        if (live)
        {
            win.Roblox.IsChecked = true;
            win.Roblox.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await win.BeginAsync();
            if (!win.CardButton.IsEnabled) throw new InvalidOperationException("No measurements.");
            Console.WriteLine(win.Summary.Text);
            Capture("connected");
            if (win.UpdatePanel.Visibility != Visibility.Collapsed || win.Activity.Visibility != Visibility.Visible)
                throw new InvalidOperationException("Unexpected repair or activity state.");
            Capture("small", 950, 610);
            Click(win.ResultsNav);
            Capture("results");
            var firstRow = win.Rows.Children.OfType<Expander>().First();
            firstRow.IsExpanded = true;
            Capture("details");
            if (firstRow.Content is not StackPanel { ActualHeight: > 0 })
                throw new InvalidOperationException("Route details were not rendered.");
            firstRow.IsExpanded = false;
            Click(win.VoiceNav);
            await win.CheckVoiceAsync();
            Capture("voice-session");
            win.WriteCard("artifacts/preview/card.png");
            if (quality)
            {
                Click(win.QualityNav);
                await win.MeasureQualityAsync();
                Capture("performance");
                if (!win.SaveQuality.IsEnabled || win.Timeline.Children.Count == 0)
                    throw new InvalidOperationException("Performance test failed. " + win.QualityStatus.Text + win.Message.Text);
                Console.WriteLine($"HTTPS {win.ResponseCount.Text}, fresh {win.FreshTime.Text}, pooled {win.PooledTime.Text}");
                Click(win.ClearQuality);
                if (win.SaveQuality.IsEnabled || win.Timeline.Children.Count != 0)
                    throw new InvalidOperationException("Failed to clear history.");
            }
            win.OnNetworkChanged(false);
            if (win.Retry.IsEnabled || win.CardButton.IsEnabled || win.NetworkNotice.Visibility != Visibility.Visible)
                throw new InvalidOperationException("Offline results must be invalidated.");
            win.OnNetworkChanged(true);
            await win.RecheckNetworkAsync();
            if (!win.Retry.IsEnabled || !win.CardButton.IsEnabled || win.NetworkNotice.Visibility != Visibility.Collapsed)
                throw new InvalidOperationException("Automatic refresh failed.");
            win.OnNetworkChanged(true);
            win.AutoRefresh.IsChecked = false;
            win.AutoRefresh.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            win.OnNetworkChanged(true);
            await win.RecheckNetworkAsync();
            if (!win.Retry.IsEnabled || win.CardButton.IsEnabled)
                throw new InvalidOperationException("Manual refresh preference was ignored.");
            await Task.WhenAll(win.StopAsync(), win.StopAsync());
            if (win.NetworkNotice.Visibility != Visibility.Collapsed || !win.Discord.IsEnabled || win.Copy.IsEnabled)
                throw new InvalidOperationException("Incomplete session teardown.");
        }
        win.Close();
        Console.WriteLine("PASS: UI state and layout");
    }

    private static byte[] Render(Visual element, int w, int h)
    {
        var bitmap = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(element);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var data = new MemoryStream();
        encoder.Save(data);
        return data.ToArray();
    }
}
