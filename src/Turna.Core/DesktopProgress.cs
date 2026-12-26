namespace Turna.Core;

public enum DesktopStage { Starting, WaitingForUpdate, Updating, Downloading, App, Gateway, Reconnecting, Closed }

// Only traffic seen on the isolated desktop listener can advance these stages.
// A gateway reply is evidence of traffic, not a login or a successful voice call.
public readonly record struct DesktopProgress(DesktopStage Stage, bool Update, bool Download, bool App, bool Gateway)
{
    public static DesktopProgress Observe(DesktopTraffic baseline, DesktopTraffic current, long seconds, bool running)
    {
        bool update = current.UpdateReplies > baseline.UpdateReplies;
        bool download = current.DownloadReplies > baseline.DownloadReplies;
        bool app = current.AppReplies > baseline.AppReplies;
        bool seen = current.GatewayReplies > baseline.GatewayReplies;
        bool active = seen && current.ActiveGateways > 0;
        var stage = active ? DesktopStage.Gateway :
            !running && seconds >= 5 ? DesktopStage.Closed :
            seen ? DesktopStage.Reconnecting :
            app ? DesktopStage.App :
            download ? DesktopStage.Downloading :
            update ? DesktopStage.Updating :
            seconds >= 18 ? DesktopStage.WaitingForUpdate :
            DesktopStage.Starting;
        return new(stage, update, download, app, active);
    }

    public bool OfferRepair => Stage == DesktopStage.WaitingForUpdate ||
        (Stage == DesktopStage.Closed && !Update && !Download && !App);
}
