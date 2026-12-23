using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Nightclash.Launcher.Pages;
using Nightclash.Launcher.Services;
using Nightclash.Shared.Models;

namespace Nightclash.Launcher;

/// <summary>
/// The launcher's frame: the animated background, the title bar with the player's account, and the page on screen.
/// </summary>
public partial class MainWindow : Window
{
    private PlayerAccount? _player;

    public MainWindow()
    {
        InitializeComponent();
        if (SignInService.NeedsSignIn())
        {
            ShowSignInPage();
        }
        else
        {
            ShowMainPage();
        }
    }

    protected override async void OnOpened(EventArgs e)
    {
        base.OnOpened(e);
        UpdateBackdrop();
        if (SignInService.NeedsSignIn())
        {
            return;
        }

        _player = await SignInService.GetPlayer();
        if (SignInService.NeedsSignIn())
        {
            ShowSignInPage(); // the sign-in was too old
        }
        else
        {
            ShowTitleBar();
        }
    }

    private void ShowSignInPage()
    {
        SignInPage page = new();
        page.SignedIn += (_, player) =>
        {
            _player = player;
            ShowMainPage();
        };
        ShowPage(page);
    }

    private void ShowMainPage()
    {
        MainPage page = new();
        page.SetupRequested += (_, release) => ShowSetupPage(release);
        page.StartingChanged += (_, isStarting) => ShowTitleBar(isStarting);
        ShowPage(page);
    }

    private void ShowSetupPage(ModRelease? release)
    {
        SetupPage page = new(release);
        page.Closed += (_, _) => ShowMainPage();
        ShowPage(page);
    }

    private void ShowPage(UserControl page)
    {
        PageHost.Content = page;
        ShowTitleBar();
        HomeButton.Classes.Set("on", page is MainPage);
        SavesButton.Classes.Set("on", page is SavesPage);
        LoadoutsButton.Classes.Set("on", page is LoadoutsPage);
        SettingsButton.Classes.Set("on", page is SettingsPage);
    }

    private void OnHomeClick(object? sender, RoutedEventArgs e)
    {
        ShowMainPage();
    }

    private void OnSavesClick(object? sender, RoutedEventArgs e)
    {
        ShowPage(new SavesPage());
    }

    private void OnLoadoutsClick(object? sender, RoutedEventArgs e)
    {
        ShowPage(new LoadoutsPage());
    }

    private void OnSettingsClick(object? sender, RoutedEventArgs e)
    {
        SettingsPage page = new();
        page.BackgroundChanged += (_, _) => UpdateBackdrop();
        ShowPage(page);
    }

    private void UpdateBackdrop()
    {
        if (SettingsService.IsBackgroundAnimated())
        {
            Backdrop.Play();
        }
        else
        {
            Backdrop.Stop();
        }
    }

    /// <summary>
    /// The menu and the account only show where the player may walk away: not before the sign-in, during the setup (it has its own way
    /// out) or while the game starts.
    /// </summary>
    private void ShowTitleBar(bool isStarting = false)
    {
        bool canLeave = !isStarting && PageHost.Content is not (SignInPage or SetupPage);
        NavPanel.IsVisible = canLeave;
        AccountPanel.IsVisible = canLeave && _player != null;
        AccountText.Text = _player?.Name ?? "Signed in";
    }

    private async void OnSignOutClick(object? sender, RoutedEventArgs e)
    {
        _player = null;
        ShowSignInPage();
        await SignInService.SignOut();
    }

    private void OnTitleBarPressed(object? sender, PointerPressedEventArgs e)
    {
        if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            BeginMoveDrag(e);
        }
    }

    private void OnMinimizeClick(object? sender, RoutedEventArgs e)
    {
        WindowState = WindowState.Minimized;
    }

    private void OnCloseClick(object? sender, RoutedEventArgs e)
    {
        Close();
    }
}
