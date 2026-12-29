using System.Diagnostics;
using Nightclash.Mod.Models;
using Nightclash.Mod.Services;
using Nightclash.Mod.Network;

namespace Nightclash.Mod.Modules;

/// <summary>
/// The killfeed (Battle Royale and Arena): "Leo downed Sam", "Leo killed Sam" on every player's screen as the game's own toasts, with the
/// names the players gave their characters (Player.GameName, which every game holds for every player it loaded).
///
/// Only the victim's game knows who hit it (the last attacker is valid there only, MEMORY_MAP §7), so that game reports: it
/// publishes the event on the MessageBus (topic KillFeed) and shows it itself; every other game shows what arrives.
///
/// Events: Downed = a rival's hit put the player in the downed state; Killed = the player died with a rival's hit in the last
/// KillWindowSeconds (the rival who hit last is the killer). A death to a mob or a fall shows nothing. Before the deathmatch
/// a killed player respawns and plays on, so every kill gets a line; during the deathmatch a kill is final, so a player
/// killed then gets no more lines (Leonardo 2026-12-11). Arena: each player a hit takes out of a round is a kill (ReportArenaKill).
/// Died = any other death (a mob, a fall, the tide): no line, only the K/D scoreboard counts it (ScoreboardModule counts every
/// event shown here). Not yet: the tide's kill.
/// </summary>
public static class KillFeedModule
{
    internal enum KillEventType : uint { Downed = 0, Killed = 1, Tide = 2, Died = 3 }

    /// <summary>Who is who on the feed: the upper half of the session player id (0x6002 of 0x6002FFFFFFFF), equal on every game.</summary>
    internal readonly record struct KillEvent(KillEventType Type, ushort Victim, ushort? Killer);

    /// <summary>HP reaches 0 up to 100 ms before the downed state; the attacker is read this long after the down began.</summary>
    const double DownSettleSeconds = 0.2;
    /// <summary>A rival's hit this recent when the player goes down is what put them down.</summary>
    const double DownWindowSeconds = 2;
    /// <summary>HP 0 outside the downed state this long = a death.</summary>
    const double DeathSettleSeconds = 0.8;
    /// <summary>A death with a rival's hit this recent is a kill (the same window as the gear drop).</summary>
    const double KillWindowSeconds = 30;
    const double NameEverySeconds = 1;
    const string NoName = "A player";
    /// <summary>The names of the local player's team and all the others, as battle royales colour them (the toast takes the game's markup).</summary>
    const string ColorMine = "#7FC8FF";
    const string ColorRival = "#FF6A5A";

    static bool active;
    static ushort? me;
    static long? downSince;
    static bool downJudged;
    static long? deadSince;
    static bool deathJudged;
    static bool defeatReported;
    static uint sequence; // never reset: a key is unique inside a match
    static long lastNames;
    static int shown;
    static string lastLine = "";
    static readonly Dictionary<ushort, string> names = [];
    static readonly HashSet<ushort> outOfMatch = [];
    static readonly HashSet<ushort> teammates = [];

    public static void Update(GameSnapshot snapshot)
    {
        List<Player> players = snapshot.Players;
        Player? local = snapshot.Local;
        bool battleRoyale = MatchModeModule.Current == MatchMode.BattleRoyale;
        bool inMatch = (battleRoyale || MatchModeModule.Current.IsArena()) && local is { IsPlayerAtRoundtable: false };
        if (!inMatch)
        {
            if (active)
                Reset();
            MessageBus.Take(MessageBus.Topics.KillFeed); // nothing from an old match shows in the next one
            return;
        }
        active = true;
        me = ShortId(local!.SessionId);

        ReadNames([.. players, .. BotsModule.GetBotsElsewhere()]);
        teammates.UnionWith(players.Where(MatchTeams.IsTeammate).Select(player => ShortId(player.SessionId)));
        teammates.ExceptWith(players.Where(MatchTeams.IsRival).Select(player => ShortId(player.SessionId)));
        if (battleRoyale)
        {
            // In the Arena ArenaRoundModule reports the fall that takes the local player out of the round.
            WatchDown(local, players);
            WatchDeath(local, players);
        }
        foreach (ReceivedMessage message in MessageBus.Take(MessageBus.Topics.KillFeed))
            Show(Decode(message.Message.Key, message.Message.Value));
    }

