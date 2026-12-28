using System.Diagnostics;
using Nightclash.GameApi.UI;
using Nightclash.Mod.Console;
using Nightclash.Mod.Modules;
using Nightclash.Mod.Modules.Nightfarers;
using Nightclash.Mod.Network;
using Nightclash.Mod.Services;

namespace Nightclash.Mod.Threads;

public static class ModThread
{
    const int TickMs = 100;

    public static void Run()
    {
        GameModule? gameExe = Startup();

        // If it returns null is because something failed while the mod tried initializing properly.
        if(gameExe is null)
        {
            return; // We already have the reason at the log text file.
        }

        string? lastPlayersSummary = null;
        string? lastError = null;

        ulong localSteamId = 0;
        using var consoleTimer = ConsoleTiming.CreateTimer();
        long nextDisplayCheck = 0;
        long consoleInterval = Stopwatch.Frequency / ConsoleTiming.DefaultHz;
        long nextConsole = Stopwatch.GetTimestamp();

        // FYI: We use say last because every iteration means we took a "snapshot" of the player's game info last tick.
        while (true)
        {
            GameSnapshot session = new GameSnapshot();
            try
            {
                // Arms the game-thread breakpoint while a job waits, removes it once the queue is empty.
                GameThread.UpdateThreadExecutionBreakpoints();

                if (MainMenuRepository.TakeReturnToMainMenu())
                {
                    Log.Info("[MAIN-MENU] the player is at the main menu");
                    MatchmakingModule.OnMainMenu();
                    CustomRoomModule.OnMainMenu();
                }

                SteamClockService.Update();

                // The game as it is this tick: the players, which one is ours, and our role in the online session.
                session = GameSnapshotRepository.GetGameSnapshot();
                List<Player> players = session.Players;

                // Who the other players are, for the network thread (it sends and receives the messages between the mods).
                MessageBus.SetPlayers(players);
                MessageBus.UpdateMatchPlayers(MatchmakingModule.OtherPlayers);
                // Where the island is in this expedition's frame (the Battle Royale respawn uses it).
                IslandMapService.Update(session.Local);
                // Adds the bots to the players: after the network thread got the real ones, before every rule of the match.
                BotsModule.Update(session);
                PvpModule.Update(session);
                DuchessModule.Update();
                MatchModeModule.Update(session);
                ArenaLoadoutModule.Update(session);
                ArenaModule.Update(session);
                ArenaRoundModule.Update(session);
                BattleRoyaleModule.Update(session);
                HudTimerModule.Update(session);
                BattleRoyaleDifficultyModule.Update(session);
                BattleRoyaleCombatModule.Update(session);
                BattleRoyaleLootModule.Update(session);
                KillFeedModule.Update(session);
                ScoreboardModule.Update(session);
                BattleRoyaleEndModule.Update(session);
                MatchResultModule.Update(session);
                BattleRoyaleSpectateModule.Update(session);
                BattleRoyaleRespawnModule.Update(session);
                RivalHudModule.Update(session);
                CustomRoomModule.Update(session);
                MatchmakingModule.Update(session);
                PresenceModule.Update(session);
                MatchReportModule.Update(session);
                PlayerEventsModule.Update(session);
                LoadoutBackupModule.Update();
                ToastRepository.UpdateWaitingToasts();
                MenuHost.UpdateMenus();
                CustomRoomMenu.Update(session);
                ScoreboardMenu.Update(session);
                MenuTest.Update();
                ScreenTest.Update();
                AnimationTest.Update();
                ScreenPreview.Update();

                List<Player> people = [.. players.Where(player => !player.IsBot)]; // the HP of fighting bots would flood the log
                string summary = people.Count == 0
                    ? "players: none"
                    : $"players: {people.Count}\n" + string.Join("\n", people.Select(p =>
                        $" sid={p.SessionId} steamid={p.SteamId} slot={p.Slot} local={p.IsLocalPlayer} team={p.Team} type={p.CharacterTypeId} " +
                        $"hp={p.HealthPoints}/{p.MaxHealthPoints}"));

                // Player is a class: compared by its logged text, not by reference (a new list of players comes every tick).
                if (summary != lastPlayersSummary)
                {
                    // log every player
                    Log.Info(summary);
                    lastPlayersSummary = summary;
                }

                // Check and store user SteamID
                if (localSteamId == 0)
                {
                    localSteamId = SteamService.GetLocalInstanceSteamId();
                    if (localSteamId != 0)
                        Log.Info($"[PLAYER] Local Steam ID: {localSteamId}");
                }

                // Last: a broken loadouts.json throws here every tick and must not stop the steps above.
                LoadoutModule.Update(session);
            }
            catch (Exception e)
            {
                // the same error every 100 ms would flood the log: only log when it changes.
                string message = e.ToString();
                if (message != lastError)
                    Log.Error(message);
                lastError = message;
            }

            // Pump the Win32 console on its owning thread between gameplay samples.
            // Absolute frame deadlines avoid accumulating sleep and rendering time.
            long nextGameplay = Stopwatch.GetTimestamp() + TickMs * Stopwatch.Frequency / 1000;
            while (true)
            {
                long now = Stopwatch.GetTimestamp();
                if (now >= nextDisplayCheck)
                {
                    int refreshRate = ConsoleTiming.ReadRefreshRate(DeveloperConsole.DisplayWindow);
                    consoleInterval = Math.Max(1, Stopwatch.Frequency / refreshRate);
                    nextDisplayCheck = now + Stopwatch.Frequency;
                }
                if (now >= nextConsole)
                {
                    try
                    {
                        DeveloperConsole.Update(gameExe, session);
                    }
                    catch (Exception e)
                    {
                        DeveloperConsole.Close();
                        Log.Error($"[CONSOLE] {e.Message}");
                    }
                    now = Stopwatch.GetTimestamp();
                    nextConsole += ((now - nextConsole) / consoleInterval + 1) * consoleInterval;
                }
                if (now >= nextGameplay)
                    break;

                long remaining = Math.Min(nextConsole, nextGameplay) - now;
                ConsoleTiming.Wait(consoleTimer, remaining);
            }
        }

    }

