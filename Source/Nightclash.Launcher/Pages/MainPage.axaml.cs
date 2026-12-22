using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Nightclash.Launcher.Models;
using Nightclash.Launcher.Services;

namespace Nightclash.Launcher.Pages;

/// <summary>
/// The first page: what Nightclash is, the patch notes, the version to play and the PLAY button.
/// </summary>
public partial class MainPage : UserControl
{
    private Window? _window;

    /// <summary>
    /// The player wants to install what is missing.
    /// </summary>
    public event EventHandler? SetupRequested;

    public MainPage()
    {
        InitializeComponent();
        VersionPicker.ItemsSource = VersionService.GetVersions();
        VersionPicker.SelectedIndex = 0;
    }

    /// <summary>
    /// Shows the state now, and again every time the player comes back to the launcher.
    /// </summary>
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        ShowModStatus();
        _window = TopLevel.GetTopLevel(this) as Window;
        if (_window != null)
        {
            _window.Activated += OnWindowActivated;
        }
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        if (_window != null)
        {
            _window.Activated -= OnWindowActivated;
            _window = null;
        }
    }

    private void OnWindowActivated(object? sender, EventArgs e)
    {
        ShowModStatus();
    }

    private void OnPlayClick(object? sender, RoutedEventArgs e)
    {
        // Only SETUP for now: PLAY stays off until the launcher can start the game.
        SetupRequested?.Invoke(this, EventArgs.Empty);
    }

    private void ShowModStatus()
    {
        ModStatus status = ModStatusService.GetModStatus();
        switch (status.State)
        {
            case ModState.GameNotFound:
                StatusText.Text = "Game not found";
                StatusDetail.Text = "ELDEN RING NIGHTREIGN is not in your Steam libraries.";
                break;
            case ModState.SeamlessCoopNotInstalled:
                StatusText.Text = "Setup not done";
                StatusDetail.Text = "Seamless Co-op is not installed.";
                break;
            case ModState.ModNotInstalled:
                StatusText.Text = "Setup not done";
                StatusDetail.Text = "Nightclash is not installed.";
                break;
            case ModState.FilesMissing:
                StatusText.Text = "Files missing";
                StatusDetail.Text = string.Join(", ", status.MissingFiles);
                break;
            case ModState.GameRunning:
                StatusText.Text = "The game is running";
                StatusDetail.Text = "Close it before you start it again.";
                break;
            case ModState.Ready:
                StatusText.Text = "Ready to play";
                StatusDetail.Text = SaveService.HasSave() ? "" : "You have no save yet. Choose one in Saves, or the game starts a new character.";
                break;
        }

        bool needsSetup = status.State is not (ModState.Ready or ModState.GameRunning);
        PlayText.Text = needsSetup ? "SETUP" : "PLAY";
        PlayButton.IsEnabled = needsSetup;

        bool hasProblem = status.State is ModState.GameNotFound or ModState.FilesMissing;
        StatusMark.Classes.Set("good", status.State == ModState.Ready);
        StatusMark.Classes.Set("bad", hasProblem);
    }
}
