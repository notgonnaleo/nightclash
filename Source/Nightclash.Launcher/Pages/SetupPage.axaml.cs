using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Nightclash.Launcher.Models;
using Nightclash.Launcher.Services;
using Nightclash.Shared.Models;

namespace Nightclash.Launcher.Pages;

/// <summary>
/// The setup: the game's folder, Seamless Co-op, Nightclash, the save. It opens on the first step that still has something to do.
/// </summary>
public partial class SetupPage : UserControl
{
    private readonly ModRelease? _chosenRelease;
    private SetupStep _step;
    private ModRelease? _release;
    private SaveOverview _saves = new();
    private List<SaveCharacter> _steamCharacters = [];
    private bool _isLoadingRelease;
    private bool _isInstalling;

    /// <summary>
    /// The player is done with the setup, or leaves it for later.
    /// </summary>
    public event EventHandler? Closed;

    // Avalonia asks every page for one without parameters.
    public SetupPage() : this(null)
    {
    }

    /// <summary>
    /// The setup for the release the player chose. Null keeps the installed one, or installs the latest stable when there is none.
    /// </summary>
    public SetupPage(ModRelease? chosenRelease)
    {
        InitializeComponent();
        _chosenRelease = chosenRelease;
        _release = chosenRelease;
        _step = SetupService.GetNextStep(chosenRelease);
        ShowStep();
    }

