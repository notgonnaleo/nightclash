using Avalonia.Controls;
using Nightclash.Launcher.Services;
using Nightclash.Shared.Models;

namespace Nightclash.Launcher.Pages;

/// <summary>
/// What the player sees while the launcher changes to another version of itself.
/// </summary>
public partial class UpdatePage : UserControl
{
    public UpdatePage()
    {
        InitializeComponent();
    }

    /// <summary>
    /// Installs the release. Null when the launcher only has to close, else why it did not work.
    /// </summary>
    public Task<string?> InstallUpdate(LauncherRelease release)
    {
        VersionText.Text = $"Changing to v{release.Version}. It opens again by itself.";
        return LauncherUpdateService.InstallUpdate(release, new Progress<double>(value => Progress.Value = value));
    }
}
