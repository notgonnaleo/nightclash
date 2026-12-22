using System.Diagnostics;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Nightclash.Launcher.Models;
using Nightclash.Launcher.Services;

namespace Nightclash.Launcher.Pages;

/// <summary>
/// The settings: the game's folder, the background, the logs, uninstalling the mod, and the versions on this PC.
/// </summary>
public partial class SettingsPage : UserControl
{
    /// <summary>
    /// The player turned the moving background on or off.
    /// </summary>
    public event EventHandler? BackgroundChanged;

    public SettingsPage()
    {
        InitializeComponent();
        ShowSettings();
    }

    private void ShowSettings()
    {
        string? gameDirectory = SetupService.GetGameDirectory();
        GameText.Text = gameDirectory ?? "Not found. Choose the folder that holds nightreign.exe.";
        OpenGameButton.IsVisible = gameDirectory != null;

        BackgroundSwitch.IsChecked = SettingsService.IsBackgroundAnimated();

        bool hasLogs = SettingsService.GetNewestLog() != null;
        LogText.Text = hasLogs ? "Send us the newest one when something goes wrong." : "None yet. The mod writes them while you play.";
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
