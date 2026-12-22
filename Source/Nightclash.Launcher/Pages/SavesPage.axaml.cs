using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Nightclash.Launcher.Models;
using Nightclash.Launcher.Services;

namespace Nightclash.Launcher.Pages;

/// <summary>
/// The save manager: the characters of the mod's save and the ways to add to it or replace it.
/// </summary>
public partial class SavesPage : UserControl
{
    private Window? _window;
    private SaveCharacter? _renamedCharacter;
    private Func<Task<string?>>? _replaceSave;
    private bool _isWorking;

    public SavesPage()
    {
        InitializeComponent();
        NameInput.MaxLength = SaveService.LongestName;
        ShowActions();
    }

    /// <summary>
    /// Shows the saves now, and again every time the player comes back to the launcher: the game changes them.
    /// </summary>
    protected override async void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _window = TopLevel.GetTopLevel(this) as Window;
        if (_window != null)
        {
            _window.Activated += OnWindowActivated;
        }
        await ShowSaves();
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

    private async void OnWindowActivated(object? sender, EventArgs e)
    {
        if (!_isWorking)
        {
            await ShowSaves();
        }
    }

    private async Task ShowSaves()
    {
        SaveOverview saves = await Task.Run(SaveService.GetSaves);
        AccountText.Text = saves.Account != null ? $"Steam account: {saves.Account.Name}" : "";
        ProblemText.Text = saves.Problem;
        CharacterList.ItemsSource = saves.Characters;
        SteamSaveButton.IsEnabled = saves.HasSteamSave;
        ActionPanel.IsEnabled = saves.Account != null;
        FolderButton.IsVisible = SaveService.GetSaveDirectory() != null;
    }

    /// <summary>
    /// Back to the saves to pick from.
    /// </summary>
    private void ShowActions()
    {
        _renamedCharacter = null;
        _replaceSave = null;
        ShowBottomPanel(ActionPanel);
    }

    private void ShowBottomPanel(Control panel)
    {
        ActionPanel.IsVisible = panel == ActionPanel;
        RenamePanel.IsVisible = panel == RenamePanel;
        UnlockedPanel.IsVisible = panel == UnlockedPanel;
        ConfirmPanel.IsVisible = panel == ConfirmPanel;
        Message.Text = "";
    }

    private void OnRenameClick(object? sender, RoutedEventArgs e)
    {
        _renamedCharacter = (SaveCharacter)((Button)sender!).DataContext!;
        ShowBottomPanel(RenamePanel);
        NameInput.Text = _renamedCharacter.Name;
        NameInput.Focus();
        NameInput.SelectAll();
    }

    private async void OnSaveNameClick(object? sender, RoutedEventArgs e)
    {
        int slot = _renamedCharacter!.Slot;
        string name = NameInput.Text ?? "";
        await ChangeSave(() => SaveService.UpdateName(slot, name), "Name saved.");
    }

    private void OnUnlockedClick(object? sender, RoutedEventArgs e)
    {
        ShowBottomPanel(UnlockedPanel);
    }

    private void OnOpenSavePageClick(object? sender, RoutedEventArgs e)
    {
        SaveService.OpenUnlockedSavePage();
    }

    private async void OnChooseUnlockedClick(object? sender, RoutedEventArgs e)
    {
        string? path = await ChooseSaveFile(this);
        if (path != null)
        {
            await ChangeSave(() => SaveService.AddUnlockedCharacter(path), "Character added.");
        }
    }

    private void OnSteamSaveClick(object? sender, RoutedEventArgs e)
    {
        Ask("Play with a copy of your Steam save? The Steam save itself is not changed.", SaveService.ImportSteamSave);
    }

    private async void OnImportFileClick(object? sender, RoutedEventArgs e)
    {
        string? path = await ChooseSaveFile(this);
        if (path != null)
        {
            Ask($"Play with {Path.GetFileName(path)}?", () => SaveService.ImportSave(path));
        }
    }

    /// <summary>
    /// Asks the player for a save file, starting in their Downloads. Null when they close the window.
    /// </summary>
    public static async Task<string?> ChooseSaveFile(Visual page)
    {
        IStorageProvider storage = TopLevel.GetTopLevel(page)!.StorageProvider;
        IReadOnlyList<IStorageFile> files = await storage.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Choose a Nightreign save",
            SuggestedStartLocation = await storage.TryGetWellKnownFolderAsync(WellKnownFolder.Downloads),
            FileTypeFilter = [new FilePickerFileType("Nightreign save") { Patterns = ["*.sl2", "*.co2", "*.bak", "*.rar", "*.zip", "*.7z"] }],
        });
        return files.FirstOrDefault()?.TryGetLocalPath();
    }

    private void Ask(string question, Func<Task<string?>> replaceSave)
    {
        ShowBottomPanel(ConfirmPanel);
        ConfirmText.Text = question + " Your current Nightclash save will be lost.";
        _replaceSave = replaceSave;
    }

    private async void OnConfirmClick(object? sender, RoutedEventArgs e)
    {
        await ChangeSave(_replaceSave!, "Save replaced.");
    }

    private void OnCancelClick(object? sender, RoutedEventArgs e)
    {
        ShowActions();
    }

    private void OnOpenFolderClick(object? sender, RoutedEventArgs e)
    {
        string? directory = SaveService.GetSaveDirectory();
        if (directory != null)
        {
            Process.Start(new ProcessStartInfo(directory) { UseShellExecute = true });
        }
    }

    /// <summary>
    /// Runs one change with the page off. When it fails, the player stays where they were and the message says why.
    /// </summary>
    private async Task ChangeSave(Func<Task<string?>> change, string doneText)
    {
        _isWorking = true;
        IsEnabled = false;
        string? problem = await change();
        await ShowSaves();
        IsEnabled = true;
        _isWorking = false;

        if (problem == null)
        {
            ShowActions();
        }
        Message.Classes.Set("bad", problem != null);
        Message.Text = problem ?? doneText;
    }
}
