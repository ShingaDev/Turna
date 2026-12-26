using System.Windows;

namespace Turna;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        if (e.Args.Length > 0 && e.Args[0] == UpdateHelper.Command)
        {
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            int code = e.Args.Length == 2 && Guid.TryParseExact(e.Args[1], "N", out var id)
                ? UpdateHelper.RunElevatedAsync(id).GetAwaiter().GetResult() : 1;
            Shutdown(code);
            return;
        }
        new MainWindow().Show();
    }
}
