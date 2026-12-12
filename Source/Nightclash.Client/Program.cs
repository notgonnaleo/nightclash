using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Controls.Documents;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Templates;
using Avalonia.Data;
using Avalonia.Platform;
using Avalonia.Platform.Storage;
using System.Text.Json;
using Avalonia.Themes.Fluent;
using Avalonia.Threading;
using System.Diagnostics;

namespace Nightclash;

internal static class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        if (ClientUpdater.RunHelper(args)) return;
        ClientUpdater.ScheduleCleanup(args);
        AppBuilder.Configure<App>().UsePlatformDetect().StartWithClassicDesktopLifetime(args);
    }
}

public class App : Application
{
    public override void Initialize() => Styles.Add(new FluentTheme());
    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
            desktop.MainWindow = new LauncherWindow();
        base.OnFrameworkInitializationCompleted();
    }
}

public partial class LauncherWindow : Window
{
    private static readonly IBrush Gold = Brush.Parse("#D6B878");
    private static readonly IBrush Text = Brush.Parse("#E9E4D8");
    private static readonly IBrush Muted = Brush.Parse("#A8A298");
    private static readonly IBrush Faint = Brush.Parse("#858177");
    private static readonly IBrush BorderColor = Brush.Parse("#3A382F");
    private static readonly FontFamily Display = new("avares://Nightclash.Client/CormorantGaramond.ttf#Cormorant Garamond");
    private static readonly FontFamily Body = new("avares://Nightclash.Client/DMSans.ttf#DM Sans");
    private readonly Grid root = new();
    private readonly Grid scene = new();
    private string? gameDirectory;
    private ReleaseManifest? release;
    private bool installing;
    private string? clientUpdateError;
    private string? releaseVersion;
    private string? releaseNotes;
    private string? releaseError;
    private bool? gameHashMatches;
    private bool? coopHashMatches;
    private int hashCheckGeneration;
    private int selectedTab;
    private int setupStep;
    private readonly TextBlock installationStatus = new();
    private readonly TextBlock installationDetail = new() { FontSize = 11.5, Foreground = Faint, Margin = new Thickness(18, 0, 0, 0) };
    private readonly ProgressBar dockProgress = new() { Height = 3, Minimum = 0, Maximum = 100, IsVisible = false, Margin = new Thickness(18, 6, 0, 0), Foreground = Gold, Background = Brush.Parse("#25251F") };
    private ProgressBar? wizardProgress;
    private TextBlock? wizardProgressText;
    private readonly Button playButton = FlatButton("P L A Y", 30, Faint);
    private readonly string settingsFile = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Nightclash", "launcher.json");
    private readonly Grid overlay = new() { IsVisible = false };
    private bool settingsOpen;
    private bool setupOpen;
    private bool coopReleaseRequested;
    private CoopRelease? coopRelease;
    private TaskCompletionSource<bool>? pendingSaveConfirmation;
    private readonly ContentControl tabContent = new();
    private readonly List<Button> tabButtons = new();
    private readonly List<Border> tabIndicators = new();
    private readonly TextBlock roomChip = Label("◆  ONLINE MATCHMAKING", 10, Text);
    private readonly Border gameVersionChip = Chip("");

