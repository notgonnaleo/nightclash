using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Nightclash.Launcher.Pages;
using Nightclash.Launcher.Repositories;
using Nightclash.Launcher.Services;
using Nightclash.Shared.Models;

namespace Nightclash.Launcher;

/// <summary>
/// The launcher's frame: the animated background, the title bar with the player's account, and the page on screen.
/// </summary>
public partial class MainWindow : Window
{
    private PlayerAccount? _player;
    private TrayIcon? _trayIcon;
    private bool _hasOpened;
    private bool _isStarting;
    private bool _isWaitingForGame;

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
        if (_hasOpened)
        {
            return; // back from the system tray
        }
        _hasOpened = true;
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
            await UpdateLauncherAndSendLogs();
        }
    }

    /// <summary>
    /// What the launcher does by itself once it knows the player.
    /// </summary>
    private async Task UpdateLauncherAndSendLogs()
    {
        await UpdateLauncher();

        // Not visible: it is closing and the new launcher sends the logs, or the game started and they go when it closes.
        if (IsVisible)
        {
            await SendLogs();
        }
    }

    private async Task SendLogs()
    {
        if (_player != null)
        {
            await LogService.SendCrashes(_player.SteamId);
            await LogService.SendNewLogs(_player.SteamId);
        }
    }

    /// <summary>
    /// Stays in the system tray while the player is in the game, and sends the logs once the game closes. Then the launcher closes too,
    /// unless the player opened it again.
    /// </summary>
    private async Task WaitForGame()
    {
        _isStarting = false;
        HideToTray();
        ShowMainPage();
        if (_isWaitingForGame)
        {
            return;
        }

        _isWaitingForGame = true;
        await PlayService.WaitForGameToClose();
        _isWaitingForGame = false;

        if (IsVisible)
        {
            UpdateTrayIcon(false);
            if (PageHost.Content is MainPage)
            {
                ShowMainPage(); // the game can be started again
            }
        }
        _player ??= await SignInService.GetPlayer(); // our server did not answer when the launcher opened
        await SendLogs();

        // Waiting again: the player started another game in the meantime.
        if (!IsVisible && !_isWaitingForGame)
        {
            Close();
        }
    }

    private void HideToTray()
    {
        UpdateTrayIcon(true);
        Backdrop.Stop();
        Hide();
    }

    private void ShowFromTray()
    {
        Show();
        Activate();
        UpdateTrayIcon(_isWaitingForGame);
    }

    /// <summary>
    /// The icon next to the clock: a click opens the launcher.
    /// </summary>
    private void UpdateTrayIcon(bool isVisible)
    {
        if (_trayIcon == null)
        {
            NativeMenuItem open = new("Open");
            open.Click += OnTrayOpenClick;
            NativeMenuItem exit = new("Exit");
            exit.Click += OnTrayExitClick;
            _trayIcon = new TrayIcon { Icon = Icon, ToolTipText = "Nightclash", Menu = new NativeMenu { open, exit } };
            _trayIcon.Clicked += OnTrayOpenClick;
            TrayIcon.SetIcons(Application.Current!, [_trayIcon]); // Windows only shows an icon the application has
        }
        _trayIcon.IsVisible = isVisible;
    }

    private void OnTrayOpenClick(object? sender, EventArgs e)
    {
        ShowFromTray();
    }

    private void OnTrayExitClick(object? sender, EventArgs e)
    {
        Close();
    }

    /// <summary>
    /// Changes to the version of the launcher this player should have. When it does not work the launcher goes on as it is.
    /// </summary>
    private async Task UpdateLauncher()
    {
        if (!LauncherUpdateRepository.IsAfterUpdate())
        {
            LauncherRelease? release = LauncherUpdateService.GetUpdate(await LauncherUpdateService.GetReleases());

            // Only from the home page: never in the middle of a setup, or while the game starts or is open.
            if (release != null && PageHost.Content is MainPage && !_isStarting && !_isWaitingForGame)
            {
                string? problem = await InstallUpdate(release);
                if (problem != null)
                {
                    ShowMainPage();
                }
                return;
            }
        }
        await Task.Run(LauncherUpdateRepository.RemoveUpdateFiles);
    }

    /// <summary>
    /// Null when it worked: this launcher closes and the new one opens.
    /// </summary>
    private async Task<string?> InstallUpdate(LauncherRelease release)
    {
        UpdatePage page = new();
        ShowPage(page);
        string? problem = await page.InstallUpdate(release);
        if (problem == null)
        {
            Close();
        }
        return problem;
    }

    private void ShowSignInPage()
    {
        SignInPage page = new();
        page.SignedIn += async (_, player) =>
        {
            _player = player;
            ShowMainPage();
            await UpdateLauncherAndSendLogs(); // only now our server can tell whether they have beta access
        };
        ShowPage(page);
    }

    private void ShowMainPage()
    {
        MainPage page = new();
        page.SetupRequested += (_, release) => ShowSetupPage(release);
        page.StartingChanged += (_, isStarting) =>
        {
            _isStarting = isStarting;
            ShowTitleBar();
        };
        page.GameStarted += async (_, _) => await WaitForGame();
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
        ShowSettingsPage(null);
    }

    private void ShowSettingsPage(string? problem)
    {
        SettingsPage page = new(problem);
        page.BackgroundChanged += (_, _) => UpdateBackdrop();
        page.LauncherUpdateRequested += async (_, release) =>
        {
            string? updateProblem = await InstallUpdate(release);
            if (updateProblem != null)
            {
                ShowSettingsPage(updateProblem);
            }
        };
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
    /// out), while the launcher updates or while the game starts.
    /// </summary>
    private void ShowTitleBar()
    {
        bool canLeave = !_isStarting && PageHost.Content is not (SignInPage or SetupPage or UpdatePage);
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

    /// <summary>
    /// While the game is open it goes back to the system tray, to send the logs later. Exit in the tray's menu really closes it.
    /// </summary>
    private void OnCloseClick(object? sender, RoutedEventArgs e)
    {
        if (_isWaitingForGame)
        {
            HideToTray();
        }
        else
        {
            Close();
        }
    }
}
