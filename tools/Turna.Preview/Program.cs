using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Turna;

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
        var task = Run(app, args.Contains("--live"), args.Contains("--compare"));
        var frame = new DispatcherFrame();
        task.GetAwaiter().OnCompleted(() => frame.Continue = false);
        Dispatcher.PushFrame(frame);
        task.GetAwaiter().GetResult();
    }

    private static async Task Run(App app, bool live, bool compare)
    {
        var win = new MainWindow();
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
        Click(win.CompareNav);
        Capture("compare");
        if (win.ComparisonRows.Children.Count != 6 || win.SaveComparison.IsEnabled)
            throw new InvalidOperationException("Unexpected comparison defaults.");
        if (compare)
        {
            await win.CompareAsync(Turna.Core.ComparisonMode.Turna);
            Capture("comparison-live");
            if (!win.SaveComparison.IsEnabled)
                throw new InvalidOperationException("Comparison failed. " + win.RunDetail.Text);
        }
        Click(win.SettingsNav);
        Capture("settings");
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
        if (live)
        {
            win.Roblox.IsChecked = true;
            win.Roblox.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await win.BeginAsync();
            if (!win.CardButton.IsEnabled) throw new InvalidOperationException("No measurements.");
            Console.WriteLine(win.Summary.Text);
            Capture("connected", 1060, 875);
            Capture("small", 950, 610);
            Click(win.ResultsNav);
            Capture("results");
            Click(win.VoiceNav);
            await win.CheckVoiceAsync();
            Capture("voice-session");
            win.WriteCard("artifacts/preview/card.png");
            await win.StopAsync();
        }
        win.Close();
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
