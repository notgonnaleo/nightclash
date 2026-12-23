using System.Collections.Concurrent;

namespace Nightclash.Mod.Services;

/// <summary>
/// Kill runes go only to the player who landed the killing blow (Leonardo 2026-12-10; with teams, to that player's team;
/// re/PROJECT_SCOPE.md, Battle Royale). The game's credits come through RuneCreditRepository, which asks ShouldPayRunes:
/// - An enemy nearby (EnemyNearby): paid only when this game saw the killing blow and it was the local player's (or, with
///   teammates, not a rival's). No killing blow seen here: the last attacker this game recorded decides, so a kill by damage
///   with no attacker (bleed, poison, fire over time...) still pays the player who hit last (Leonardo 2026-12-10: players must
///   not lose these runes). Without a teammate only "this player" is paid; with teammates a rival or nobody recorded is
///   blocked. Known gap: when both players hit the enemy and it dies of such damage, each game may record its own player last
///   and both are paid (2026-12-10 test, 15:37:09).
/// - An enemy far away (EnemyFarAway): blocked without a teammate; vanilla with teammates.
/// Every credit is logged with what decided it ([RUNES] lines).
/// </summary>
public static class RuneShareService
{
    /// <summary>
    /// How many rivals are kept (UpdateKillRuneFilter writes them, WhoIs reads them).
    /// </summary>
    private const int MaxRivals = 8;

    private static bool installed, failed;
    private static volatile bool active;
    private static volatile bool solo;
    private static ulong localHandle;
    private static readonly ulong[] rivalHandles = new ulong[MaxRivals];
    private static volatile int rivalCount;
    private static int blocked, passed;
    private static readonly ConcurrentQueue<CreditEvent> events = new();

    /// <summary>
    /// One credit, kept for the log (the game thread decides, the main loop logs).
    /// </summary>
    private readonly struct CreditEvent
    {
        /// <summary>
        /// "death" or "message".
        /// </summary>
        public required string Site { get; init; }

        /// <summary>
        /// How many runes.
        /// </summary>
        public required float Amount { get; init; }

        /// <summary>
        /// The handle that decided it (the killing blow or the last attacker), ulong.MaxValue = none.
        /// </summary>
        public required ulong Killer { get; init; }

        /// <summary>
        /// Who that is, as the log says it.
        /// </summary>
        public required string Who { get; init; }

        /// <summary>
        /// Not paid.
        /// </summary>
        public required bool Blocked { get; init; }
    }

    /// <summary>
    /// Every tick: the filter on during a Battle Royale match, with who the local player and the rivals are; logs the credits.
    /// </summary>
    public static void UpdateKillRuneFilter(bool on, ulong local, IReadOnlyList<ulong> rivals, bool localHasTeammate)
    {
        if (on && !InstallOnce())
            return;

        UpdatePlayers(on, local, rivals, localHasTeammate);
    }

    /// <summary>
    /// Who ShouldPayRunes decides with; logs the credits.
    /// </summary>
    internal static void UpdatePlayers(bool on, ulong local, IReadOnlyList<ulong> rivals, bool localHasTeammate)
    {
        int count = Math.Min(rivals.Count, MaxRivals);
        for (int index = 0; index < count; index++)
            rivalHandles[index] = rivals[index];
        rivalCount = count;
        localHandle = local;
        solo = !localHasTeammate;
        if (active != on)
            Log.Info($"[RUNES] kill rune filter {(on ? "on: kill runes only for the player who landed the killing blow" : "off")} ({Volatile.Read(ref blocked)} blocked, {Volatile.Read(ref passed)} credited so far)");
        active = on;

        while (events.TryDequeue(out CreditEvent e))
            Log.Info($"[RUNES] {e.Site} credit of {e.Amount:F0} rune(s), killing blow 0x{e.Killer:X} = {e.Who} -> {(e.Blocked ? "BLOCKED (not this player's kill)" : "credited")}");
    }

    /// <summary>
    /// The hooks, the first time the filter is wanted. A failure is logged once and the filter stays off.
    /// </summary>
    private static bool InstallOnce()
    {
        if (installed)
            return true;
        if (failed)
            return false;
        try
        {
            RuneCreditRepository.InstallRuneCreditHooks(ShouldPayRunes);
            installed = true;
            Log.Info("[RUNES] killing hit, death credit and message credit calls redirected");
            return true;
        }
        catch (Exception error)
        {
            failed = true;
            Log.Error($"[RUNES] kill credit not filtered: {error.Message}");
            return false;
        }
    }

    /// <summary>
    /// GAME THREAD, at every credit: whether the local player gets these runes. Never throws, no log (the main loop logs).
    /// </summary>
    internal static bool ShouldPayRunes(RuneCredit credit)
    {
        const int MaxPendingEvents = 64;

        if (!active)
            return true;

        bool block;
        string who;
        ulong shown;
        string site;
        if (credit.Type == RuneCreditType.EnemyFarAway)
        {
            site = "message";
            block = solo;
            who = "an enemy not loaded here";
            shown = ulong.MaxValue;
        }
        else if (credit.KillingBlowBy is { } blow)
        {
            site = "death";
            who = WhoIs(blow);
            shown = blow;
            block = solo ? who != "this player" : who == "rival";
        }
        else
        {
            site = "death";
            string lastWho = WhoIs(credit.LastAttacker);
            who = $"not seen on this game, last attacker {lastWho}";
            shown = credit.LastAttacker;
            block = solo ? lastWho != "this player" : lastWho is "rival" or "nobody recorded";
        }

        Interlocked.Increment(ref block ? ref blocked : ref passed);
        if (events.Count < MaxPendingEvents)
            events.Enqueue(new CreditEvent { Site = site, Amount = credit.Amount, Killer = shown, Who = who, Blocked = block });
        return !block;
    }

    /// <summary>
    /// Who a character handle is to the local player, as the log says it.
    /// </summary>
    private static string WhoIs(ulong handle)
    {
        if (handle == localHandle && handle is not (0 or ulong.MaxValue))
            return "this player";
        if (handle is 0 or ulong.MaxValue)
            return "nobody recorded";
        int count = rivalCount;
        for (int index = 0; index < count; index++)
            if (rivalHandles[index] == handle)
                return "rival";
        return "a teammate or an enemy";
    }
}