    public LauncherWindow()
    {
        Title = "Nightclash";
        Width = 1120; Height = 680;
        CanResize = false;
        WindowDecorations = Avalonia.Controls.WindowDecorations.None;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Background = Brushes.Transparent;
        TransparencyLevelHint = [WindowTransparencyLevel.Transparent];
        Icon = new WindowIcon(AssetLoader.Open(new Uri("avares://Nightclash.Client/icon.ico")));
        FontFamily = Body;
        RequestedThemeVariant = Avalonia.Styling.ThemeVariant.Dark;
        ClipToBounds = true;
        root.Clip = new RectangleGeometry { Rect = new Rect(0, 0, 1120, 680), RadiusX = 8, RadiusY = 8 };
        Content = root;
        root.Children.Add(scene);
        scene.Children.Add(new NightBackdrop());
        try { if (File.Exists(settingsFile)) gameDirectory = JsonSerializer.Deserialize<string>(File.ReadAllText(settingsFile)); } catch (Exception) { gameDirectory = null; }
        gameDirectory = LauncherService.NormalizeGameFolder(gameDirectory) ?? LauncherService.DetectGameFolder();
        Activated += (_, _) => { if (!installing) RefreshStatus(); };

        var layout = new Grid { RowDefinitions = new RowDefinitions("44,*,112") };
        scene.Children.Add(layout);
        var header = new Grid { Background = Brushes.Transparent, ColumnDefinitions = new ColumnDefinitions("*,Auto"), Margin = new Thickness(18, 0, 8, 0), Height = 44, VerticalAlignment = VerticalAlignment.Top };
        header.PointerPressed += (_, e) => { if (e.GetCurrentPoint(header).Properties.IsLeftButtonPressed) BeginMoveDrag(e); };
        var brand = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 11, VerticalAlignment = VerticalAlignment.Center };
        brand.Children.Add(new Image { Width = 22, Height = 22, Source = new Bitmap(AssetLoader.Open(new Uri("avares://Nightclash.Client/crest.png"))) });
        var brandName = new TextBlock { FontSize = 10.5, FontWeight = FontWeight.SemiBold, LetterSpacing = 2.1, VerticalAlignment = VerticalAlignment.Center };
        brandName.Inlines = new InlineCollection
        {
            new Run("NIGHT") { Foreground = Text },
            new Run("CLASH") { Foreground = Gold, FontWeight = FontWeight.Bold }
        };
        brand.Children.Add(brandName);
        brand.Children.Add(Label("│", 12, Faint));
        brand.Children.Add(Label("LAUNCHER", 10, Faint));
        header.Children.Add(brand);
        var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 2, VerticalAlignment = VerticalAlignment.Center };
        var settings = IconButton("");
        settings.Content = new Avalonia.Controls.Shapes.Path
        {
            Width = 16, Height = 16, Stretch = Stretch.Uniform, Stroke = Muted, StrokeThickness = 1.6,
            Data = Geometry.Parse("M12 15.5a3.5 3.5 0 1 0 0-7 3.5 3.5 0 0 0 0 7Z M19.4 15a1.7 1.7 0 0 0 .3 1.8l.1.1a2 2 0 1 1-2.8 2.8l-.1-.1a1.7 1.7 0 0 0-1.8-.3 1.7 1.7 0 0 0-1 1.5V21a2 2 0 1 1-4 0v-.1a1.7 1.7 0 0 0-1.1-1.5 1.7 1.7 0 0 0-1.8.3l-.1.1a2 2 0 1 1-2.8-2.8l.1-.1a1.7 1.7 0 0 0 .3-1.8 1.7 1.7 0 0 0-1.5-1H3a2 2 0 1 1 0-4h.1a1.7 1.7 0 0 0 1.5-1.1 1.7 1.7 0 0 0-.3-1.8l-.1-.1a2 2 0 1 1 2.8-2.8l.1.1a1.7 1.7 0 0 0 1.8.3H9a1.7 1.7 0 0 0 1-1.5V3a2 2 0 1 1 4 0v.1a1.7 1.7 0 0 0 1 1.5 1.7 1.7 0 0 0 1.8-.3l.1-.1a2 2 0 1 1 2.8 2.8l-.1.1a1.7 1.7 0 0 0-.3 1.8V9a1.7 1.7 0 0 0 1.5 1H21a2 2 0 1 1 0 4h-.1a1.7 1.7 0 0 0-1.5 1Z")
        };
        settings.Click += (_, _) => { if (settingsOpen) HideOverlay(); else ShowSettings(); }; actions.Children.Add(settings);
        actions.Children.Add(Label("│", 14, BorderColor));
        var minimize = IconButton("−"); minimize.Click += (_, _) => WindowState = WindowState.Minimized; actions.Children.Add(minimize);
        var close = IconButton("×"); close.Click += (_, _) => Close(); actions.Children.Add(close);
        Grid.SetColumn(actions, 1); header.Children.Add(actions); root.Children.Add(header);

        var home = new Grid { ColumnDefinitions = new ColumnDefinitions("*,360"), ColumnSpacing = 40, Margin = new Thickness(64, 26, 40, 0) };
        Grid.SetRow(home, 1); layout.Children.Add(home);
        var hero = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 0, 20) };
        hero.Children.Add(Label("━━   P L A Y E R  V E R S U S  P L A Y E R  ·  E L D E N  R I N G  N I G H T R E I G N", 9, Gold, weight: FontWeight.SemiBold));
        hero.Children.Add(new TextBlock { Text = "NIGHTCLASH", FontFamily = Display, FontSize = 104, FontWeight = FontWeight.Medium, Foreground = Text, LetterSpacing = -4, Margin = new Thickness(0, 10, 0, -8) });
        hero.Children.Add(new TextBlock { Text = "Hunt each other.", FontFamily = Display, FontStyle = FontStyle.Italic, FontSize = 60, Foreground = Gold });
        hero.Children.Add(new TextBlock { Text = "Turn your blade on other Nightfarers. Nightclash brings player-versus-player combat to the game: find rivals, fight them, and prove who is the strongest.", Foreground = Brush.Parse("#C4C0B7"), FontSize = 14, TextWrapping = TextWrapping.Wrap, MaxWidth = 440, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 22, 0, 0), LineHeight = 25 });
        var chips = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Margin = new Thickness(0, 26, 0, 0) };
        chips.Children.Add(Chip("◆  PLAYER VERSUS PLAYER"));
        chips.Children.Add(new Border { BorderBrush = BorderColor, BorderThickness = new Thickness(1), Background = Brush.Parse("#99111317"), Padding = new Thickness(11, 5), Child = roomChip });
        gameVersionChip.IsVisible = false; chips.Children.Add(gameVersionChip);
        hero.Children.Add(chips);
        RefreshRoomChip();
        home.Children.Add(hero);

        var panel = new Border { CornerRadius = new CornerRadius(3), ClipToBounds = true, Height = 420, VerticalAlignment = VerticalAlignment.Center, Background = Brush.Parse("#E61A1D22"), BorderBrush = BorderColor, BorderThickness = new Thickness(1) };
        var panelGrid = new Grid { RowDefinitions = new RowDefinitions("2,47,*") };
        panelGrid.Children.Add(new Border { Background = new LinearGradientBrush { StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative), EndPoint = new RelativePoint(1, 0, RelativeUnit.Relative), GradientStops = new GradientStops { new(Colors.Transparent, 0), new(Color.Parse("#D6B878"), 0.5), new(Colors.Transparent, 1) } } });
        var tabs = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(6, 0) };
        string[] names = ["PATCH NOTES", "INSTALL", "PRIVATE ROOM"];
        double[] widths = [119, 80, 141];
        for (int i = 0; i < names.Length; i++)
        {
            var index = i;
            var label = new TextBlock { Text = names[i], FontSize = 10.5, LetterSpacing = 1.4, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center };
            var tab = FlatButton("", 10.5, Faint);
            tab.Content = label;
            tab.Width = widths[i]; tab.Height = 46; tab.Padding = new Thickness(0); tab.CornerRadius = new CornerRadius(0);
            tab.Click += (_, _) => SelectTab(index);
            var indicator = new Border { Height = 1, VerticalAlignment = VerticalAlignment.Bottom, IsHitTestVisible = false };
            var item = new Grid(); item.Children.Add(tab); item.Children.Add(indicator);
            tabs.Children.Add(item); tabButtons.Add(tab); tabIndicators.Add(indicator);
        }
        var tabBar = new Border { BorderBrush = BorderColor, BorderThickness = new Thickness(0, 0, 0, 1), Child = tabs };
        Grid.SetRow(tabBar, 1); panelGrid.Children.Add(tabBar);
        Grid.SetRow(tabContent, 2); panelGrid.Children.Add(tabContent);
        panel.Child = panelGrid; Grid.SetColumn(panel, 1); home.Children.Add(panel);
        SelectTab(0);
        Opened += async (_, _) =>
        {
            await LoadRelease();
            bool gameRunning = Process.GetProcessesByName("nightreign").Length > 0;
            if (!gameRunning && !Environment.GetCommandLineArgs().Contains("--skip-auto-update") && release is not null && ClientUpdater.IsSupported(release.Client))
            {
                if (await UpdateClient()) { Close(); return; }
            }
            if (!gameRunning && !Environment.GetCommandLineArgs().Contains("--skip-auto-update") && gameDirectory is not null && release is not null && LauncherService.LaunchBlockReason(gameDirectory, releaseVersion) == "Nightclash needs an update.")
                await InstallRelease();
            if (Environment.GetCommandLineArgs().Contains("--nightclash-update-failed"))
            {
                clientUpdateError = "The launcher update could not be applied. See " + Environment.ProcessPath + ".update-error.log";
                installationStatus.Text = "◆  " + clientUpdateError;
                if (selectedTab == 1) SelectTab(1);
            }
            if (LauncherService.MissingFiles(gameDirectory).Count > 0 && !overlay.IsVisible) ShowSetup();
        };

        var dock = new Border { Background = Brush.Parse("#E80C0D10"), BorderBrush = Brush.Parse("#B33A382F"), BorderThickness = new Thickness(0, 1, 0, 0) };
        var dockGrid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,248"), Margin = new Thickness(64, 0, 40, 0) };
        var dockStatus = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Spacing = 4 };
        installationStatus.FontSize = 13.5; installationStatus.Foreground = Text;
        dockStatus.Children.Add(installationStatus);
        dockStatus.Children.Add(installationDetail);
        dockStatus.Children.Add(dockProgress);
        dockGrid.Children.Add(dockStatus);
        var play = playButton; play.Width = 248; play.FontFamily = Display; play.FontWeight = FontWeight.SemiBold;
        play.Background = Brush.Parse("#33332F"); play.Height = 64; play.IsEnabled = false; play.HorizontalContentAlignment = HorizontalAlignment.Center;
        play.Padding = new Thickness(0);
        play.Template = new FuncControlTemplate<Button>((control, _) =>
        {
            var frame = new Border { Clip = Geometry.Parse("M14,0 L248,0 L248,50 L234,64 L0,64 L0,14 Z") };
            frame.Bind(Border.BackgroundProperty, new Binding(nameof(Button.Background)) { Source = control });
            var inner = new Border { Margin = new Thickness(4), BorderBrush = Brush.Parse("#60171611"), BorderThickness = new Thickness(1),
                Clip = Geometry.Parse("M10,0 L240,0 L240,46 L230,56 L0,56 L0,10 Z"),
                Child = new ContentPresenter { Content = control.Content, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } };
            ((ContentPresenter)inner.Child).Bind(ContentPresenter.ContentProperty, new Binding(nameof(Button.Content)) { Source = control });
            frame.Child = inner;
            return frame;
        });
        play.Click += async (_, _) =>
        {
            if (gameDirectory is null || !CoopInstalled()) { ShowSetup(); return; }
            if (LauncherService.MissingFiles(gameDirectory).Count > 0) { await InstallRelease(); return; }
            if (LauncherService.LaunchBlockReason(gameDirectory, releaseVersion) == "Nightclash needs an update.") { await InstallRelease(); return; }
            if (LauncherService.LaunchBlockReason(gameDirectory, releaseVersion) == "Could not check the latest release.") { await LoadRelease(); return; }
            if (gameDirectory is null) return;
            play.IsEnabled = false;
            try
            {
                ulong account = PlayerSaves.ActiveAccount() ?? throw new InvalidOperationException("Start Steam and sign in first.");
                PlayerSaves.Setup(gameDirectory, account, false);
                if (PlayerSaves.ActiveAccount() != account) throw new InvalidOperationException("The Steam account changed. Sign in again before playing.");
                await LauncherService.LaunchAsync(gameDirectory, releaseVersion);
                Close();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or System.ComponentModel.Win32Exception)
            { RefreshStatus(); installationStatus.Text = "◆  " + ex.Message; }
        };
        Grid.SetColumn(play, 1); dockGrid.Children.Add(play); dock.Child = dockGrid;
        RefreshStatus();
        Grid.SetRow(dock, 2); layout.Children.Add(dock);
        root.Children.Add(new Border { BorderBrush = Brush.Parse("#23221D"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8), IsHitTestVisible = false });
        root.Children.Add(overlay);
    }

    private void SelectTab(int index)
    {
        selectedTab = index;
        for (int i = 0; i < tabButtons.Count; i++)
        {
            tabButtons[i].Foreground = i == index ? Gold : Faint;
            tabIndicators[i].Background = i == index ? Gold : Brushes.Transparent;
        }
        var content = new StackPanel { Margin = new Thickness(20, 18), Spacing = 14 };
        if (index == 0)
        {
            var heading = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
            heading.Children.Add(new TextBlock { Text = releaseVersion is null ? "—" : "v" + releaseVersion, FontFamily = Display, FontSize = 26, FontWeight = FontWeight.SemiBold, Foreground = Text });
            var date = Label(release?.Published ?? "", 11, Faint); Grid.SetColumn(date, 1); heading.Children.Add(date);
            content.Children.Add(heading);
            content.Children.Add(Label(releaseNotes ?? releaseError ?? "Looking for the latest release…", 13, Muted));
        }
        else if (index == 1)
        {
            bool gameFound = gameDirectory is not null && LauncherService.NormalizeGameFolder(gameDirectory) is not null;
            bool coopFound = CoopInstalled();
            var missing = LauncherService.MissingFiles(gameDirectory);
            content.Children.Add(CheckRow("ELDEN RING NIGHTREIGN", gameFound ? gameDirectory! + (gameHashMatches == false ? " · A different game version than this release was built for" : "") : "Not found", gameFound && gameHashMatches != false));
            content.Children.Add(CheckRow("Seamless Co-op", coopFound ? coopHashMatches == false ? "Installed, but differs from the version this release needs" : "Installed" + (release is null ? "" : " · v" + release.CoopVersion) : "Not installed", coopFound && coopHashMatches != false));
            content.Children.Add(CheckRow("Nightclash", missing.Count == 0 ? "Installed" : gameFound ? "Not installed or incomplete" : "Not installed", missing.Count == 0));
            if (ClientUpdater.IsSupported(release?.Client))
            {
                content.Children.Add(CheckRow("New launcher available", clientUpdateError ?? "A launcher update is available.", false));
                var retryUpdate = ActionButton("UPDATE LAUNCHER", true); retryUpdate.IsEnabled = !installing && Process.GetProcessesByName("nightreign").Length == 0;
                retryUpdate.Click += async (_, _) => { if (await UpdateClient()) Close(); else SelectTab(1); };
                content.Children.Add(retryUpdate);
            }
            var foreign = LauncherService.FindForeignFiles(gameDirectory);
            if (foreign.Count > 0) content.Children.Add(CheckRow("Files from another tool in the game folder", string.Join(", ", foreign) + " may interfere with matches.", false));
            var setup = FlatButton("RUN SETUP AGAIN", 10, Muted); setup.HorizontalAlignment = HorizontalAlignment.Left;
            setup.Click += (_, _) => ShowSetup(); content.Children.Add(setup);
        }
        else
        {
            var roomState = Label("◆  Public matchmaking: you meet anyone who is searching.", 13, Text);
            content.Children.Add(new Border { Background = Brush.Parse("#99090A0C"), BorderBrush = BorderColor, BorderThickness = new Thickness(1), Padding = new Thickness(14, 12), Child = roomState });
            content.Children.Add(Label("Play only with your friends: everyone saves the same code here, then picks the card and presses Commence as usual. You only meet players with this code, never the public queue.", 13, Text));
            var row = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 10 };
            var roomPath = gameDirectory is null ? null : Path.Combine(gameDirectory, "NightreignPvP", "nrpvp.toml");
            string roomCode = "";
            try { if (roomPath is not null && File.Exists(roomPath)) roomCode = PrivateRoom.Read(File.ReadAllText(roomPath)); } catch (IOException) { }
            if (roomCode.Length > 0) roomState.Text = "◆  Private room " + roomCode + ": you meet only players with this code.";
            var roomInput = new TextBox { PlaceholderText = "e.g. night-owls", MaxLength = 32, Text = roomCode };
            row.Children.Add(roomInput);
            var save = FlatButton("SAVE", 11, Brush.Parse("#171611")); save.Background = Gold; save.IsEnabled = !installing && Process.GetProcessesByName("nightreign").Length == 0 && roomPath is not null && File.Exists(roomPath); Grid.SetColumn(save, 1); row.Children.Add(save);
            var roomMessage = Label("", 12, Faint);
            var clear = FlatButton("BACK TO PUBLIC MATCHMAKING", 10, Muted);
            clear.HorizontalAlignment = HorizontalAlignment.Left;
            clear.IsVisible = roomCode.Length > 0;
            clear.IsEnabled = save.IsEnabled;
            save.Click += (_, _) =>
            {
                try
                {
                    if (Process.GetProcessesByName("nightreign").Length > 0) throw new InvalidOperationException("Close the game before changing the room code.");
                    if (installing) throw new InvalidOperationException("Wait for installation to finish before changing the room code.");
                    using var installLock = ReleaseInstaller.AcquireInstallLock(gameDirectory!);
                    string original = File.ReadAllText(roomPath!);
                    string updated = PrivateRoom.Write(original, roomInput.Text ?? "");
                    string temp = roomPath! + "." + Guid.NewGuid().ToString("N") + ".tmp";
                    try
                    {
                        File.WriteAllText(temp, updated);
                        if (Process.GetProcessesByName("nightreign").Length > 0 || File.ReadAllText(roomPath!) != original)
                            throw new InvalidOperationException("The game started or the settings changed. Try again.");
                        File.Move(temp, roomPath!, true);
                    }
                    finally { if (File.Exists(temp)) File.Delete(temp); }
                    string savedCode = PrivateRoom.Normalize(roomInput.Text ?? "");
                    roomState.Text = savedCode.Length == 0 ? "◆  Public matchmaking: you meet anyone who is searching." : "◆  Private room " + savedCode + ": you meet only players with this code.";
                    clear.IsVisible = savedCode.Length > 0;
                    RefreshRoomChip();
                    roomMessage.Text = "Room code saved.";
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException) { roomMessage.Text = ex.Message; }
            };
            content.Children.Add(row);
            clear.Click += (_, _) => { roomInput.Text = ""; save.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent)); if (roomMessage.Text == "Room code saved.") clear.IsVisible = false; };
            content.Children.Add(clear);
            content.Children.Add(roomMessage);
            content.Children.Add(Label("Letters, digits, - and _ (32 at most); upper or lower case does not matter. Change it while the game is closed.", 12, Faint));
        }
        tabContent.Content = new ScrollViewer { Content = content };
    }

    private void ShowSettings()
    {
        wizardProgress = null; wizardProgressText = null;
        var drawer = new StackPanel { Margin = new Thickness(26, 18), Spacing = 0 };
        var title = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        title.Children.Add(new TextBlock { Text = "Settings", FontFamily = Display, FontSize = 28, Foreground = Text });
        var close = IconButton("×"); close.Click += (_, _) => HideOverlay(); Grid.SetColumn(close, 1); title.Children.Add(close); drawer.Children.Add(title);
        var player = Section("PLAYER");
        ulong? account = PlayerSaves.ActiveAccount();
        bool canEditSave = account is not null && gameDirectory is not null && CoopInstalled() && !installing && Process.GetProcessesByName("nightreign").Length == 0;
        var playerStatus = Hint(account is null ? "Start Steam and sign in to manage your save." : "Signed-in account detected.");
        player.Children.Add(playerStatus);
        player.Children.Add(Label("SIGNED-IN STEAM ACCOUNT", 10, Gold));
        player.Children.Add(Label(account?.ToString() ?? "Not available", 12, Muted));
        var playerActions = ActionRow("REFRESH ACCOUNT", "SET UP SAVE");
        var refreshAccount = (Button)playerActions.Children[0]; refreshAccount.IsEnabled = true;
        refreshAccount.Click += (_, _) => { HideOverlay(); ShowSettings(); };
        var setupSave = (Button)playerActions.Children[1]; setupSave.IsEnabled = canEditSave;
        setupSave.Click += (_, _) => { if (RunSaveAction(() => PlayerSaves.Setup(gameDirectory!, account!.Value, false), playerStatus, "Save is ready.")) { HideOverlay(); ShowSettings(); } };
        player.Children.Add(playerActions);
        player.Children.Add(Label("CHARACTER", 10, Gold));
        var characters = new ComboBox { HorizontalAlignment = HorizontalAlignment.Stretch, Margin = new Thickness(0, 6, 0, 0) };
        if (account is not null && gameDirectory is not null)
        {
            try
            {
                foreach (var character in PlayerSaves.Read(gameDirectory, account.Value).Characters()) characters.Items.Add(character);
                if (characters.Items.Count > 0) characters.SelectedIndex = 0;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException) { playerStatus.Text = ex.Message; }
        }
        player.Children.Add(characters);
        var nameRow = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 10, Margin = new Thickness(0, 14, 0, 0) };
        var nameInput = new TextBox { PlaceholderText = "In-game name", MaxLength = 16 }; nameRow.Children.Add(nameInput);
        var saveName = ActionButton("SAVE NAME", true); saveName.IsEnabled = canEditSave && characters.Items.Count > 0;
        saveName.Click += (_, _) =>
        {
            if (characters.SelectedItem is SaveCharacter selected)
                if (RunSaveAction(() => PlayerSaves.Rename(gameDirectory!, account!.Value, selected.Slot, nameInput.Text ?? ""), playerStatus, "Name saved.")) { HideOverlay(); ShowSettings(); }
        };
        Grid.SetColumn(saveName, 1); nameRow.Children.Add(saveName); player.Children.Add(nameRow);
        player.Children.Add(Hint("Up to 16 characters. Close the game before editing. Each name change keeps a backup beside your save."));
        var replaceSave = ActionButton("USE ALL-UNLOCKED SAVE"); replaceSave.IsEnabled = canEditSave;
        replaceSave.Click += async (_, _) => { if (await ConfirmSaveReplacement("Use the all-unlocked save?") && RunSaveAction(() => PlayerSaves.Setup(gameDirectory!, account!.Value, true), playerStatus, "Save replaced.")) { HideOverlay(); ShowSettings(); } };
        player.Children.Add(replaceSave);
        player.Children.Add(Hint("Available anytime. Replaces your Seamless Co-op progress with the bundled save and backs up your current save first."));
        var importSave = ActionButton("IMPORT STEAM SAVE"); importSave.IsEnabled = canEditSave;
        importSave.Click += async (_, _) => { if (await ConfirmSaveReplacement("Import your Steam save?") && RunSaveAction(() => PlayerSaves.ImportSteam(gameDirectory!, account!.Value), playerStatus, "Steam save imported.")) { HideOverlay(); ShowSettings(); } };
        player.Children.Add(importSave);
        drawer.Children.Add(SectionBorder(player));

        var game = Section("GAME FOLDER");
        game.Children.Add(Label(gameDirectory ?? "Not found", 12.5, Muted));
        var gameActions = ActionRow("CHANGE…", "OPEN FOLDER");
        var change = (Button)gameActions.Children[0];
        change.IsEnabled = true;
        change.Click += async (_, _) => { if (await ChooseGameFolder()) { HideOverlay(); ShowSettings(); } };
        var openGame = (Button)gameActions.Children[1]; openGame.IsEnabled = gameDirectory is not null;
        openGame.Click += (_, _) => { if (gameDirectory is not null) OpenExternal(gameDirectory); };
        game.Children.Add(gameActions); drawer.Children.Add(SectionBorder(game));
        var mod = Section("NIGHTCLASH"); mod.Children.Add(Label("—", 12.5, Muted));
        var modActions = ActionRow("REINSTALL", "OPEN MOD FOLDER");
        var reinstall = (Button)modActions.Children[0]; reinstall.IsEnabled = gameDirectory is not null && release is not null && !installing && Process.GetProcessesByName("nightreign").Length == 0;
        reinstall.Click += async (_, _) => { HideOverlay(); await InstallRelease(); };
        var openMod = (Button)modActions.Children[1];
        openMod.IsEnabled = gameDirectory is not null && Directory.Exists(Path.Combine(gameDirectory, "NightreignPvP"));
        openMod.Click += (_, _) => { if (gameDirectory is not null) OpenExternal(Path.Combine(gameDirectory, "NightreignPvP")); };
        mod.Children.Add(modActions);
        mod.Children.Add(Hint("Reinstalling replaces nrpvp.toml; your old file is kept as nrpvp.toml.bak.")); drawer.Children.Add(SectionBorder(mod));
        var coop = Section("SEAMLESS CO-OP"); coop.Children.Add(Label("—", 12.5, Muted));
        var coopActions = ActionRow("INSTALL OR UPDATE…");
        var installCoop = (Button)coopActions.Children[0]; installCoop.IsEnabled = gameDirectory is not null && !installing && Process.GetProcessesByName("nightreign").Length == 0;
        installCoop.Click += async (_, _) => { HideOverlay(); await ChooseSeamlessCoopArchive(); };
        coop.Children.Add(coopActions); drawer.Children.Add(SectionBorder(coop));
        var releases = ActionButton("ALL RELEASES"); releases.IsEnabled = true;
        releases.Click += (_, _) => OpenExternal("https://github.com/notgonnaleo/nightclash/releases"); drawer.Children.Add(releases);
        var drawerPanel = new Border { Width = 400, HorizontalAlignment = HorizontalAlignment.Right, Background = Brush.Parse("#15171C"), BorderBrush = BorderColor, BorderThickness = new Thickness(1, 0, 0, 0), Child = new ScrollViewer { Content = drawer } };
        var translation = new TranslateTransform { X = 30 };
        drawerPanel.RenderTransform = translation;
        drawerPanel.Opacity = 0;
        ShowOverlay(drawerPanel);
        settingsOpen = true;
        var animationClock = Stopwatch.StartNew();
        var animationTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(16) };
        animationTimer.Tick += (_, _) =>
        {
            if (!overlay.IsVisible || !overlay.Children.Contains(drawerPanel)) { animationTimer.Stop(); return; }
            double progress = Math.Clamp(animationClock.Elapsed.TotalMilliseconds / 220, 0, 1);
            double eased = 1 - Math.Pow(1 - progress, 3);
            translation.X = 30 * (1 - eased);
            drawerPanel.Opacity = eased;
            if (progress >= 1) animationTimer.Stop();
        };
        animationTimer.Start();
    }

    private void ShowOverlay(Control content)
    {
        settingsOpen = false;
        setupOpen = false;
        scene.Effect = new BlurEffect { Radius = 6 };
        overlay.Children.Clear(); overlay.Background = Brush.Parse("#B8060709");
        overlay.Margin = new Thickness(0, 44, 0, 0); overlay.Children.Add(content); overlay.IsVisible = true;
    }
    private void HideOverlay()
    {
        pendingSaveConfirmation?.TrySetResult(false);
        pendingSaveConfirmation = null;
        wizardProgress = null; wizardProgressText = null;
        settingsOpen = false; setupOpen = false; overlay.IsVisible = false; overlay.Children.Clear(); scene.Effect = null;
    }
    private void RefreshStatus()
    {
        try
        {
            string? reason = LauncherService.LaunchBlockReason(gameDirectory, releaseVersion);
            installationStatus.Text = "◆  " + (reason ?? "Ready to play");
            bool needsSetup = gameDirectory is null || !CoopInstalled();
            bool needsInstall = !needsSetup && LauncherService.MissingFiles(gameDirectory).Count > 0;
            bool needsUpdate = reason == "Nightclash needs an update.";
            bool canRetry = reason == "Could not check the latest release." && releaseError is not null;
            installationStatus.Text = "◆  " + (needsSetup ? gameDirectory is null ? "Game folder not found" : "Seamless Co-op is not installed" : needsInstall ? "Nightclash is not installed or incomplete" : needsUpdate ? "Update required: v" + releaseVersion : reason ?? "Ready to play");
            installationDetail.Text = needsSetup ? "Setup walks you through it." : needsInstall ? release is null ? releaseError ?? "Looking for the latest release…" : "v" + release.Version + " · " + (release.Zip.Size / 1048576.0).ToString("F1") + " MB" : needsUpdate ? "Everyone in a match needs the latest version." : reason is null ? "Nightclash v" + (LauncherService.InstalledVersion(gameDirectory!) ?? "local") + (release is null ? "" : " · Seamless Co-op v" + release.CoopVersion) : "";
            playButton.Content = needsSetup ? "S E T U P" : needsInstall ? "I N S T A L L" : needsUpdate ? "U P D A T E" : canRetry ? "R E T R Y" : "P L A Y";
            playButton.IsEnabled = !installing && (reason is null || needsSetup || ((needsInstall || needsUpdate) && release is not null) || canRetry);
            playButton.Background = playButton.IsEnabled ? new LinearGradientBrush
            {
                StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative), EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
                GradientStops = new GradientStops { new(Color.Parse("#E6CD92"), 0), new(Color.Parse("#D6B878"), 0.55), new(Color.Parse("#B8975A"), 1) }
            } : Brush.Parse("#33332F");
            playButton.Foreground = playButton.IsEnabled ? Brush.Parse("#171611") : Faint;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            installationStatus.Text = "◆  Could not read installation: " + ex.Message;
            playButton.IsEnabled = false;
        }
    }

    private async Task LoadRelease()
    {
        try
        {
            release = await ReleaseInstaller.LatestAsync();
            releaseVersion = release.Version;
            releaseNotes = release.Notes;
            releaseError = null;
            ((TextBlock)gameVersionChip.Child!).Text = "◆  GAME " + release.GameVersion;
            gameVersionChip.IsVisible = true;
            _ = CheckFileVersionsAsync();
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException or KeyNotFoundException or IOException or InvalidDataException or UnauthorizedAccessException)
        {
            release = null; releaseVersion = null; releaseNotes = null;
            gameVersionChip.IsVisible = false;
            gameHashMatches = null; coopHashMatches = null; hashCheckGeneration++;
            releaseError = "Could not load the latest release.";
        }
        if (selectedTab == 0) SelectTab(0);
        RefreshStatus();
    }

    private static bool RunSaveAction(Action action, TextBlock status, string success)
    {
        try { action(); status.Text = success; return true; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException or InvalidOperationException or System.Security.Cryptography.CryptographicException)
        { status.Text = ex.Message; return false; }
    }

    private async Task<bool> ConfirmSaveReplacement(string title)
    {
        var completion = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        pendingSaveConfirmation = completion;
        var shade = new Border { Background = Brush.Parse("#B8060709") };
        var content = new StackPanel { Margin = new Thickness(28), Spacing = 18 };
        content.Children.Add(Label(title, 20, Gold));
        content.Children.Add(Label("Your current Seamless Co-op progress will be replaced. A backup is saved beside your save first.", 13, Text));
        var confirm = new CheckBox { Content = "I understand that this replaces my current progress." }; content.Children.Add(confirm);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10 };
        var cancel = ActionButton("CANCEL"); cancel.IsEnabled = true; cancel.Click += (_, _) => completion.TrySetResult(false); buttons.Children.Add(cancel);
        var apply = ActionButton("BACK UP AND REPLACE SAVE", true); apply.IsEnabled = false;
        confirm.IsCheckedChanged += (_, _) => apply.IsEnabled = confirm.IsChecked == true;
        apply.Click += (_, _) => completion.TrySetResult(true); buttons.Children.Add(apply);
        content.Children.Add(buttons);
        var dialog = new Border { Width = 500, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Background = Brush.Parse("#15171C"), BorderBrush = BorderColor, BorderThickness = new Thickness(1), Child = content };
        overlay.Children.Add(shade); overlay.Children.Add(dialog);
        bool result = await completion.Task;
        if (ReferenceEquals(pendingSaveConfirmation, completion)) pendingSaveConfirmation = null;
        overlay.Children.Remove(dialog); overlay.Children.Remove(shade);
        return result;
    }

    private async Task<bool> ChooseSeamlessCoopArchive()
    {
        if (gameDirectory is null || installing) return false;
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Choose the Seamless Co-op zip you downloaded",
            AllowMultiple = false,
            FileTypeFilter = [new FilePickerFileType("Zip archives") { Patterns = ["*.zip"] }]
        });
        string? path = files.FirstOrDefault()?.TryGetLocalPath();
        if (path is null) return false;
        return await InstallSeamlessCoopArchive(path);
    }

    private async Task<bool> DownloadAndInstallCoop(CoopRelease official)
    {
        if (gameDirectory is null || installing) return false;
        installing = true;
        playButton.IsEnabled = false;
        string temporary = Path.Combine(Path.GetTempPath(), "nightclash-coop-" + Guid.NewGuid().ToString("N") + ".zip");
        try
        {
            ShowInstallProgress("Downloading Seamless Co-op…", null);
            await ReleaseInstaller.DownloadCoopAsync(official, temporary);
            ShowInstallProgress("Installing Seamless Co-op…", null);
            await Task.Run(() => ReleaseInstaller.InstallSeamlessCoop(gameDirectory, temporary));
            _ = CheckFileVersionsAsync();
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or HttpRequestException or InvalidDataException)
        { installationStatus.Text = "◆  " + ex.Message; return false; }
        finally
        {
            installing = false;
            HideInstallProgress();
            string? message = installationStatus.Text; RefreshStatus();
            if (message is not null && !message.Contains("Installing Seamless Co-op", StringComparison.Ordinal)) installationStatus.Text = message;
            try { if (File.Exists(temporary)) File.Delete(temporary); } catch (IOException) { }
        }
    }

    private async Task<bool> InstallSeamlessCoopArchive(string path)
    {
        if (gameDirectory is null || installing) return false;
        installing = true; playButton.IsEnabled = false;
        try
        {
            ShowInstallProgress("Installing Seamless Co-op…", null);
            await Task.Run(() => ReleaseInstaller.InstallSeamlessCoop(gameDirectory, path));
            _ = CheckFileVersionsAsync();
            RefreshStatus();
            if (selectedTab == 1) SelectTab(1);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or InvalidDataException)
        { RefreshStatus(); installationStatus.Text = "◆  " + ex.Message; return false; }
        finally { installing = false; HideInstallProgress(); var message = installationStatus.Text; RefreshStatus(); installationStatus.Text = message; }
    }

    private async Task<bool> InstallRelease()
    {
        if (installing || gameDirectory is null || release is null) return false;
        installing = true;
        playButton.IsEnabled = false;
        string temporary = Path.Combine(Path.GetTempPath(), "nightclash-" + Guid.NewGuid().ToString("N") + ".zip");
        bool downloading = true;
        try
        {
            ShowInstallProgress("Downloading Nightclash…", 0);
            var progress = new Progress<double>(value => { if (installing && downloading) ShowInstallProgress("Downloading Nightclash…", value); });
            await ReleaseInstaller.DownloadAsync(release, temporary, progress);
            downloading = false;
            ShowInstallProgress("Installing Nightclash…", null);
            await Task.Run(() => ReleaseInstaller.Install(gameDirectory, temporary, release));
            RefreshStatus();
            if (selectedTab == 1) SelectTab(1);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or HttpRequestException or InvalidDataException)
        {
            RefreshStatus();
            installationStatus.Text = "◆  " + ex.Message;
            return false;
        }
        finally
        {
            installing = false;
            HideInstallProgress();
            var message = installationStatus.Text; RefreshStatus(); installationStatus.Text = message;
            try { if (File.Exists(temporary)) File.Delete(temporary); } catch (IOException) { }
        }
    }

    private async Task<bool> UpdateClient()
    {
        if (release?.Client is null || installing) return false;
        installing = true; playButton.IsEnabled = false;
        try
        {
            ShowInstallProgress("Updating the launcher…", 0);
            var progress = new Progress<double>(value => { if (installing) ShowInstallProgress("Updating the launcher…", value); });
            await ClientUpdater.PrepareAsync(release, progress);
            clientUpdateError = null;
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or HttpRequestException or System.ComponentModel.Win32Exception)
        {
            clientUpdateError = ex.Message;
            installationStatus.Text = "◆  Launcher update failed: " + ex.Message;
            return false;
        }
        finally
        {
            installing = false; HideInstallProgress();
            string? message = installationStatus.Text; RefreshStatus();
            if (message?.StartsWith("◆  Launcher update failed:", StringComparison.Ordinal) == true) installationStatus.Text = message;
        }
    }

    private void ShowInstallProgress(string message, double? fraction)
    {
        installationStatus.Text = "◆  " + message;
        dockProgress.IsVisible = true;
        dockProgress.IsIndeterminate = fraction is null;
        if (fraction is not null) dockProgress.Value = fraction.Value * 100;
        if (wizardProgress is not null)
        {
            wizardProgress.IsVisible = true;
            wizardProgress.IsIndeterminate = fraction is null;
            if (fraction is not null) wizardProgress.Value = fraction.Value * 100;
        }
        if (wizardProgressText is not null) wizardProgressText.Text = fraction is null ? message : $"{message} {fraction:P0}";
    }

    private void HideInstallProgress()
    {
        dockProgress.IsVisible = false;
        if (wizardProgress is not null) wizardProgress.IsVisible = false;
        if (wizardProgressText is not null) wizardProgressText.Text = "";
    }

    private async Task<bool> ChooseGameFolder()
    {
        var folders = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = "Choose the game folder", AllowMultiple = false });
        var selected = folders.FirstOrDefault()?.TryGetLocalPath();
        if (selected is null) return false;
        var path = File.Exists(Path.Combine(selected, "nightreign.exe")) ? selected : Path.Combine(selected, "Game");
        if (!File.Exists(Path.Combine(path, "nightreign.exe")))
        {
            var error = new Window { Title = "Game folder", Width = 420, Height = 130, WindowStartupLocation = WindowStartupLocation.CenterOwner, Content = Label("Choose the folder containing nightreign.exe.", 14, Text) };
            await error.ShowDialog(this); return false;
        }
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(settingsFile)!);
            await File.WriteAllTextAsync(settingsFile, JsonSerializer.Serialize(path));
            gameDirectory = path;
            RefreshRoomChip();
            _ = CheckFileVersionsAsync();
            RefreshStatus();
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            var error = new Window { Title = "Could not save settings", Width = 500, Height = 150, WindowStartupLocation = WindowStartupLocation.CenterOwner, Content = Label(ex.Message, 14, Text) };
            await error.ShowDialog(this); return false;
        }
    }

    private static StackPanel Section(string title) => new() { Spacing = 10, Children = { Label(title, 10, Gold) } };
    private void RefreshRoomChip()
    {
        string? path = gameDirectory is null ? null : Path.Combine(gameDirectory, "NightreignPvP", "nrpvp.toml");
        string room = "";
        try { if (path is not null && File.Exists(path)) room = PrivateRoom.Read(File.ReadAllText(path)); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        roomChip.Text = room.Length == 0 ? "◆  ONLINE MATCHMAKING" : "◆  PRIVATE ROOM  " + room;
    }
    private async Task CheckFileVersionsAsync()
    {
        int generation = ++hashCheckGeneration;
        gameHashMatches = null; coopHashMatches = null;
        string? game = gameDirectory; var manifest = release;
        if (game is null || manifest is null) return;
        var gameTask = LauncherService.FileHashAsync(Path.Combine(game, "nightreign.exe"));
        var coopTask = LauncherService.FileHashAsync(Path.Combine(game, "SeamlessCoop", "nrsc.dll"));
        await Task.WhenAll(gameTask, coopTask);
        if (generation != hashCheckGeneration) return;
        gameHashMatches = gameTask.Result is { } gameHash ? gameHash.Equals(manifest.GameHash, StringComparison.OrdinalIgnoreCase) : null;
        coopHashMatches = coopTask.Result is { } coopHash ? coopHash.Equals(manifest.CoopHash, StringComparison.OrdinalIgnoreCase) : null;
        if (selectedTab == 1) SelectTab(1);
        if (setupOpen && setupStep == 1) RenderSetup();
    }
    private static Border CheckRow(string title, string detail, bool ready) => new()
    {
        Padding = new Thickness(0, 10), BorderBrush = BorderColor, BorderThickness = new Thickness(0, 0, 0, 1),
        Child = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("18,*"), ColumnSpacing = 10,
            Children =
            {
                Label("◆", 11, ready ? Brush.Parse("#9FBF9A") : Brush.Parse("#DB7770")),
                new StackPanel { [Grid.ColumnProperty] = 1, Spacing = 3, Children = { Label(title, 13, Text, FontWeight.SemiBold), Label(detail, 11.5, Muted) } }
            }
        }
    };
    private static Border SectionBorder(Control child) => new() { Padding = new Thickness(0, 18), BorderBrush = BorderColor, BorderThickness = new Thickness(0, 0, 0, 1), Child = child };
    private static TextBlock Hint(string text) => Label(text, 12, Faint);
    private static StackPanel ActionRow(params string[] labels)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, Margin = new Thickness(0, 4, 0, 0) };
        foreach (var label in labels) row.Children.Add(ActionButton(label));
        return row;
    }
    private static Button ActionButton(string text, bool gold = false)
    {
        var button = FlatButton(text, 10.5, gold ? Brush.Parse("#171611") : Text);
        button.Height = 36; button.IsEnabled = false; button.CornerRadius = new CornerRadius(2);
        button.Background = gold ? Gold : Brush.Parse("#191C21");
        button.BorderBrush = gold ? Gold : Brush.Parse("#6A6250"); button.BorderThickness = new Thickness(1);
        button.Opacity = 0.45;
        button.PropertyChanged += (_, change) =>
        {
            if (change.Property == IsEnabledProperty) button.Opacity = button.IsEnabled ? 1 : 0.45;
        };
        button.Template = new FuncControlTemplate<Button>((control, _) => new Border
        {
            Background = control.Background,
            BorderBrush = control.BorderBrush,
            BorderThickness = control.BorderThickness,
            CornerRadius = control.CornerRadius,
            Padding = control.Padding,
            Child = new ContentPresenter { Content = control.Content, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }
        });
        return button;
    }

    private static TextBlock Label(string text, double size, IBrush color, FontWeight weight = FontWeight.Normal) => new() { Text = text, FontSize = size, Foreground = color, FontWeight = weight, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
    private static Button FlatButton(string text, double size, IBrush foreground) => new() { Content = text, FontSize = size, Foreground = foreground, Background = Brushes.Transparent, BorderThickness = new Thickness(0), Padding = new Thickness(14, 10), FontWeight = FontWeight.SemiBold, HorizontalContentAlignment = HorizontalAlignment.Center };
    private static Button IconButton(string text) { var button = FlatButton(text, 18, Muted); button.Width = 36; button.Height = 30; button.Padding = new Thickness(0); return button; }
    private static Border Chip(string text) => new() { BorderBrush = BorderColor, BorderThickness = new Thickness(1), Background = Brush.Parse("#99111317"), Padding = new Thickness(11, 5), Child = Label(text, 10, Text) };
}