    /// <summary>
    /// The local player went down: a rival's hit in the last DownWindowSeconds is reported once per down.
    /// </summary>
    private static void WatchDown(Player local, List<Player> players)
    {
        if (local.CombatState != 1)
        {
            downSince = null;
            downJudged = false;
            return;
        }
        downSince ??= Stopwatch.GetTimestamp();
        if (downJudged || Stopwatch.GetElapsedTime(downSince.Value).TotalSeconds < DownSettleSeconds)
            return;
        downJudged = true;
        if (IsDownedByRival(BattleRoyaleCombatModule.SecondsSinceRivalHit))
            Report(new KillEvent(KillEventType.Downed, ShortId(local.SessionId), KillerId(players)));
    }

    /// <summary>
    /// The local player died: with a rival's hit in the last KillWindowSeconds it is a kill, reported once per death (once in
    /// the deathmatch: the held-dead body can read alive for a moment and die again).
    /// </summary>
    private static void WatchDeath(Player local, List<Player> players)
    {
        if (!local.IsDead || ReviveGuardService.IsPuttingPlayerDownAgain)
        {
            deadSince = null;
            deathJudged = false;
            return;
        }
        deadSince ??= Stopwatch.GetTimestamp();
        if (deathJudged || defeatReported || Stopwatch.GetElapsedTime(deadSince.Value).TotalSeconds < DeathSettleSeconds)
            return;
        deathJudged = true;
        if (GetDeathType(BattleRoyaleCombatModule.SecondsSinceRivalHit) == KillEventType.Died)
        {
            // A mob, a fall or the tide: no line, but the scoreboard counts the death on every game.
            Report(new KillEvent(KillEventType.Died, ShortId(local.SessionId), null));
            return;
        }
        defeatReported = BattleRoyaleModule.IsDeathmatch;
        Report(new KillEvent(KillEventType.Killed, ShortId(local.SessionId), KillerId(players)));
    }

    /// <summary>
    /// A rival's hit in the last DownWindowSeconds is what put the player down (null = no rival hit in this match).
    /// </summary>
    internal static bool IsDownedByRival(double? sinceRivalHit)
    {
        return sinceRivalHit != null && sinceRivalHit.Value <= DownWindowSeconds;
    }

    /// <summary>
    /// A death with a rival's hit in the last KillWindowSeconds is a kill (null = no rival hit in this match).
    /// </summary>
    internal static KillEventType GetDeathType(double? sinceRivalHit)
    {
        bool isKill = sinceRivalHit != null && sinceRivalHit.Value <= KillWindowSeconds;
        return isKill ? KillEventType.Killed : KillEventType.Died;
    }

    /// <summary>
    /// Arena: a rival's hit took the local player out of the round (down or dead): "rival killed local" on every game.
    /// `killer` is null when it is not known which rival it was.
    /// </summary>
    public static void ReportArenaKill(Player local, Player? killer) =>
        Report(new KillEvent(KillEventType.Killed, ShortId(local.SessionId), killer is null ? null : ShortId(killer.SessionId)));

    /// <summary>
    /// A bot this game plays died: shown here and told to the other games. `killer` is null when no player or bot killed it.
    /// </summary>
    public static void ReportBotDeath(Player bot, Player? killer, bool byTide)
    {
        KillEventType type = killer != null ? KillEventType.Killed : byTide ? KillEventType.Tide : KillEventType.Died;
        var kill = new KillEvent(type, ShortId(bot.SessionId), killer == null ? null : ShortId(killer.SessionId));
        if (MatchmakingModule.OtherPlayers.Length > 0)
        {
            (uint key, uint value) = Encode(kill, sequence++);
            MessageBus.Publish(MessageBus.Topics.KillFeed, key, value);
        }
        Show(kill);
    }

    /// <summary>
    /// The feed id of the rival who hit the local player last, if they are still loaded.
    /// </summary>
    static ushort? KillerId(List<Player> players)
    {
        ulong attacker = BattleRoyaleCombatModule.LastRivalAttacker;
        Player? killer = attacker == 0 ? null : players.Find(p => !p.IsLocalPlayer && p.Handle == attacker);
        return killer is null ? null : ShortId(killer.SessionId);
    }

    /// <summary>
    /// The victim's game: tell every other game, and show it here.
    /// </summary>
    static void Report(KillEvent kill)
    {
        (uint key, uint value) = Encode(kill, sequence++);
        bool queued = MessageBus.Publish(MessageBus.Topics.KillFeed, key, value);
        Log.Info($"[KILLFEED] reporting {kill.Type}: victim 0x{kill.Victim:X4}, killer {(kill.Killer is { } k ? $"0x{k:X4}" : "unknown")}{(queued ? "" : " (not sent: the network queue is full)")}");
        Show(kill);
        CombatEventType type = kill.Type switch
        {
            KillEventType.Downed => CombatEventType.Downed,
            KillEventType.Killed => CombatEventType.Killed,
            _ => CombatEventType.Died,
        };
        MatchReportModule.AddCombatEvent(type, kill.Killer);
    }

