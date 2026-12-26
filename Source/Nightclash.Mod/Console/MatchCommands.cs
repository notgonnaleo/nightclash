using Nightclash.Mod.Modules;
using Nightclash.Mod.Services;

namespace Nightclash.Mod.Console;

/// <summary>
/// The console commands of matches: matchmaking, the Battle Royale rules, the scoreboard and the killfeed.
/// </summary>
internal static class MatchCommands
{
    public static void Register(ConsoleCommands commands, Action<string> print)
    {
        commands.Register("br", "Print the Battle Royale rules' state", _ =>
        {
            if (DeveloperConsole.CurrentGame != null)
            {
                print($"{BattleRoyaleModule.Describe()}, {BattleRoyaleRespawnModule.Describe()}, {BattleRoyaleEndModule.Describe()}, {BattleRoyaleDifficultyModule.Describe()}, {BattleRoyaleCombatModule.Describe()}, {BattleRoyaleLootModule.Describe()}, {BattleRoyaleSpectateModule.Describe()}");
            }
        });
        commands.Register("deathmatch", "Start the Battle Royale's deathmatch now, in this game only: from then on a death is a defeat", _ =>
            print(BattleRoyaleModule.StartDeathmatchNow(DeveloperConsole.CurrentSnapshot)));
        commands.Register("changeteam", "Make another player a teammate or a rival, in this game only: changeteam [ally | rival] [slot]", args =>
        {
            string side = args.FirstOrDefault() ?? "";
            bool sideOk = args.Length == 0 || side == "ally" || side == "rival";
            int slot = 0;
            bool slotOk = args.Length < 2 || (args.Length == 2 && int.TryParse(args[1], out slot));
            if (!sideOk || !slotOk)
            {
                print("Usage: changeteam [ally | rival] [slot]");
                return;
            }
            bool? asTeammate = args.Length == 0 ? null : side == "ally";
            int? slotToChange = args.Length == 2 ? slot : null;
            print(MatchTeams.ChangeTeam(DeveloperConsole.CurrentSnapshot, asTeammate, slotToChange));
        });
        commands.Register("score", "Print the K/D scoreboard: the count, then what the pause menu's Status page shows", _ =>
            print($"{ScoreboardModule.Describe()}\n{StatusPageRepository.Describe()}"));
        commands.Register("killfeed", "Print the killfeed: lines shown, the last one, the names read", _ => print(KillFeedModule.Describe()));
        commands.Register("mm_search", "Search as Commence on a card does, or stop: mm_search br | arena | ffa [1 | 2 | 3 players per team]", args =>
        {
            bool modeOk = args.Length >= 1 && (args[0] == "br" || args[0] == "arena" || args[0] == "ffa");
            bool sizeOk = args.Length == 1 || (args.Length == 2 && (args[1] == "1" || args[1] == "2" || args[1] == "3"));
            if (!modeOk || !sizeOk)
            {
                print("Usage: mm_search br | arena | ffa [1 | 2 | 3]");
                return;
            }
            int teamSize = 1;
            if (args.Length == 2)
            {
                teamSize = int.Parse(args[1]);
            }
            MatchmakingModule.SearchFromConsole(args[0], teamSize);
        });

        commands.RegisterVariable("mm_need", () => MatchmakingModule.NeedOverride.ToString(), value =>
        {
            // Players per queue match for a test on a few instances (0 = the queue's own: Battle Royale 6, Arena 2 Solo, 4 Duo, 6 Trio). Every game must use the
            // same value: it is part of the queue's search filter. Takes effect on the next search. In a Free-for-All it is the most
            // players (3 to 6), with which the match starts at once.
            int players = 0;
            if (!int.TryParse(value, out players) || players < 0 || players > 6 || players == 1)
            {
                return false;
            }
            MatchmakingModule.NeedOverride = players;
            return true;
        });
        commands.RegisterVariable("br_enemy_hp", () => BattleRoyaleDifficultyModule.EnemyHpPercent.ToString(), value =>
        {
            int percent = 0;
            if (!int.TryParse(value, out percent) || percent < 10 || percent > 300)
            {
                return false;
            }
            BattleRoyaleDifficultyModule.EnemyHpPercent = percent;
            return true;
        });
        commands.RegisterVariable("br_hawk_secs", () => BattleRoyaleRespawnModule.RideHoldSeconds.ToString(), value =>
        {
            int seconds = ReadSeconds(value);
            if (seconds < 0)
            {
                return false;
            }
            BattleRoyaleRespawnModule.RideHoldSeconds = seconds;
            return true;
        });
        commands.RegisterVariable("br_day1_secs", () => BattleRoyaleModule.Day1Seconds.ToString(), value =>
        {
            int seconds = ReadSeconds(value);
            if (seconds < 0)
            {
                return false;
            }
            BattleRoyaleModule.Day1Seconds = seconds;
            return true;
        });
        commands.RegisterVariable("br_day2_secs", () => BattleRoyaleModule.Day2Seconds.ToString(), value =>
        {
            int seconds = ReadSeconds(value);
            if (seconds < 0)
            {
                return false;
            }
            BattleRoyaleModule.Day2Seconds = seconds;
            return true;
        });
        commands.RegisterVariable("br_dm_hold_secs", () => BattleRoyaleModule.DeathmatchHoldSeconds.ToString(), value =>
        {
            int seconds = ReadSeconds(value);
            if (seconds < 0)
            {
                return false;
            }
            BattleRoyaleModule.DeathmatchHoldSeconds = seconds;
            return true;
        });
        commands.RegisterVariable("br_dm_close_secs", () => BattleRoyaleModule.DeathmatchCloseSeconds.ToString(), value =>
        {
            int seconds = ReadSeconds(value);
            if (seconds < 0)
            {
                return false;
            }
            BattleRoyaleModule.DeathmatchCloseSeconds = seconds;
            return true;
        });
    }

    /// <summary>
    /// A number of seconds typed for a variable; -1 when it is not a number of 0 or more.
    /// </summary>
    internal static int ReadSeconds(string value)
    {
        int seconds = 0;
        if (!int.TryParse(value, out seconds) || seconds < 0)
        {
            return -1;
        }
        return seconds;
    }
}
