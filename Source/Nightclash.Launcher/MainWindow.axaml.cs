using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Nightclash.Launcher.Pages;
using Nightclash.Launcher.Services;
using Nightclash.Shared.Models;

namespace Nightclash.Launcher;

/// <summary>
/// The launcher's frame: the animated background, the title bar with the player's sign-in, and the page on screen.
/// </summary>
public partial class MainWindow : Window
{
    private PlayerAccount? _player;
    private CancellationTokenSource? _signIn;

    public MainWindow()
    {
        InitializeComponent();
        ShowMainPage();
        AccountPanel.IsVisible = false;
    }

    protected override async void OnOpened(EventArgs e)
    {
        base.OnOpened(e);
        UpdateBackdrop();
        if (NightclashApiService.IsOn)
        {
            _player = await SignInService.GetPlayer();
            ShowAccount();
        }
    }

    protected override void OnClosed(EventArgs e)
    {
        base.OnClosed(e);
        _signIn?.Cancel();
    }

    private void ShowMainPage()
    {
        MainPage page = new();
        page.SetupRequested += (_, release) => ShowSetupPage(release);
        page.StartingChanged += (_, isStarting) => NavPanel.IsVisible = !isStarting;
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
        // The setup has its own way out, and nobody should walk away from a running install.
        NavPanel.IsVisible = page is not SetupPage;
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

    private void ShowAccount(string message = "")
    {
        AccountPanel.IsVisible = true;
        if (_signIn != null)
        {
            AccountText.Text = "Finish signing in on Steam's page";
            AccountButton.Content = "CANCEL";
        }
        else if (_player != null)
        {
            AccountText.Text = _player.Name ?? "Signed in";
            AccountButton.Content = "SIGN OUT";
        }
        else
        {
            AccountText.Text = message;
            AccountButton.Content = "SIGN IN WITH STEAM";
        }
    }

    /// <summary>
    /// One button for the three moments: sign in, give up while Steam's page is open, sign out.
    /// </summary>
    private async void OnAccountClick(object? sender, RoutedEventArgs e)
    {
        if (_signIn != null)
        {
            _signIn.Cancel();
        }
        else if (_player != null)
        {
            _player = null;
            ShowAccount();
            await SignInService.SignOut();
            await LoadVersions();
        }
        else
        {
            await SignIn();
        }
    }

    private async Task SignIn()
    {
        TimeSpan longestWait = TimeSpan.FromMinutes(5);

        using CancellationTokenSource signIn = new(longestWait);
        _signIn = signIn;
        ShowAccount();
        _player = await SignInService.SignIn(signIn.Token);
        _signIn = null;

        bool wasGivenUp = signIn.IsCancellationRequested;
        ShowAccount(_player == null && !wasGivenUp ? "The sign-in did not work. Try again." : "");
        if (!wasGivenUp)
        {
            Activate();
        }
        if (_player != null)
        {
            await LoadVersions();
        }
    }

    private async Task LoadVersions()
    {
        if (PageHost.Content is MainPage page)
        {
            await page.LoadVersions();
        }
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
