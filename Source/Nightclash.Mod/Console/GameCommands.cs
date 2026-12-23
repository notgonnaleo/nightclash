using System.Text;
using Nightclash.Mod.Modules;
using Nightclash.Mod.Services;

namespace Nightclash.Mod.Console;

/// <summary>
/// The console commands about the game itself: status, position, kill, the expedition clock, ultrawide.
/// </summary>
internal static class GameCommands
{
    /// <summary>
    /// Named clock times (PlayAreaCreateCommonParam row 0: first circle 12:30, final circle 20:24 to 24:00; the night events
    /// start at 23:59, MEMORY_MAP §16). day1end is just before the Battle Royale's end of the free Day 1 (11:50).
    /// </summary>
    private static readonly Dictionary<string, ClockTime> ClockPresets = new(StringComparer.OrdinalIgnoreCase)
    {
        ["day1end"] = new ClockTime { Hour = 11, Minute = 49, Second = 50 },
        ["circle"] = new ClockTime { Hour = 20, Minute = 20, Second = 0 },
        ["night"] = new ClockTime { Hour = 22, Minute = 55, Second = 0 },
        ["end"] = new ClockTime { Hour = 23, Minute = 58, Second = 30 },
    };

    public static void Register(ConsoleCommands commands, Action<string> print)
    {
        commands.Register("status", "Print player, session, matchmaking, and Arena state", _ =>
        {
            GameModule? game = DeveloperConsole.CurrentGame;
            if (game != null)
            {
                print(BuildStatus(game, DeveloperConsole.CurrentSnapshot));
            }
        });
        commands.Register("pos", "Print local map and world coordinates, and where the player is on the island's walkable grid", _ =>
        {
            Player? local = DeveloperConsole.CurrentSnapshot.Local;
            if (local == null)
            {
                print("Local player unavailable.");
            }
            else
            {
                print($"{FormatPosition(local)}\n{IslandMapService.Describe(local)}");
            }
        });
        commands.Register("kill", "Kill a player at once with the game's own forced death: kill [slot] (0 = this game's player, the default)", args =>
        {
            int slot = 0;
            if (args.Length == 1)
            {
                int.TryParse(args[0], out slot);
            }
            // A game function: it must run on the game thread, or the game crashes.
            GameThread.Enqueue(() =>
            {
                Player? player = PlayerRepository.GetPlayer(slot);
                if (player != null)
                {
                    PlayerRepository.KillPlayer(player);
                }
            });
        });
        commands.Register("clock", "Print the expedition clock, or set it: clock hh:mm[:ss] | day1end | circle | night | end", args =>
        {
            if (DeveloperConsole.CurrentGame != null)
            {
                print(RunClock(args));
            }
        });
        commands.Register("save_slot", "Print which save slot (0 to 9) the loaded character is in, and its name", _ =>
        {
            int? slot = SaveRepository.GetSaveSlot();
            Player? local = DeveloperConsole.CurrentSnapshot.Local;
            string name = "(none)";
            if (local != null && local.GameName != null)
            {
                name = local.GameName;
            }
            if (slot == null)
            {
                print($"No save slot loaded. Character: {name}");
            }
            else
            {
                print($"Save slot {slot}. Character: {name}");
            }
        });
        commands.Register("ultrawide", "Print the ultrawide fix (no 16:9 black bars), or set it: ultrawide on | off", args =>
        {
            string choice = args.FirstOrDefault() ?? "";
            if (choice == "on")
            {
                print(UltrawideService.Set(on: true));
            }
            else if (choice == "off")
            {
                print(UltrawideService.Set(on: false));
            }
            else
            {
                print(UltrawideService.Describe());
            }
        });
    }

