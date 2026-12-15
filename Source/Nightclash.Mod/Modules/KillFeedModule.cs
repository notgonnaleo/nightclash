using System.Diagnostics;
using Nightclash.Mod.Models;
using Nightclash.Mod.Network;

namespace Nightclash.Mod.Modules;

/// <summary>
/// The killfeed (Battle Royale and Arena): "Leo downed Sam", "Leo killed Sam" on every player's screen as the game's own toasts, with the
/// names the players gave their characters (PlayerData.Name, which every game holds for every player it loaded).
///
/// Only the victim's game knows who hit it (the last attacker is valid there only, MEMORY_MAP §7), so that game reports: it
/// publishes the event on the MessageBus (topic KillFeed) and shows it itself; every other game shows what arrives.
///
/// Events: Downed = a rival's hit put the player in the downed state; Killed = the player died with a rival's hit in the last
/// KillWindowSeconds (the rival who hit last is the killer). A death to a mob or a fall shows nothing. Before the deathmatch
/// a killed player respawns and plays on, so every kill gets a line; during the deathmatch a kill is final, so a player
/// killed then gets no more lines (Leonardo 2026-12-11). Arena: each player a hit takes out of a round is a kill (ReportArenaKill).
/// Not yet: the tide's kill, the K/D scoreboard.
/// </summary>
public static class KillFeedModule
{
    enum Kind : uint { Downed = 0, Killed = 1, Tide = 2, Died = 3 }

    /// <summary>Who is who on the feed: the upper half of the session player id (0x6002 of 0x6002FFFFFFFF), equal on every game.</summary>
    readonly record struct KillEvent(Kind Kind, ushort Victim, ushort? Killer);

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

    public static void Update(Session session)
    {
        List<Player> players = session.Players;
        LocalPlayer? local = session.Local;
        bool battleRoyale = MatchModeModule.Current == MatchMode.BattleRoyale;
        bool inMatch = (battleRoyale || MatchModeModule.Current == MatchMode.Arena) && local is { IsPlayerAtRoundtable: false };
        if (!inMatch)
        {
            if (active)
                Reset();
            MessageBus.Take(MessageBus.Topics.KillFeed); // nothing from an old match shows in the next one
            return;
        }
        active = true;
        me = ShortId(local!.SessionId);

        ReadNames(players);
        if (BotModule.HasBots && MatchmakingModule.Teams is { } teams)
        {
            foreach (ulong id in teams.Bots)
            {
                names[BotFeedId(id)] = RoomBot.Name(id);
                if (teams.TeamOf(id) == MatchTeams.Own?.Team)
                    teammates.Add(BotFeedId(id));
            }
        }
        teammates.UnionWith(players.Where(MatchTeams.IsTeammate).Select(player => ShortId(player.SessionId)));
        if (battleRoyale)
        {
            // In the Arena nobody goes down or dies (the round ends at 1 HP): ArenaRoundModule reports the round's loss.
            WatchDown(local, players);
            WatchDeath(local, players);
        }
        foreach (ReceivedMessage message in MessageBus.Take(MessageBus.Topics.KillFeed))
            Show(Decode(message.Message.Key, message.Message.Value));
    }

