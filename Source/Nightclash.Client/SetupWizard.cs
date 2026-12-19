using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using System.Diagnostics;

namespace Nightclash;

public partial class LauncherWindow
{
    private void ShowSetup()
    {
        setupStep = gameDirectory is null ? 0 : !CoopInstalled() ? 1 : LauncherService.MissingFiles(gameDirectory).Count > 0 || LauncherService.LaunchBlockReason(gameDirectory, releaseVersion) == "Nightclash needs an update." ? 2 : 3;
        RenderSetup();
        if (!coopReleaseRequested) _ = LoadCoopRelease();
    }

    private async Task LoadCoopRelease()
    {
        coopReleaseRequested = true;
        try { coopRelease = await ReleaseInstaller.LatestCoopReleaseAsync(); }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or IOException or System.Text.Json.JsonException or KeyNotFoundException or InvalidOperationException) { coopRelease = null; }
        if (setupOpen && setupStep == 1) RenderSetup();
    }

    private bool CoopInstalled() => gameDirectory is not null && File.Exists(Path.Combine(gameDirectory, "SeamlessCoop", "nrsc.dll"));

    private void RenderSetup()
    {
        wizardProgress = null;
        wizardProgressText = null;
        var wizard = new Grid { Width = 900, Height = 540, ColumnDefinitions = new ColumnDefinitions("250,*"), Background = Brush.Parse("#15171C"), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        var steps = new StackPanel { Margin = new Thickness(28, 36, 18, 0) };
        string[] titles = ["Game folder", "Seamless Co-op", "Nightclash", "Ready"];
        string[] descriptions = ["Find ELDEN RING NIGHTREIGN", "The online layer, by Yui", "The mod itself", "Into the night"];
        for (int i = 0; i < titles.Length; i++)
        {
            var row = new Grid { ColumnDefinitions = new ColumnDefinitions("22,*"), ColumnSpacing = 14, MinHeight = 72 };
            var diamond = Label(i <= setupStep ? "◆" : "◇", 13, i == setupStep ? Gold : i < setupStep ? Brush.Parse("#9FBF9A") : Faint);
            diamond.VerticalAlignment = VerticalAlignment.Top; row.Children.Add(diamond);
            var description = new StackPanel { Spacing = 2 };
            description.Children.Add(Label(titles[i], 13, i == setupStep ? Text : Muted, FontWeight.SemiBold));
            description.Children.Add(Label(descriptions[i], 11.5, Faint));
            Grid.SetColumn(description, 1); row.Children.Add(description); steps.Children.Add(row);
        }
        wizard.Children.Add(new Border { Background = Brush.Parse("#80090A0C"), BorderBrush = BorderColor, BorderThickness = new Thickness(0, 0, 1, 0), Child = steps });
        var pane = new Grid { RowDefinitions = new RowDefinitions("*,74") };
        var body = new StackPanel { Margin = new Thickness(40, 36, 40, 16), Spacing = 16 };
        TextBox? playerName = null;
        if (setupStep == 0) BuildGamePage(body);
        else if (setupStep == 1) BuildCoopPage(body);
        else if (setupStep == 2) BuildModPage(body);
        else playerName = BuildReadyPage(body);
        pane.Children.Add(new ScrollViewer { Content = body });

        var footer = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto,Auto"), ColumnSpacing = 18, Margin = new Thickness(40, 10), VerticalAlignment = VerticalAlignment.Center };
        var back = FlatButton("BACK", 11, Muted); back.IsVisible = setupStep > 0 && setupStep < 3;
        back.Click += (_, _) => { setupStep--; RenderSetup(); }; footer.Children.Add(back);
        var close = FlatButton("CLOSE", 11, Muted); close.Click += (_, _) => HideOverlay(); Grid.SetColumn(close, 2); footer.Children.Add(close);
        bool modReady = gameDirectory is not null && LauncherService.MissingFiles(gameDirectory).Count == 0 && LauncherService.LaunchBlockReason(gameDirectory, releaseVersion) != "Nightclash needs an update.";
        var next = ActionButton(setupStep == 2 && !modReady ? "INSTALL" : setupStep == 3 ? "PLAY NOW" : "CONTINUE", true);
        next.IsEnabled = !installing && (setupStep switch { 0 => gameDirectory is not null, 1 => CoopInstalled(), 2 => modReady || release is not null, _ => LauncherService.LaunchBlockReason(gameDirectory, releaseVersion) is null });
        next.Click += async (_, _) =>
        {
            next.IsEnabled = false;
            if (setupStep == 2 && !modReady)
            {
                bool installed = await InstallRelease();
                if (!setupOpen) return;
                if (!installed) { next.IsEnabled = true; return; }
            }
            if (setupStep == 3)
            {
                try
                {
                    ulong account = PlayerSaves.ActiveAccount() ?? throw new InvalidOperationException("Start Steam and sign in first.");
                    PlayerSaves.Setup(gameDirectory!, account, false);
                    string name = playerName?.Text?.Trim() ?? "";
                    if (name.Length > 0)
                    {
                        var character = PlayerSaves.Read(gameDirectory!, account).Characters().FirstOrDefault() ?? throw new InvalidOperationException("No supported character found.");
                        PlayerSaves.Rename(gameDirectory!, account, character.Slot, name);
                    }
                    if (PlayerSaves.ActiveAccount() != account) throw new InvalidOperationException("The Steam account changed. Sign in again before playing.");
                    HideOverlay();
                    await LauncherService.LaunchAsync(gameDirectory!, releaseVersion);
                    Close();
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException or System.ComponentModel.Win32Exception)
                {
                    if (!overlay.IsVisible) { RefreshStatus(); installationStatus.Text = "◆  " + ex.Message; }
                    else { body.Children.Add(Label(ex.Message, 12, Brush.Parse("#DB7770"))); next.IsEnabled = true; }
                }
                return;
            }
            setupStep = Math.Min(3, setupStep + 1); RenderSetup();
        };
        Grid.SetColumn(next, 3); footer.Children.Add(next);
        var footerBorder = new Border { BorderBrush = BorderColor, BorderThickness = new Thickness(0, 1, 0, 0), Background = Brush.Parse("#99090A0C"), Child = footer };
        Grid.SetRow(footerBorder, 1); pane.Children.Add(footerBorder);
        Grid.SetColumn(pane, 1); wizard.Children.Add(pane);
        var framed = new Grid { Width = 900, Height = 540, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        framed.Children.Add(new Border { BorderBrush = BorderColor, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(3), Child = wizard });
        framed.Children.Add(new Border
        {
            Height = 2, VerticalAlignment = VerticalAlignment.Top,
            Background = new LinearGradientBrush { StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative), EndPoint = new RelativePoint(1, 0, RelativeUnit.Relative), GradientStops = new GradientStops { new(Colors.Transparent, 0), new(Color.Parse("#D6B878"), 0.5), new(Colors.Transparent, 1) } }
        });
        ShowOverlay(framed);
        setupOpen = true;
    }

    private void BuildGamePage(StackPanel body)
    {
        body.Children.Add(Label("STEP 1 OF 3", 10, Gold));
        body.Children.Add(SetupHeading("Where is the game?"));
        body.Children.Add(Label("The mod is installed next to nightreign.exe. Player setup also prepares your Seamless Co-op save in your Steam profile.", 14, Muted));
        body.Children.Add(SetupField(gameDirectory is null ? "Not found automatically" : "Found the game", gameDirectory ?? "Choose the folder that holds nightreign.exe."));
        var choose = ActionButton("CHOOSE FOLDER…"); choose.IsEnabled = true;
        choose.Click += async (_, _) => { if (await ChooseGameFolder()) RenderSetup(); }; body.Children.Add(choose);
        body.Children.Add(Hint("In Steam: right-click ELDEN RING NIGHTREIGN › Manage › Browse local files, then open Game."));
    }

    private void BuildCoopPage(StackPanel body)
    {
        body.Children.Add(Label("STEP 2 OF 3", 10, Gold)); body.Children.Add(SetupHeading("Seamless Co-op"));
        body.Children.Add(Label("Nightclash runs on top of Yui's Seamless Co-op. Download the mod from its official source.", 14, Muted));
        if (CoopInstalled()) body.Children.Add(SetupField("Seamless Co-op is installed", Path.Combine(gameDirectory!, "SeamlessCoop")));
        if (!CoopInstalled() || coopHashMatches == false)
        {
            if (coopHashMatches == false) body.Children.Add(SetupField("A different version than this release needs", "This release was tested with Seamless Co-op v" + release?.CoopVersion + ". Everyone in a match should use the same version."));
            if (coopRelease is { } official)
            {
                body.Children.Add(SetupField("From Yui's GitHub", official.Name + " · " + official.Tag + " · " + (official.Size / 1048576.0).ToString("F1") + " MB"));
                var download = ActionButton("DOWNLOAD AND INSTALL", true); download.IsEnabled = gameDirectory is not null && !installing;
                download.Click += async (_, _) => { if (await DownloadAndInstallCoop(official)) RenderSetup(); }; body.Children.Add(download);
            }
            body.Children.Add(SetupField("From Nexus Mods", "Download the Main file, then choose the zip here. Existing Seamless Co-op settings are kept."));
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10 };
            var nexus = ActionButton("OPEN NEXUS MODS"); nexus.IsEnabled = true;
            nexus.Click += (_, _) => OpenExternal("https://www.nexusmods.com/eldenringnightreign/mods/3?tab=files"); buttons.Children.Add(nexus);
            var find = ActionButton("FIND IN DOWNLOADS", true); find.IsEnabled = gameDirectory is not null;
            find.Click += async (_, _) =>
            {
                string downloads = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
                string? archive = await Task.Run(() => ReleaseInstaller.FindSeamlessCoopArchive(downloads));
                if (archive is null) body.Children.Add(Hint("No Seamless Co-op zip was found in Downloads. Choose the downloaded zip instead."));
                else if (await InstallSeamlessCoopArchive(archive)) RenderSetup();
            };
            buttons.Children.Add(find);
            var choose = ActionButton("CHOOSE ZIP…", true); choose.IsEnabled = gameDirectory is not null;
            choose.Click += async (_, _) => { if (await ChooseSeamlessCoopArchive()) RenderSetup(); }; buttons.Children.Add(choose);
            body.Children.Add(buttons);
        }
    }

    private void BuildModPage(StackPanel body)
    {
        body.Children.Add(Label("STEP 3 OF 3", 10, Gold)); body.Children.Add(SetupHeading("Install Nightclash"));
        body.Children.Add(release is null ? SetupField("No release found", releaseError ?? "Looking for the latest release…") : SetupField("v" + release.Version, release.Published + " · " + (release.Zip.Size / 1048576.0).ToString("F1") + " MB"));
        if (release is not null) body.Children.Add(new ScrollViewer { MaxHeight = 165, Content = Label(release.Notes, 13, Muted) });
        else { var retry = ActionButton("TRY AGAIN"); retry.IsEnabled = true; retry.Click += async (_, _) => { await LoadRelease(); RenderSetup(); }; body.Children.Add(retry); }
        wizardProgress = new ProgressBar { Height = 4, Minimum = 0, Maximum = 100, IsVisible = false, Foreground = Gold, Background = Brush.Parse("#25251F") };
        wizardProgressText = Hint("");
        body.Children.Add(wizardProgress);
        body.Children.Add(wizardProgressText);
    }

    private TextBox BuildReadyPage(StackPanel body)
    {
        body.Children.Add(Label("ALL SET", 10, Gold)); body.Children.Add(SetupHeading("The night awaits."));
        body.Children.Add(Label("Your existing Seamless Co-op save is kept. If you have none, setup installs the bundled starter save for this Steam account.", 14, Muted));
        body.Children.Add(Hint("Your signed-in Steam account is detected automatically when you press Play."));
        body.Children.Add(Label("IN-GAME NAME (OPTIONAL)", 10, Gold));
        var playerName = new TextBox { PlaceholderText = "Keep the current name", MaxLength = 16 }; body.Children.Add(playerName);
        body.Children.Add(Label("Start Steam, then press Play. In the Roundtable, pick the Battle Royale card, set Number of Players to Solo, and press Commence.", 13, Muted));
        return playerName;
    }

    private static TextBlock SetupHeading(string text) => new() { Text = text, FontFamily = Display, FontSize = 40, Foreground = Text };
    private static Border SetupField(string title, string description) => new() { Padding = new Thickness(16, 14), BorderBrush = BorderColor, BorderThickness = new Thickness(1), Background = Brush.Parse("#99090A0C"), Child = new StackPanel { Spacing = 4, Children = { Label("◆  " + title, 13, Text, FontWeight.SemiBold), Label("     " + description, 12, Muted) } } };
    private void OpenExternal(string target)
    {
        try { Process.Start(new ProcessStartInfo(target) { UseShellExecute = true }); }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException) { installationStatus.Text = "◆  " + ex.Message; }
    }
}
