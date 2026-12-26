using System.Security.Principal;
using System.Windows;

namespace Turna;

public partial class App : Application
{
    private EventWaitHandle? activation;
    private RegisteredWaitHandle? wait;

    protected override async void OnStartup(StartupEventArgs e)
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

        if (e.Args is ["--self-test"])
        {
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            int status;
            try { status = await PackageCheck.RunAsync(); }
            catch (Exception) { status = 1; }
            Shutdown(status);
            return;
        }

        // The helper above must never be mistaken for a second application window.
        using var user = WindowsIdentity.GetCurrent();
        string channel = $@"Local\Turna.Window.{user.User!.Value}";
        activation = new EventWaitHandle(false, EventResetMode.AutoReset, channel, out bool first);
        if (!first)
        {
            activation.Set();
            Shutdown();
            return;
        }
        var window = new MainWindow();
        wait = ThreadPool.RegisterWaitForSingleObject(activation, (_, _) =>
        {
            if (!Dispatcher.HasShutdownStarted) Dispatcher.InvokeAsync(window.Restore);
        }, null, Timeout.Infinite, false);
        window.Show();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        wait?.Unregister(null);
        activation?.Dispose();
        base.OnExit(e);
    }
}