    private static string BuildStatus(GameModule game, GameSnapshot snapshot)
    {
        List<Player> players = snapshot.Players;
        var text = new StringBuilder();
        text.AppendLine($"Nightclash   |   Game {game.FileVersion}");
        text.AppendLine($"Mode: {MatchModeModule.Current}   |   Commence: {CommenceService.CurrentPhase}");

        Player? local = snapshot.Local;
        if (local == null)
        {
            text.AppendLine("Local player unavailable (menu or loading)");
        }
        else
        {
            GameLobby? gameLobbyNow = GameLobbyRepository.GetGameLobby();
            bool held = gameLobbyNow != null && gameLobbyNow.IsHeld;
            int members = 0;
            if (gameLobbyNow != null)
            {
                members = gameLobbyNow.MemberCount;
            }
            text.AppendLine($"Session: {snapshot.Role}   |   Game lobby: {(held ? members.ToString() : "not held")}");
            text.AppendLine($"Map: 0x{local.MapId:X8}   |   {(local.IsInArena ? "Arena" : local.IsPlayerAtRoundtable ? "Roundtable" : "Expedition")}");
            text.AppendLine(FormatPosition(local));
            if (local.IsPlayerAtRoundtable)
            {
                text.AppendLine($"Loadouts: {LoadoutModule.DebugStatus}");
            }
        }

        var lobbies = MatchmakingModule.DebugLobbies;
        text.AppendLine($"Matchmaking: {MatchmakingModule.DebugStatus}");
        if (lobbies.Queue != 0 || lobbies.Game != 0)
        {
            text.AppendLine($"Steam lobbies   Queue {lobbies.Queue}   Game {lobbies.Game}");
        }
        text.AppendLine($"Arena entry: {ArenaModule.DebugStatus}   |   Round: {ArenaRoundModule.DebugStatus}");

        text.Append($"Players: {players.Count}");
        foreach (Player player in players)
        {
            text.AppendLine();
            text.Append($"  Slot {player.Slot}{(player.IsLocalPlayer ? " (you)" : "")}   {player.Team}   HP {player.HealthPoints}/{player.MaxHealthPoints}");
        }

        return text.ToString();
    }

    private static string FormatPosition(Player local) =>
        FormattableString.Invariant($"Map 0x{local.MapId:X8}   X {local.Position.X:F3}   Y {local.Position.Y:F3}   Z {local.Position.Z:F3}");

    /// <summary>
    /// Console `clock`: print the clock, or ask the game for another time. In a session only the host's time is sent to the
    /// others, so set it on the host.
    /// </summary>
    private static string RunClock(string[] args)
    {
        NightTide? clock = NightTideRepository.GetNightTide();
        if (clock == null)
        {
            return "No expedition clock (only in an expedition).";
        }
        if (args.Length == 0)
        {
            return FormattableString.Invariant($"Clock {clock.Time.Text}   speed {clock.ClockSpeed:F1}   radius {clock.CircleRadius:F1} m");
        }

        ClockTime time;
        if (!ClockPresets.TryGetValue(args[0], out time) && !TryParseClockTime(args[0], out time))
        {
            return $"Expected hh:mm, hh:mm:ss or one of {string.Join(", ", ClockPresets.Keys)}.";
        }
        if (!NightTideRepository.RequestClockTime(time))
        {
            return "The game has not taken the last time yet.";
        }

        Log.Info($"[CONSOLE] clock {clock.Time.Text} -> {time.Text} asked");
        return $"Clock {clock.Time.Text} -> {time.Text} asked.";
    }

    /// <summary>
    /// A clock time typed in the console: "hh:mm" or "hh:mm:ss".
    /// </summary>
    internal static bool TryParseClockTime(string text, out ClockTime time)
    {
        time = default;
        string[] parts = text.Split(':');
        if (parts.Length != 2 && parts.Length != 3)
        {
            return false;
        }

        int[] values = new int[3];
        for (int i = 0; i < parts.Length; i++)
        {
            if (!int.TryParse(parts[i], out values[i]))
            {
                return false;
            }
        }

        bool hourOk = values[0] >= 0 && values[0] <= 23;
        bool minuteOk = values[1] >= 0 && values[1] <= 59;
        bool secondOk = values[2] >= 0 && values[2] <= 59;
        if (!hourOk || !minuteOk || !secondOk)
        {
            return false;
        }

        time = new ClockTime { Hour = values[0], Minute = values[1], Second = values[2] };
        return true;
    }
}
