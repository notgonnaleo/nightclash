using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Nightclash.Launcher.Models;
using Nightclash.Launcher.Services;
using Nightclash.Shared.Models;

namespace Nightclash.Launcher.Pages;

/// <summary>
/// The first page: what Nightclash is, the patch notes, the version to play and the PLAY button.
/// </summary>
public partial class MainPage : UserControl
{
    private Window? _window;
    private ModRelease? _release;
    private bool _isLoadingVersions;
    private bool _needsSetup;
    private bool _isStarting;
    private string? _startProblem;

    /// <summary>
    /// The player wants to install what is missing, or this release. Null when the installed mod stays.
    /// </summary>
    public event EventHandler<ModRelease?>? SetupRequested;

    /// <summary>
    /// True when the game begins to start, false when it did not start after all.
    /// </summary>
    public event EventHandler<bool>? StartingChanged;

    /// <summary>
    /// The game is on its way.
    /// </summary>
    public event EventHandler? GameStarted;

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

    /// <summary>
    /// Asks which versions there are.
    /// </summary>
    private async Task LoadVersions()
    {
        _isLoadingVersions = true;
        ShowModStatus();
        List<ModRelease> releases = await ReleaseService.GetReleases();
        _isLoadingVersions = false;

        ModRelease? release = VersionService.GetDefaultRelease(releases);
        VersionPanel.IsVisible = VersionService.CanChoose(releases);
        VersionPicker.ItemsSource = releases;
        VersionPicker.SelectedItem = release;
        _release = release;
        ShowPatchNotes();
        ShowModStatus();
        await VersionService.UpdateServerVersion();
    }

    private void OnVersionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (!_isStarting && VersionPicker.SelectedItem is ModRelease release)
        {
            _release = release;
            ShowPatchNotes();
            ShowModStatus();
        }
    }

    /// <summary>
    /// Shows the patch notes of the chosen version.
    /// </summary>
    private void ShowPatchNotes()
    {
        if (_release != null && _release.Notes != "")
        {
            PatchNotes.Text = _release.Notes;
        }
        else
        {
            PatchNotes.Text = "No patch notes yet.";
        }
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
            SetupRequested?.Invoke(this, _release);
            return;
        }

        ShowStarting();
        _startProblem = await PlayService.StartGame();
        if (_startProblem == null)
        {
            GameStarted?.Invoke(this, EventArgs.Empty);
            return;
        }

        _isStarting = false;
        VersionPicker.IsEnabled = true;
        StartingChanged?.Invoke(this, false);
        ShowModStatus();
    }

    private void ShowStarting()
    {
        _isStarting = true;
        StartingChanged?.Invoke(this, true);
        PlayButton.IsEnabled = false;
        VersionPicker.IsEnabled = false;
        StatusText.Text = "Starting the game";
        StatusDetail.Text = "The launcher stays next to the clock while you play.";
    }

    private void ShowModStatus()
    {
        ModStatus status = ModStatusService.GetModStatus();
        bool needsInstall = status.State == ModState.Ready && VersionService.NeedsInstall(_release);
        string? installedVersion = VersionService.GetInstalledVersion();
        bool isUpdate = needsInstall && installedVersion != null
            && VersionService.GetVersionNumber(_release!.Version) >= VersionService.GetVersionNumber(installedVersion);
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
            case ModState.Ready when _isLoadingVersions:
                StatusText.Text = "Looking for a new version";
                StatusDetail.Text = "";
                break;
            case ModState.Ready when needsInstall:
                StatusText.Text = isUpdate ? "There is a new version" : "Another version is installed";
                StatusDetail.Text = $"You have v{installedVersion}. This one is v{_release!.Version}.";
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

        bool isIncomplete = status.State is not (ModState.Ready or ModState.GameRunning);
        _needsSetup = isIncomplete || needsInstall;
        PlayText.Text = isIncomplete ? "SETUP" : isUpdate ? "UPDATE" : needsInstall ? "INSTALL" : "PLAY";
        PlayButton.IsEnabled = status.State != ModState.GameRunning && !_isLoadingVersions;

        bool isReady = status.State == ModState.Ready && !needsInstall && !_isLoadingVersions;
        bool hasProblem = status.State is ModState.GameNotFound or ModState.FilesMissing || (isReady && _startProblem != null);
        StatusMark.Classes.Set("good", isReady && !hasProblem);
        StatusMark.Classes.Set("bad", hasProblem);
    }
}