    protected override async void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        await LoadSaves();
        if (_release == null)
        {
            await LoadRelease();
        }
    }

    private async Task LoadSaves()
    {
        _saves = await Task.Run(SaveService.GetSaves);
        _steamCharacters = await Task.Run(SaveService.GetSteamCharacters);
        ShowStep();
    }

    private async Task LoadRelease()
    {
        _isLoadingRelease = true;
        ShowStep();
        _release = await ReleaseService.GetLatestRelease();
        _isLoadingRelease = false;
        ShowStep();
    }

    private void ShowStep()
    {
        // A step can be opened when everything after it is done too: only what is missing blocks the way.
        SetupStep nextStep = SetupService.GetNextStep(_chosenRelease);
        bool isStepDone = nextStep > _step;

        GamePanel.IsVisible = _step == SetupStep.GameFolder;
        CoopPanel.IsVisible = _step == SetupStep.SeamlessCoop;
        ModPanel.IsVisible = _step == SetupStep.Nightclash;
        SavePanel.IsVisible = _step == SetupStep.Save;
        DonePanel.IsVisible = _step == SetupStep.Done;

        ShowMark(GameMark, SetupStep.GameFolder, nextStep);
        ShowMark(CoopMark, SetupStep.SeamlessCoop, nextStep);
        ShowMark(ModMark, SetupStep.Nightclash, nextStep);
        ShowMark(SaveMark, SetupStep.Save, nextStep);
        ShowMark(DoneMark, SetupStep.Done, nextStep);

        ShowGameFolder();
        ShowSeamlessCoop(nextStep > SetupStep.SeamlessCoop);
        ShowRelease(nextStep > SetupStep.Nightclash);
        ShowSaveChoice(nextStep > SetupStep.Save);

        bool canInstall = _step == SetupStep.Nightclash && !isStepDone;
        bool canCopySave = _step == SetupStep.Save && !isStepDone;
        NextButton.Content = _step == SetupStep.Done ? "DONE" : canInstall ? "INSTALL" : canCopySave ? "COPY MY STEAM SAVE" : "CONTINUE";
        NextButton.IsEnabled = !_isInstalling
            && (_step == SetupStep.Done || isStepDone || (canInstall && _release != null) || (canCopySave && _steamCharacters.Count > 0));
        BackButton.IsVisible = _step != SetupStep.GameFolder && _step != SetupStep.Done;
        BackButton.IsEnabled = !_isInstalling;
        CloseButton.IsVisible = _step != SetupStep.Done;
        CloseButton.IsEnabled = !_isInstalling;
    }

    private void ShowMark(TextBlock mark, SetupStep step, SetupStep nextStep)
    {
        mark.Classes.Set("good", step < nextStep && step != _step);
        mark.Classes.Set("off", step >= nextStep && step != _step);
    }

    private void ShowGameFolder()
    {
        string? gameDirectory = SetupService.GetGameDirectory();
        GameText.Text = gameDirectory != null ? "Found the game" : "Not found automatically";
        GameDetail.Text = gameDirectory ?? "Choose the folder that holds nightreign.exe.";
    }

    private void ShowSeamlessCoop(bool isInstalled)
    {
        bool isOtherVersion = isInstalled && _release != null && SetupService.IsOtherSeamlessCoopVersion(_release);
        CoopField.IsVisible = isInstalled;
        CoopText.Text = isOtherVersion ? "Another version is installed" : "Seamless Co-op is installed";
        CoopDetail.Text = isOtherVersion
            ? $"This release was tested with v{_release!.SeamlessCoop.Version}. Everyone in a match needs the same version."
            : "Nothing to do here.";

        CoopInstall.IsVisible = !isInstalled || isOtherVersion;
        CoopInstall.IsEnabled = !_isInstalling;
        string version = _release != null ? $" (v{_release.SeamlessCoop.Version})" : "";
        CoopFirst.Text = $"1.  Open the page and download the Main file{version}. Nexus needs a free account.";
    }

    private void ShowRelease(bool isInstalled)
    {
        ReleaseNotesScroll.IsVisible = _release != null;
        RetryButton.IsVisible = _release == null && !_isLoadingRelease;
        if (_release != null)
        {
            double megabytes = _release.Zip.Size / 1048576.0;
            bool isBeta = _release.Channel == ReleaseChannel.Beta;
            ReleaseText.Text = isInstalled ? "Nightclash is installed" : isBeta ? "The latest beta" : "The latest version";
            ReleaseDetail.Text = (isInstalled ? isBeta ? "Latest beta: " : "Latest version: " : "") + $"v{_release.Version} · {_release.Published:yyyy-MM-dd} · {megabytes:F1} MB";
            ReleaseNotes.Text = _release.Notes;
        }
        else if (_isLoadingRelease)
        {
            ReleaseText.Text = "Looking for the latest version";
            ReleaseDetail.Text = "One moment.";
        }
        else
        {
            ReleaseText.Text = "Could not find the latest version";
            ReleaseDetail.Text = "Check your connection and try again.";
        }
    }

    private void ShowSaveChoice(bool hasSave)
    {
        SaveField.IsVisible = hasSave;
        SaveDetail.Text = GetNames(_saves.Characters);
        SaveChoice.IsVisible = !hasSave;
        SaveChoice.IsEnabled = !_isInstalling;

        bool hasSteamSave = _steamCharacters.Count > 0;
        SteamSaveText.Text = hasSteamSave ? "Your Steam save" : "No Steam save found";
        SteamSaveDetail.Text = hasSteamSave
            ? $"{GetNames(_steamCharacters)}. A copy: the Steam save itself is not changed."
            : _saves.Account == null ? _saves.Problem : "Use the unlocked save below.";
    }

    private static string GetNames(IReadOnlyList<SaveCharacter> characters)
    {
        return string.Join(", ", characters.Select(character => character.Name));
    }

    /// <summary>
    /// Asks the player for the game's folder. Null when they close the window.
    /// </summary>
    public static async Task<string?> ChooseGameDirectory(Visual page)
    {
        IStorageProvider storage = TopLevel.GetTopLevel(page)!.StorageProvider;
        IReadOnlyList<IStorageFolder> folders = await storage.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = "Choose the folder that holds nightreign.exe",
        });
        return folders.FirstOrDefault()?.TryGetLocalPath();
    }

    private async void OnChooseGameClick(object? sender, RoutedEventArgs e)
    {
        string? directory = await ChooseGameDirectory(this);
        if (directory == null)
        {
            return;
        }

        bool isGame = SetupService.UpdateGameDirectory(directory);
        Message.Classes.Set("bad", !isGame);
        Message.Text = isGame ? "" : "There is no nightreign.exe in that folder.";
        ShowStep();
    }

    private void OnOpenNexusClick(object? sender, RoutedEventArgs e)
    {
        SetupService.OpenSeamlessCoopPage();
    }

    private async void OnFindCoopClick(object? sender, RoutedEventArgs e)
    {
        await Install("Installing Seamless Co-op", _ => SetupService.InstallSeamlessCoopFromDownloads());
    }

    private async void OnChooseCoopClick(object? sender, RoutedEventArgs e)
    {
        IStorageProvider storage = TopLevel.GetTopLevel(this)!.StorageProvider;
        IReadOnlyList<IStorageFile> files = await storage.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Choose the Seamless Co-op zip you downloaded",
            FileTypeFilter = [new FilePickerFileType("Zip") { Patterns = ["*.zip"] }],
        });
        string? zipPath = files.FirstOrDefault()?.TryGetLocalPath();
        if (zipPath != null)
        {
            await Install("Installing Seamless Co-op", _ => SetupService.InstallSeamlessCoop(zipPath));
        }
    }

    private void OnOpenSavePageClick(object? sender, RoutedEventArgs e)
    {
        SaveService.OpenUnlockedSavePage();
    }

    private async void OnChooseSaveClick(object? sender, RoutedEventArgs e)
    {
        string? path = await SavesPage.ChooseSaveFile(this);
        if (path != null)
        {
            await Install("Copying the save", _ => SaveService.AddUnlockedCharacter(path));
            await LoadSaves();
        }
    }

    private void OnNewSaveClick(object? sender, RoutedEventArgs e)
    {
        Message.Text = "";
        _step = SetupStep.Done;
        ShowStep();
    }

    private async void OnRetryClick(object? sender, RoutedEventArgs e)
    {
        await LoadRelease();
    }

    private async void OnNextClick(object? sender, RoutedEventArgs e)
    {
        if (_step == SetupStep.Done)
        {
            Closed?.Invoke(this, EventArgs.Empty);
            return;
        }

        bool isInstalled = SetupService.GetNextStep(_chosenRelease) > _step;
        if (_step == SetupStep.Nightclash && !isInstalled)
        {
            ModRelease release = _release!;
            isInstalled = await Install("Installing Nightclash", progress => SetupService.InstallMod(release, progress));
        }
        if (_step == SetupStep.Save && !isInstalled)
        {
            isInstalled = await Install("Copying your save", _ => SaveService.ImportSteamSave());
            await LoadSaves();
        }
        if (isInstalled)
        {
            Message.Text = "";
            _step++;
        }
        ShowStep();
    }

    private void OnBackClick(object? sender, RoutedEventArgs e)
    {
        Message.Text = "";
        _step--;
        ShowStep();
    }

    private void OnCloseClick(object? sender, RoutedEventArgs e)
    {
        Closed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// Runs one install with the buttons off and its progress on screen. False when it failed: the message says why.
    /// </summary>
    private async Task<bool> Install(string title, Func<IProgress<double>, Task<string?>> install)
    {
        _isInstalling = true;
        Message.Classes.Set("bad", false);
        Message.Text = title;
        Progress.Value = 0;
        Progress.IsVisible = true;
        ShowStep();

        string? problem = await install(new Progress<double>(value => Progress.Value = value));

        _isInstalling = false;
        Progress.IsVisible = false;
        Message.Classes.Set("bad", problem != null);
        Message.Text = problem ?? "";
        ShowStep();
        return problem == null;
    }
}