    private static GameModule? Startup()
    {
        // Start the logging by file write that we use at the logs folder. 
        try
        {
            Log.InitNextToDll();
        }
        catch (Exception ex)
        {
            // Maybe a Windows Pop-up? Maybe send this to task to the launcher instead, Not sure.
            // A better answer will be when we actually invest more work on the logging service.
            Log.Init(Environment.GetFolderPath(Environment.SpecialFolder.Desktop));
            Log.Error($"could not find the DLL folder, logging to the Desktop: {ex.Message}");
        }
        Log.Info(SystemInfoService.GetSystemInfo());

        // Find where the nightreign.exe's address is allocated at the memory.
        GameModule game;
        try
        {
            game = GameModule.Find();
        }
        catch (Exception e)
        {
            string errorMessage = $"could not read the game exe, the mod stays off: {e.Message}";
            Log.Error(errorMessage);
            return null;
        }

        if (!game.IsSupported)
        {
            string modVersionMessage = $"game version {game.FileVersion ?? "Unknown"} is not supported (needs {GameModule.SupportedVersion}), the mod stays off";
            Log.Error(modVersionMessage);
            return null;
            // Probably close the game + Pop-up, the launcher should avoid this but we want to double-check.
        }

        // At this point it means that the game started properly.
        Log.Info($"game found: {game}");

        // First: the game applies its display settings early, and only then does the fix take effect without a settings change.
        try
        {
            Log.Info(UltrawideService.Set(on: true));
        }
        catch (Exception error)
        {
            Log.Error($"[ULTRAWIDE] could not patch the 16:9 check, the black bars stay: {error.Message}");
        }

        try
        {
            SideMenuRepository.InstallSideMenuHooks(SideMenuTitleService.GetSideMenuText);
        }
        catch (Exception error)
        {
            Log.Error($"[MENU] Could not install the Roundtable title hook: {error.Message}");
        }

        // Without it, loads never reach the game thread: they time out and the dialogue shows the failure. The rest still works.
        try
        {
            GameThread.InstallFrameHook();
        }
        catch (Exception e)
        {
            Log.Error($"game-thread service off, loadouts cannot load: {e.Message}");
        }

        try
        {
            StatusPageRepository.InstallStatusPageHooks();
        }
        catch (Exception e)
        {
            Log.Error($"[SCOREBOARD] the pause menu's Status page shows no K/D: {e.Message}");
        }

        try
        {
            HudTimerRepository.InstallHudTimerHook();
        }
        catch (Exception e)
        {
            Log.Error($"[HUD] the combat screen shows no match clock: {e.Message}");
        }

        try
        {
            ToastRepository.InstallToastHook();
        }
        catch (Exception e)
        {
            Log.Error($"[TOAST] toasts off (killfeed, matchmaking, arena messages): {e.Message}");
        }

        try
        {
            MenuHost.InstallMenus();
        }
        catch (Exception e)
        {
            Log.Error($"[MENU] the mod's own menus stay off: {e.Message}");
        }

        try
        {
            ScreenHost.InstallScreens();
        }
        catch (Exception e)
        {
            Log.Error($"[SCREEN] the mod's own screens stay off: {e.Message}");
        }

        try
        {
            ResultScreenHost.InstallResultScreen();
        }
        catch (Exception e)
        {
            Log.Error($"[RESULT] the game's own Result screen stays after a match: {e.Message}");
        }

        try
        {
            ExpeditionMenuRepository.InstallCommenceLock(CommenceService.IsCommenceLocked);
        }
        catch (Exception e)
        {
            Log.Error($"[MATCHMAKING] the Commence button is never locked: {e.Message}");
        }

        try
        {
            RespawnRepository.InstallWaitPatches();
        }
        catch (Exception e)
        {
            Log.Error($"[RESPAWN] the game's respawn waits stay: {e.Message}");
        }

        try
        {
            DuchessRepository.InstallClockDamageHook();
        }
        catch (Exception e)
        {
            Log.Error($"[DUCHESS] her clock takes no HP from players: {e.Message}");
        }

        try
        {
            BotRepository.InstallOpponentHook();
        }
        catch (Exception e)
        {
            Log.Error($"[BOTS] bots only follow this game's own player: {e.Message}");
        }

        try
        {
            MainMenuRepository.WatchMainMenuSteps();
        }
        catch (Exception e)
        {
            Log.Error($"[MAIN-MENU] quitting to the main menu does not leave a room or a match: {e.Message}");
        }

        NetworkThread.Start();

        return game;
    }
}
