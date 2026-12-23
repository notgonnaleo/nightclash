using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Nightclash.Launcher.Models;
using Nightclash.Launcher.Services;
using Nightclash.Shared.Models;

namespace Nightclash.Launcher.Pages;

/// <summary>
/// The settings: the game's folder, the launcher's version, the background, the logs, uninstalling the mod, and the versions on this PC.
/// </summary>
public partial class SettingsPage : UserControl
{
    private List<LauncherRelease> _launcherReleases = [];

    /// <summary>
    /// The player turned the moving background on or off.
    /// </summary>
    public event EventHandler? BackgroundChanged;

    /// <summary>
    /// The launcher has to change to this version of itself.
    /// </summary>
    public event EventHandler<LauncherRelease>? LauncherUpdateRequested;

    public SettingsPage() : this(null)
    {
    }

    /// <summary>
    /// The page, with what went wrong before it opened, or null.
    /// </summary>
    public SettingsPage(string? problem)
    {
        InitializeComponent();
        ShowSettings();
        if (problem != null)
        {
            ShowMessage(problem, false);
        }
    }

    protected override async void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _launcherReleases = await LauncherUpdateService.GetReleases();

        // Our server only sends a beta to a player with beta access: nobody else has anything to choose.
        LauncherRow.IsVisible = _launcherReleases.Any(release => release.Channel == ReleaseChannel.Beta);
        ChannelPicker.ItemsSource = Enum.GetValues<ReleaseChannel>();
        ChannelPicker.SelectedItem = LauncherUpdateService.GetChannel();
        ShowLauncherChannel();
    }

    private void ShowLauncherChannel()
    {
        bool hasStable = _launcherReleases.Any(release => release.Channel == ReleaseChannel.Stable);
        if (LauncherUpdateService.GetChannel() == ReleaseChannel.Beta)
        {
            LauncherText.Text = "You get every new beta of the launcher.";
        }
        else
        {
            LauncherText.Text = hasStable
                ? "You only get the finished versions."
                : "There is no stable version yet. You keep this one until it comes out.";
        }
    }

    private void OnChannelChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (ChannelPicker.SelectedItem is not ReleaseChannel channel || channel == LauncherUpdateService.GetChannel())
        {
            return;
        }

        LauncherUpdateService.UpdateChannel(channel);
        ShowLauncherChannel();
        LauncherRelease? release = LauncherUpdateService.GetUpdate(_launcherReleases);
        if (release != null)
        {
            LauncherUpdateRequested?.Invoke(this, release);
        }
    }

    private void ShowSettings()
    {
        string? gameDirectory = SetupService.GetGameDirectory();
        GameText.Text = gameDirectory ?? "Not found. Choose the folder that holds nightreign.exe.";
        OpenGameButton.IsVisible = gameDirectory != null;

        BackgroundSwitch.IsChecked = SettingsService.IsBackgroundAnimated();

        bool hasLogs = SettingsService.GetNewestLog() != null;
        LogText.Text = hasLogs ? "They are sent to us when you open the launcher, so we can fix what goes wrong." : "None yet. The mod writes them while you play.";
        ShowLogButton.IsVisible = hasLogs;

        UninstallRow.IsVisible = SettingsService.IsModInstalled();

        InstalledVersions versions = SettingsService.GetVersions();
        VersionText.Text = $"Launcher {versions.Launcher}   ·   Nightclash {versions.Mod}   ·   Seamless Co-op {versions.SeamlessCoop}";
    }

    private void OnOpenGameClick(object? sender, RoutedEventArgs e)
    {
        string? gameDirectory = SetupService.GetGameDirectory();
        if (gameDirectory != null)
        {
            Process.Start(new ProcessStartInfo(gameDirectory) { UseShellExecute = true });
        }
    }

    private async void OnChangeGameClick(object? sender, RoutedEventArgs e)
    {
        string? directory = await SetupPage.ChooseGameDirectory(this);
        if (directory != null)
        {
            bool isGame = SetupService.UpdateGameDirectory(directory);
            ShowSettings();
            ShowMessage(isGame ? "Game folder saved." : "There is no nightreign.exe in that folder.", isGame);
        }
    }

    private void OnBackgroundChanged(object? sender, RoutedEventArgs e)
    {
        bool isAnimated = BackgroundSwitch.IsChecked == true;
        if (isAnimated != SettingsService.IsBackgroundAnimated())
        {
            SettingsService.UpdateBackgroundAnimated(isAnimated);
            BackgroundChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    private void OnShowLogClick(object? sender, RoutedEventArgs e)
    {
        string? log = SettingsService.GetNewestLog();
        if (log != null)
        {
            // Opens the folder with that file selected, ready to drag into a message.
            Process.Start("explorer.exe", $"/select,\"{log}\"");
        }
    }

    private void OnUninstallClick(object? sender, RoutedEventArgs e)
    {
        ShowConfirm(true);
    }

    private void OnCancelClick(object? sender, RoutedEventArgs e)
    {
        ShowConfirm(false);
    }

    private async void OnConfirmClick(object? sender, RoutedEventArgs e)
    {
        IsEnabled = false;
        string? problem = await SetupService.UninstallMod();
        IsEnabled = true;

        ShowConfirm(false);
        ShowSettings();
        ShowMessage(problem ?? "Nightclash was uninstalled.", problem == null);
    }

    private void ShowConfirm(bool isAsking)
    {
        ConfirmPanel.IsVisible = isAsking;
        VersionText.IsVisible = !isAsking;
        Message.Text = "";
    }

    private void ShowMessage(string text, bool isGood)
    {
        Message.Classes.Set("bad", !isGood);
        Message.Text = text;
    }
}
