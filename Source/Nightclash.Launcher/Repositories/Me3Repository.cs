using System.ComponentModel;
using System.Diagnostics;

namespace Nightclash.Launcher.Repositories;

/// <summary>
/// me3, the mod loader that comes with Nightclash: it opens the game with Seamless Co-op and the mod inside, without the game's anti-cheat.
/// It keeps its own log of every start, in %LOCALAPPDATA%\garyttierney\me3\data\logs.
/// </summary>
public static class Me3Repository
{
    /// <summary>
    /// Starts the game. True when it is on its way, false when me3 could not start it.
    /// </summary>
    public static async Task<bool> StartGame(string gameDirectory)
    {
        // me3 stays open as long as the game does: one that stops with an error this early never opened it.
        TimeSpan earlyStop = TimeSpan.FromSeconds(8);

        string modDirectory = GameFilesRepository.GetModDirectory(gameDirectory);
        string profilePath = Path.Combine(modDirectory, "nightclash.me3.toml");
        File.WriteAllText(profilePath, GetProfile(gameDirectory));

        ProcessStartInfo start = new(Path.Combine(modDirectory, "me3", "me3.exe"))
        {
            ArgumentList = { "launch", "-g", "nightreign", "-e", Path.Combine(gameDirectory, "nightreign.exe"), "-p", profilePath },
            WorkingDirectory = gameDirectory,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        try
        {
            using Process me3 = Process.Start(start)!;
            using CancellationTokenSource wait = new(earlyStop);
            await me3.WaitForExitAsync(wait.Token);
            return me3.ExitCode == 0;
        }
        catch (OperationCanceledException)
        {
            return true; // still open: the game is starting
        }
        catch (Win32Exception)
        {
            return false; // Windows did not let me3 open
        }
    }

    /// <summary>
    /// Waits for the player to close the game. me3 is open before the game is, so a game that still loads counts too.
    /// </summary>
    public static async Task WaitForGameToClose()
    {
        TimeSpan pause = TimeSpan.FromSeconds(5);

        do
        {
            await Task.Delay(pause);
        }
        while (GameFilesRepository.IsGameRunning() || Process.GetProcessesByName("me3").Length > 0);
    }

    /// <summary>
    /// What me3 loads, written again on every start: Seamless Co-op first, then the mod, then our game data.
    /// It never turns the official servers on (start_online), and it sets no save file: Seamless Co-op chooses its own.
    /// </summary>
    private static string GetProfile(string gameDirectory)
    {
        string modDirectory = GameFilesRepository.GetModDirectory(gameDirectory);
        string seamlessCoop = GetTomlText(GameFilesRepository.GetSeamlessCoopDll(gameDirectory));
        string mod = GetTomlText(GameFilesRepository.GetModDll(gameDirectory));
        // The releases up to v0.4.x start by themselves when they are loaded.
        string initializer = GameFilesRepository.IsOldMod(gameDirectory) ? "" : "initializer = { function = \"nightclash_init\" }";
        string gameData = GetTomlText(Path.Combine(modDirectory, "gamedata"));
        return $$"""
            # Written by the Nightclash launcher on every start. Do not edit.
            profileVersion = "v1"

            [[supports]]
            game = "nightreign"

            [[natives]]
            path = {{seamlessCoop}}
            load_early = true

            [[natives]]
            path = {{mod}}
            load_after = [{ id = "nrsc.dll", optional = false }]
            {{initializer}}

            [[packages]]
            id = "nightclash-gamedata"
            path = {{gameData}}

            """;
    }

    private static string GetTomlText(string path)
    {
        return "\"" + path.Replace(@"\", @"\\") + "\"";
    }
}