    static void Show(KillEvent kill)
    {
        if (outOfMatch.Contains(kill.Victim))
            return;
        if (kill.Type != KillEventType.Downed)
            ScoreboardModule.CountDeath(kill.Victim, kill.Type == KillEventType.Killed ? kill.Killer : null);
        if (BattleRoyaleModule.IsDeathmatch && kill.Type is KillEventType.Killed or KillEventType.Tide)
            outOfMatch.Add(kill.Victim);

        string victim = Who(kill.Victim);
        string? killer = kill.Killer is { } id ? Who(id) : null;
        string? line = GetLine(kill.Type, victim, killer);
        if (line == null)
        {
            return;
        }
        shown++;
        lastLine = line;
        ToastRepository.ShowToast(line);
    }

    /// <summary>
    /// The feed's line for an event, null when it has none: a death that is nobody's kill only counts on the scoreboard.
    /// </summary>
    internal static string? GetLine(KillEventType type, string victim, string? killer)
    {
        return (type, killer) switch
        {
            (KillEventType.Died, _) => null,
            (KillEventType.Downed, not null) => $"{killer} downed {victim}",
            (KillEventType.Downed, null) => $"{victim} is down",
            (KillEventType.Killed, not null) => $"{killer} killed {victim}",
            (KillEventType.Killed, null) => $"{victim} was killed",
            _ => $"{victim} was consumed by the tide",
        };
    }

    static string Who(ushort id)
    {
        string name = names.GetValueOrDefault(id, NoName);
        string color = id == me || teammates.Contains(id) ? ColorMine : ColorRival;
        return $"<font color='{color}'>{name}</font>";
    }

    /// <summary>
    /// Every NameEverySeconds: the names of the loaded players (a player who just loaded in gets one). A name stays once read,
    /// so a player whose character is gone keeps it.
    /// </summary>
    static void ReadNames(List<Player> players)
    {
        if (Stopwatch.GetElapsedTime(lastNames).TotalSeconds < NameEverySeconds)
            return;
        lastNames = Stopwatch.GetTimestamp();
        foreach (Player player in players)
        {
            if (player.GameName is null)
                continue; // still loading: next time

            string name = GetPlainName(player.GameName);
            if (name.Length > 0)
                names[ShortId(player.SessionId)] = name;
        }
    }

    /// <summary>
    /// A character's name as the feed shows it: the toast reads the game's markup, and a name never adds any.
    /// </summary>
    internal static string GetPlainName(string name)
    {
        return new string([.. name.Select(c => c is '<' or '>' or '&' || char.IsControl(c) ? ' ' : c)]).Trim();
    }

    static ushort ShortId(ulong sessionId) => (ushort)(sessionId >> 32);

    /// <summary>
    /// Out of the match for good (killed during the deathmatch).
    /// </summary>
    public static bool IsOut(ushort id) => outOfMatch.Contains(id);

    /// <summary>
    /// The message of an event: key = victim (16 bits) | sequence (14 bits) | type (2 bits), value = killer (0 = unknown).
    /// The sequence makes each key unique: a player can be downed many times.
    /// </summary>
    internal static (uint Key, uint Value) Encode(KillEvent kill, uint seq) =>
        (((uint)kill.Victim << 16) | ((seq & 0x3FFF) << 2) | (uint)kill.Type, kill.Killer ?? 0u);

    internal static KillEvent Decode(uint key, uint value) =>
        new((KillEventType)(key & 3), (ushort)(key >> 16), value is > 0 and <= ushort.MaxValue ? (ushort)value : null);

    static void Reset()
    {
        active = false;
        me = null;
        downSince = null;
        downJudged = false;
        deadSince = null;
        deathJudged = false;
        defeatReported = false;
        names.Clear();
        outOfMatch.Clear();
        teammates.Clear();
    }

    /// <summary>
    /// Console `killfeed`: the state in a few words.
    /// </summary>
    public static string Describe() =>
        $"killfeed: {shown} line(s) shown, last: {(lastLine.Length > 0 ? lastLine : "none")}; names [{string.Join(", ", names.Select(n => $"0x{n.Key:X4} {n.Value}"))}]";
}