public class NightBackdrop : Control
{
    private readonly Random random = new();
    private readonly Stopwatch clock = Stopwatch.StartNew();
    private readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromMilliseconds(16) };
    private readonly List<Ember> embers = new();
    private TimeSpan lastFrame;

    public NightBackdrop()
    {
        IsHitTestVisible = false;
        timer.Tick += (_, _) => InvalidateVisual();
        AttachedToVisualTree += (_, _) => { lastFrame = clock.Elapsed; timer.Start(); };
        DetachedFromVisualTree += (_, _) => timer.Stop();
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        if (Bounds.Width <= 0 || Bounds.Height <= 0) return;
        while (embers.Count < 46) embers.Add(Spawn(true));
        double elapsed = Math.Min((clock.Elapsed - lastFrame).TotalSeconds, 0.1);
        lastFrame = clock.Elapsed;
        double frames = elapsed * 60;
        var bounds = new Rect(Bounds.Size);
        context.FillRectangle(Brush.Parse("#090A0C"), bounds);
        var glow = new RadialGradientBrush
        {
            Center = new RelativePoint(0.72, 0.42, RelativeUnit.Relative),
            GradientOrigin = new RelativePoint(0.72, 0.42, RelativeUnit.Relative),
            RadiusX = new RelativeScalar(0.5, RelativeUnit.Relative), RadiusY = new RelativeScalar(0.6, RelativeUnit.Relative),
            GradientStops = new GradientStops { new(Color.Parse("#16222B"), 0), new(Color.Parse("#090A0C"), 1) }
        };
        context.FillRectangle(glow, bounds);
        var center = new Point(Bounds.Width * 0.705, Bounds.Height * 0.46);
        foreach (var ring in new[] { (393d, "#10E9E4D8"), (246d, "#10E9E4D8"), (156d, "#38D6B878") })
            context.DrawEllipse(null, new Pen(Brush.Parse(ring.Item2), 1), center, ring.Item1, ring.Item1);
        var rotatingDashes = new Pen(Brush.Parse("#29D6B878"), 1, new DashStyle([2, 9], -clock.Elapsed.TotalSeconds / 240 * Math.Tau * 328));
        context.DrawEllipse(null, rotatingDashes, center, 328, 328);

        // The tide contracts and fades over the same 26-second cycle as the original.
        double phase = clock.Elapsed.TotalSeconds % 26 / 26;
        double easing = phase * phase * (3 - 2 * phase);
        double radius = 385.4 * (1.06 - 0.64 * easing);
        double opacity = Math.Min(1, phase / 0.12) * Math.Min(1, (1 - phase) / 0.2);
        var tide = new SolidColorBrush(Color.FromArgb((byte)(115 * Math.Max(0, opacity)), 145, 185, 201));
        context.DrawEllipse(null, new Pen(tide, 1.5), center, radius, radius);

        for (int i = 0; i < embers.Count; i++)
        {
            var ember = embers[i];
            ember.Y -= ember.VelocityY * frames;
            ember.Phase += 0.02 * frames;
            ember.X += (ember.VelocityX + Math.Sin(ember.Phase) * 0.2) * frames;
            if (ember.Y < -10) embers[i] = ember = Spawn(false);
            double fade = Math.Clamp(ember.Y / (Bounds.Height * 0.5), 0, 1);
            byte alpha = (byte)(ember.Alpha * fade * 255);
            var position = new Point(ember.X, ember.Y);
            context.DrawEllipse(new SolidColorBrush(Color.FromArgb((byte)(alpha * 0.12), 214, 184, 120)), null, position, ember.Radius * 3, ember.Radius * 3);
            context.DrawEllipse(new SolidColorBrush(Color.FromArgb(alpha, 234, (byte)(180 + ember.Radius * 20), 120)), null, position, ember.Radius, ember.Radius);
        }
        context.FillRectangle(new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative), EndPoint = new RelativePoint(1, 0, RelativeUnit.Relative),
            GradientStops = new GradientStops { new(Color.Parse("#EB050709"), 0), new(Color.Parse("#8C07090C"), 0.38), new(Color.Parse("#0007090C"), 0.62) }
        }, bounds);
        context.FillRectangle(new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0, 1, RelativeUnit.Relative), EndPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
            GradientStops = new GradientStops { new(Color.Parse("#F5060709"), 0), new(Color.Parse("#66060709"), 0.18), new(Color.Parse("#00060709"), 0.34) }
        }, bounds);
    }

    private Ember Spawn(bool anywhere) => new()
    {
        X = random.NextDouble() * Bounds.Width,
        Y = anywhere ? random.NextDouble() * Bounds.Height : Bounds.Height + 10,
        Radius = random.NextDouble() * 1.6 + 0.4,
        VelocityY = random.NextDouble() * 0.35 + 0.12,
        VelocityX = (random.NextDouble() - 0.5) * 0.15,
        Alpha = random.NextDouble() * 0.6 + 0.2,
        Phase = random.NextDouble() * Math.Tau
    };

    private sealed class Ember
    {
        public double X, Y, Radius, VelocityY, VelocityX, Alpha, Phase;
    }
}