    /// <summary>
    /// The local player went down: a rival's hit in the last DownWindowSeconds is reported once per down.
    /// </summary>
    static void WatchDown(LocalPlayer local, List<Player> players)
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
        if (BattleRoyaleCombatModule.SecondsSinceRivalHit is { } seconds && seconds <= DownWindowSeconds)
            Report(new KillEvent(Kind.Downed, ShortId(local.SessionId), KillerId(players)));
    }

    /// <summary>
    /// The local player died: with a rival's hit in the last KillWindowSeconds it is a kill, reported once per death (once in
    /// the deathmatch: the held-dead body can read alive for a moment and die again).
    /// </summary>
    static void WatchDeath(LocalPlayer local, List<Player> players)
    {
        if (!local.IsDead || BattleRoyaleCombatModule.RedowningLocal)
        {
            deadSince = null;
            deathJudged = false;
            return;
        }
        deadSince ??= Stopwatch.GetTimestamp();
        if (deathJudged || defeatReported || Stopwatch.GetElapsedTime(deadSince.Value).TotalSeconds < DeathSettleSeconds)
            return;
        deathJudged = true;
        if (BattleRoyaleCombatModule.SecondsSinceRivalHit is not { } seconds || seconds > KillWindowSeconds)
            return; // a mob, a fall or the tide: no line
        defeatReported = BattleRoyaleModule.IsDeathmatch;
        Report(new KillEvent(Kind.Killed, ShortId(local.SessionId), KillerId(players)));
    }

    /// <summary>
    /// Arena: a rival's hit took the local player out of the round (their HP stopped at 1): "rival killed local" on every game.
    /// `killer` is null when it is not known which rival it was.
    /// </summary>
    public static void ReportArenaKill(LocalPlayer local, Player? killer) =>
        Report(new KillEvent(Kind.Killed, ShortId(local.SessionId),
            BotKiller(local.LastAttacker) ?? (killer is null ? null : ShortId(killer.SessionId))));

    static ushort BotFeedId(ulong id) => (ushort)(0xFFF0 + id);

    static ushort? BotKiller(ulong handle)
    {
        if (!BotModule.HasBots || handle is 0 or ulong.MaxValue)
            return null;
        foreach (var bot in ArenaBotModule.Roster)
            if (bot.Actor.Handle == handle)
                return BotFeedId((ulong)bot.Slot + 1);
        foreach (var bot in BotModule.Roster)
            if (bot.Actor?.Handle == handle)
                return BotFeedId(bot.Id);
        return null;
    }

    internal static void ReportBotDeath(ulong victim, ulong attacker, IEnumerable<Player> players)
    {
        if (!CustomRoomModule.IsOwner)
            return;
        Player? killer = players.FirstOrDefault(p => p.Handle == attacker);
        Report(new KillEvent(Kind.Killed, BotFeedId(victim),
            killer == null ? BotKiller(attacker) : ShortId(killer.SessionId)));
    }

    /// <summary>
    /// The feed id of the rival who hit the local player last, if they are still loaded.
    /// </summary>
    static ushort? KillerId(List<Player> players)
    {
        ulong attacker = BattleRoyaleCombatModule.LastRivalAttacker;
        Player? killer = attacker == 0 ? null : players.Find(p => !p.IsLocalPlayer && p.Handle == attacker);
        return killer is null ? BotKiller(attacker) : ShortId(killer.SessionId);
    }

    /// <summary>
    /// The victim's game: tell every other game, and show it here.
    /// </summary>
    static void Report(KillEvent kill)
    {
        (uint key, uint value) = Encode(kill, sequence++);
        bool queued = MessageBus.Publish(MessageBus.Topics.KillFeed, key, value);
        Log.Info($"[KILLFEED] reporting {kill.Kind}: victim 0x{kill.Victim:X4}, killer {(kill.Killer is { } k ? $"0x{k:X4}" : "unknown")}{(queued ? "" : " (not sent: the network queue is full)")}");
        Show(kill);
    }

    static void Show(KillEvent kill)
    {
        if (kill.Kind == Kind.Died || outOfMatch.Contains(kill.Victim))
            return;
        if (BattleRoyaleModule.IsDeathmatch && kill.Kind is Kind.Killed or Kind.Tide)
            outOfMatch.Add(kill.Victim);

        string victim = Who(kill.Victim);
        string? killer = kill.Killer is { } id ? Who(id) : null;
        string line = (kill.Kind, killer) switch
        {
            (Kind.Downed, not null) => $"{killer} downed {victim}",
            (Kind.Downed, null) => $"{victim} is down",
            (Kind.Killed, not null) => $"{killer} killed {victim}",
            (Kind.Killed, null) => $"{victim} was killed",
            _ => $"{victim} was consumed by the tide",
        };
        shown++;
        lastLine = line;
        ToastService.Show(line);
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
            try
            {
                // The toast reads the game's markup: a name never adds any.
                string name = new string([.. player.GetData().Name.Select(c => c is '<' or '>' or '&' || char.IsControl(c) ? ' ' : c)]).Trim();
                if (name.Length > 0)
                    names[ShortId(player.SessionId)] = name;
            }
            catch (Exception)
            {
                // still loading: next time
            }
        }
    }

    static ushort ShortId(ulong sessionId) => (ushort)(sessionId >> 32);

    /// <summary>
    /// The message of an event: key = victim (16 bits) | sequence (14 bits) | kind (2 bits), value = killer (0 = unknown).
    /// The sequence makes each key unique: a player can be downed many times.
    /// </summary>
    static (uint Key, uint Value) Encode(KillEvent kill, uint seq) =>
        (((uint)kill.Victim << 16) | ((seq & 0x3FFF) << 2) | (uint)kill.Kind, kill.Killer ?? 0u);

    static KillEvent Decode(uint key, uint value) =>
        new((Kind)(key & 3), (ushort)(key >> 16), value is > 0 and <= ushort.MaxValue ? (ushort)value : null);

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
