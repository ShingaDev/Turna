using System.Windows;
using Turna.Core;

namespace Turna;

public partial class MainWindow
{
    private readonly string? preferencesFile;
    private Resolver SelectedResolver => SystemOnly.IsChecked == true ? Resolver.SystemOnly :
        Google.IsChecked == true ? Resolver.Google : Resolver.Cloudflare;

    private void ApplyPreferences(Preferences settings)
    {
        Cloud.IsChecked = settings.Dns == Resolver.Cloudflare;
        Google.IsChecked = settings.Dns == Resolver.Google;
        SystemOnly.IsChecked = settings.Dns == Resolver.SystemOnly;
        Discord.IsChecked = settings.Discord;
        Roblox.IsChecked = settings.Roblox;
        AutoRefresh.IsChecked = settings.RefreshOnChange;
        TrayOnMinimize.IsChecked = settings.MinimizeToTray;
        UpdateSelection();
        UpdatePreferenceLabels();
    }

    private void PreferenceChanged(object sender, RoutedEventArgs e) => SavePreferences();

    private void UpdatePreferenceLabels()
    {
        ResolverLabel.Text = SelectedResolver switch
        {
            Resolver.SystemOnly => "Sistem DNS’i",
            Resolver.Google => "Otomatik · Google",
            _ => "Otomatik · Cloudflare"
        };
        RefreshLabel.Text = AutoRefresh.IsChecked == true ? "Yeniden ölç" : "Elle ölç";
    }

    private void SavePreferences()
    {
        UpdatePreferenceLabels();
        if (stale) ScheduleRefresh();
        if (preferencesFile == null) return;
        var settings = new Preferences(SelectedResolver, Discord.IsChecked == true, Roblox.IsChecked == true,
            AutoRefresh.IsChecked == true, TrayOnMinimize.IsChecked == true);
        if (!settings.Save(preferencesFile)) ShowNotice("Tercihlerin yalnızca bu oturumda kullanılacak.");
    }

    private void UpdateSelection()
    {
        int count = new[] { Discord, Roblox, Custom }.Count(c => c.IsChecked == true);
        Selection.Text = count > 0 ? $"{count} seçili" : "Bir hedef seç";
    }
}
