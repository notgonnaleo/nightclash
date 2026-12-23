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
    private bool _needsSetup;
    private bool _isStarting;
    private string? _startProblem;

    /// <summary>
    /// The player wants to install what is missing.
    /// </summary>
    public event EventHandler? SetupRequested;

    /// <summary>
    /// True when the game begins to start, false when it did not start after all.
    /// </summary>
    public event EventHandler<bool>? StartingChanged;

    public MainPage()
    {
        InitializeComponent();
    }

    /// <summary>
    /// Shows the state now, and again every time the player comes back to the launcher.
    /// </summary>
    protected override async void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        ShowModStatus();
        _window = TopLevel.GetTopLevel(this) as Window;
        if (_window != null)
        {
            _window.Activated += OnWindowActivated;
        }
        await LoadVersions();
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

    private async Task LoadVersions()
    {
        VersionPicker.PlaceholderText = "Looking for it";
        List<ModVersion> versions = await VersionService.GetVersions();
        VersionPicker.ItemsSource = versions;
        VersionPicker.SelectedIndex = versions.Count > 0 ? 0 : -1;
        VersionPicker.PlaceholderText = "No connection";
    }

    private void OnWindowActivated(object? sender, EventArgs e)
    {
        if (!_isStarting)
        {
            ShowModStatus();
        }
    }

    private async void OnPlayClick(object? sender, RoutedEventArgs e)
    {
        if (_needsSetup)
        {
            SetupRequested?.Invoke(this, EventArgs.Empty);
            return;
        }

        ShowStarting();
        _startProblem = await PlayService.StartGame();
        if (_startProblem == null)
        {
            // Nothing left to do here: the game does not need the launcher open.
            _window?.Close();
            return;
        }

        _isStarting = false;
        StartingChanged?.Invoke(this, false);
        ShowModStatus();
    }

    private void ShowStarting()
    {
        _isStarting = true;
        StartingChanged?.Invoke(this, true);
        PlayButton.IsEnabled = false;
        StatusText.Text = "Starting the game";
        StatusDetail.Text = "The launcher closes by itself in a few seconds.";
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
            case ModState.Ready when _startProblem != null:
                StatusText.Text = "The game did not start";
                StatusDetail.Text = _startProblem;
                break;
            case ModState.Ready:
                StatusText.Text = "Ready to play";
                StatusDetail.Text = SaveService.HasSave() ? "" : "You have no save yet. Choose one in Saves, or the game starts a new character.";
                break;
        }

        _needsSetup = status.State is not (ModState.Ready or ModState.GameRunning);
        PlayText.Text = _needsSetup ? "SETUP" : "PLAY";
        PlayButton.IsEnabled = status.State != ModState.GameRunning;

        bool isReady = status.State == ModState.Ready;
        bool hasProblem = status.State is ModState.GameNotFound or ModState.FilesMissing || (isReady && _startProblem != null);
        StatusMark.Classes.Set("good", isReady && !hasProblem);
        StatusMark.Classes.Set("bad", hasProblem);
    }
}
