using Nightclash.Mod.Models;

namespace Nightclash.Mod.Modules;

/// <summary>
/// The K/D scoreboard (Battle Royale, Arena, Free-for-All; SCOREBOARD.md). Counts what the killfeed accepts, so the feed and the
/// board never disagree, and shows it in the pause menu's Status page (StatusPageRepository). Every game receives every
/// event, so every game counts the whole table by itself.
/// - Kill: the rival named in a "killed" event (Arena: who took the player out of a round). Downs count nothing.
/// - Death: any death of the player: a rival's kill, a mob, a fall, the tide (SCOREBOARD §3; Arena: each round lost to a rival).
/// The table starts empty in each match.
/// </summary>
public static class ScoreboardModule
{
    /// <summary>Who is who: the upper half of the session player id, as on the killfeed (equal on every game).</summary>
    static readonly Dictionary<ushort, (int Kills, int Deaths)> scores = [];
    static bool active;

    /// <summary>
    /// A death the killfeed accepted (once per death), with the rival who did it when there is one.
    /// </summary>
    public static void CountDeath(ushort victim, ushort? killer)
    {
        scores[victim] = scores.GetValueOrDefault(victim) with { Deaths = scores.GetValueOrDefault(victim).Deaths + 1 };
        if (killer is { } id && id != victim)
            scores[id] = scores.GetValueOrDefault(id) with { Kills = scores.GetValueOrDefault(id).Kills + 1 };
    }

    public static void Update(GameSnapshot snapshot)
    {
        Player? local = snapshot.Local;
        bool inMatch = (MatchModeModule.Current == MatchMode.BattleRoyale || MatchModeModule.Current.IsArena())
            && local is { IsPlayerAtRoundtable: false };
        if (!inMatch)
        {
            if (active)
            {
                Log.Info($"[SCOREBOARD] match over: {Describe()}");
                scores.Clear();
            }
            active = false;
            StatusPageRepository.UpdateStatusRows(false, 0, []);
            return;
        }
        active = true;

        StatusPageRow[] rows = [.. snapshot.Players.Select(player =>
        {
            ushort id = ShortId(player.SessionId);
            return GetStatusRow(player, scores.GetValueOrDefault(id), MatchTeams.IsTeammate(player), KillFeedModule.IsOut(id));
        })];
        StatusPageRepository.UpdateStatusRows(true, local!.Handle, rows);
    }

    /// <summary>
    /// A player's row of the Status page. A rival's equipment is not shown (HideDetails). `isOut`: out of the match for good.
    /// </summary>
    internal static StatusPageRow GetStatusRow(Player player, (int Kills, int Deaths) score, bool isTeammate, bool isOut)
    {
        string note = player.IsLocalPlayer ? "You"
            : isTeammate ? "Teammate"
            : isOut ? "Eliminated"
            : "";
        return new StatusPageRow
        {
            Handle = player.Handle,
            KillsText = score.Kills.ToString(),
            KillsLabel = score.Kills == 1 ? "kill" : "kills",
            DeathsText = score.Deaths.ToString(),
            DeathsLabel = score.Deaths == 1 ? "death" : "deaths",
            Note = note,
            HideDetails = !player.IsLocalPlayer && !isTeammate,
        };
    }

    /// <summary>
    /// A player's kills and deaths in this match (zero before the first one, and outside a match).
    /// </summary>
    public static (int Kills, int Deaths) GetScore(ulong sessionId) => scores.GetValueOrDefault(ShortId(sessionId));

    static ushort ShortId(ulong sessionId) => (ushort)(sessionId >> 32);

    /// <summary>
    /// Console `score`: the table, then what the Status page has.
    /// </summary>
    public static string Describe() =>
        $"score ({(active ? "in a match" : "no match")}): " +
        (scores.Count == 0 ? "nothing yet" : string.Join(", ", scores.Select(s => $"0x{s.Key:X4} {s.Value.Kills} kill(s) {s.Value.Deaths} death(s)")));
}
