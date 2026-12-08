using Nightclash.Mod.Game;
using Nightclash.Mod.Models;
using Nightclash.Mod.Repositories;

namespace Nightclash.Mod.Threads;

public static class GameLoop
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

        Player? lastLocal = null;
        string? lastError = null;

        while (true)
        {
            try
            {
                // TEMPORARY: proves PlayerRepository reads the right values.
                var players = PlayerRepository.GetPlayers(gameExe.Base);
                var local = players.FirstOrDefault(p => p.IsLocalPlayer);
                if (local != lastLocal)
                {
                    Log.Info(local is null
                        ? "local player: none"
                        : $"local player: team={local.TeamId} type={local.CharacterTypeId} hp={local.HealthPoints}/{local.MaxHealthPoints} sid=0x{local.SessionId:X} players={players.Count}");
                    lastLocal = local;
                }

                lastError = null;
            }
            catch (Exception e)
            {
                // the same error every 100 ms would flood the log: only log when it changes.
                string message = e.ToString();
                if (message != lastError)
                    Log.Error(message);
                lastError = message;
            }

            Thread.Sleep(TickMs);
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

        return game;
    } 
}