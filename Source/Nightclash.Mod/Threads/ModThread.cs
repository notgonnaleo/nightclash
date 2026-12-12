using System.Diagnostics;
using Nightclash.Mod.Game;
using Nightclash.Mod.Models;
using Nightclash.Mod.Modules;
using Nightclash.Mod.Network;
using Nightclash.Mod.Repositories;
using Nightclash.Mod.Services;
using Nightclash.Shared.ModFlags;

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

        List<Player>? lastPlayers = new();
        string? lastError = null;

        ulong localSteamId = 0;
        using var consoleTimer = ConsoleTiming.CreateTimer();
        long nextDisplayCheck = 0;
        long consoleInterval = Stopwatch.Frequency / ConsoleTiming.DefaultHz;
        long nextConsole = Stopwatch.GetTimestamp();

        // FYI: We use say last because every iteration means we took a "snapshot" of the player's game info last tick.
        while (true)
        {
            List<Player> players = [];
            try
            {
                // Arms the game-thread breakpoint while a job waits, removes it once the queue is empty.
                GameThreadService.UpdateThreadExecutionBreakpoints();

                // TEMPORARY: proves PlayerRepository reads the right values.
                players = PlayerRepository.GetPlayers(gameExe.Base, localSteamId);

                // Who the other players are, for the network thread (it sends and receives the messages between the mods).
                MessageBus.SetPlayers(players);
                // Where the island is in this expedition's frame (the Battle Royale respawn uses it).
                IslandMapService.Update(players.Find(player => player.IsLocalPlayer));
                PvpModule.Update(gameExe.Base, players);
                MatchModeModule.Update(gameExe.Base, players);
                ArenaLoadoutModule.Update(gameExe.Base, players);
                ArenaModule.Update(gameExe.Base, players);
                ArenaRoundModule.Update(gameExe.Base, players);
                BattleRoyaleModule.Update(gameExe.Base, players);
                BattleRoyaleDifficultyModule.Update(gameExe.Base, players);
                BattleRoyaleCombatModule.Update(gameExe.Base, players);
                BattleRoyaleLootModule.Update(gameExe.Base, players);
                KillFeedModule.Update(gameExe.Base, players);
                BattleRoyaleEndModule.Update(gameExe.Base, players);
                BattleRoyaleSpectateModule.Update(gameExe.Base, players);
                BattleRoyaleRespawnModule.Update(gameExe.Base, players);
                RivalHudModule.Update(gameExe.Base, players);
                MatchmakingModule.Update(gameExe.Base, players);
                ToastService.Update(gameExe.Base);

                string summary = players.Count == 0
                    ? "players: none"
                    : $"players: {players.Count}\n" + string.Join("\n", players.Select(p =>
                        $" sid={p.SessionId} steamid={p.SteamId} slot={p.Slot} local={p.IsLocalPlayer} team={p.Team} type={p.CharacterTypeId} " +
                        $"hp={p.HealthPoints}/{p.MaxHealthPoints} " +
                        $"pos=({p.Position.X:F0}, {p.Position.Y:F0}, {p.Position.Z:F0})"));

                if (!players.SequenceEqual(lastPlayers))
                {
                    // log every player
                    Log.Info(summary);
                    lastPlayers = players;
                }

                // Check and store user SteamID
                if (localSteamId == 0)
                {
                    localSteamId = SteamService.GetLocalInstanceSteamId();
                    if (localSteamId != 0)
                        Log.Info($"[PLAYER] Local Steam ID: {localSteamId}");
                }

                // Last: a broken loadouts.json throws here every tick and must not stop the steps above.
                LoadoutModule.Update(gameExe.Base, players);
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
                        DeveloperConsole.Update(gameExe, players);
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
            Log.Init(Native.DllDirectory());
        }
        catch (Exception ex)
        {
            // Maybe a Windows Pop-up? Maybe send this to task to the launcher instead, Not sure.
            // A better answer will be when we actually invest more work on the logging service.
            Log.Init(Environment.GetFolderPath(Environment.SpecialFolder.Desktop));
            Log.Error($"could not find the DLL folder, logging to the Desktop: {ex.Message}");
        }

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

        if (game.FileVersion != Offsets.GameVersion)
        {
            string modVersionMessage = $"game version {game.FileVersion ?? "Unknown"} is not supported (needs {Offsets.GameVersion}), the mod stays off";
            Log.Error(modVersionMessage);
            return null;
            // Probably close the game + Pop-up, the launcher should avoid this but we want to double-check.
        }

        // At this point it means that the game started properly.
        Log.Info($"game found: base=0x{game.Base:X} version={game.FileVersion}");

        try
        {
            RoundtableMenuTitleService.Init(game.Base);
        }
        catch (Exception error)
        {
            Log.Error($"[MENU] Could not install the Roundtable title hook: {error.Message}");
        }

        // Without it, loads never reach the game thread: they time out and the dialogue shows the failure. The rest still works.
        try
        {
            GameThreadService.Init(game.Base);
        }
        catch (Exception e)
        {
            Log.Error($"game-thread service off, loadouts cannot load: {e.Message}");
        }

        try
        {
            ToastService.Init(game.Base);
        }
        catch (Exception e)
        {
            Log.Error($"[TOAST] toasts off (killfeed, matchmaking, arena messages): {e.Message}");
        }

        try
        {
            RespawnWaitService.Init(game.Base);
        }
        catch (Exception e)
        {
            Log.Error($"[RESPAWN] the game's respawn waits stay: {e.Message}");
        }

        NetworkThread.Start();

        return game;
    }
}
