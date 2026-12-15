using System.Collections.Concurrent;
using Nightclash.GameApi.Game;

namespace Nightclash.GameApi.Services;

/// <summary>
/// Kill runes go only to the player who landed the killing blow (Leonardo 2026-12-10; with teams, to that player's team;
/// re/PROJECT_SCOPE.md, Battle Royale). The game credits kill runes on every game separately, always to that game's own
/// player, without asking who killed (MEMORY_MAP §21). Three calls are pointed at our hooks (CallSitePatcher):
/// - The killing hit (CallSites.KillingHit, in the game's hit function): reached on this game only when a hit with damage and
///   an attacker left the victim at HP 0 or less. The trampoline hands the hook the attacker's handle (rbx); the hook notes
///   "victim -> killer" and answers what the game's own getter answers.
/// - The death credit (CallSites.KillRuneCredit; RuneCredit(local player, amount, dying, flag)): credited only when this game
///   saw the killing hit and it was the local player's (or, with teammates, not a rival's). No killing hit seen here (the
///   blow was another game's, or damage with no attacker: bleed, poison, fire over time, some projectiles and skills): the
///   last attacker this game recorded decides, so a kill by such damage still pays the player who hit last (Leonardo
///   2026-12-10: players must not lose these runes). Without a teammate only "this player" is credited; with teammates
///   a rival or nobody recorded is blocked, as in the Rust build. Known gap: when both players hit the enemy and it dies of
///   such damage, each game may record its own player last and both are paid (2026-12-10 test, 15:37:09).
/// - The message credit (CallSites.MessageRuneCredit): runes for an enemy that is not even loaded on this game, so never the
///   local player's own kill. Blocked without a teammate; vanilla with teammates.
/// With amount 0 the game's function still runs its tail, as for an enemy worth no runes. Every credit is logged with what
/// decided it ([RUNES] lines).
/// </summary>
public static unsafe class RuneShareService
{
    const int MaxRivals = 8;
    const int MaxPendingEvents = 64;
    const int KillCount = 64;
    const long KillMemoryMs = 30_000;

    /// <summary>
    /// mov rdx, rbx: the attacker's handle becomes the hook's second argument.
    /// </summary>
    static readonly byte[] PassAttacker = [0x48, 0x89, 0xDA];

    readonly record struct CreditEvent(string Site, float Amount, ulong Killer, string Who, bool Blocked);

    static nint originalCredit;
    static bool installed, failed;
    static volatile bool active;
    static volatile bool solo;
    static ulong localHandle;
    static readonly ulong[] rivalHandles = new ulong[MaxRivals];
    static volatile int rivalCount;
    static int blocked, passed;
    static readonly ConcurrentQueue<CreditEvent> events = new();

    // The last killing hits this game applied: a ring the hit hook writes and the death credit reads.
    static readonly nint[] killVictims = new nint[KillCount];
    static readonly ulong[] killKillers = new ulong[KillCount];
    static readonly long[] killTimes = new long[KillCount];
    static int killNext;

    /// <summary>
    /// Every tick: the filter on during a Battle Royale match, with who the local player and the rivals are.
    /// </summary>
    public static void Update(bool on, ulong local, IReadOnlyList<ulong> rivals, bool localHasTeammate)
    {
        if (on && !Install())
            return;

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

    static bool Install()
    {
        if (installed)
            return true;
        if (failed)
            return false;
        try
        {
            originalCredit = GameMemory.ExeBase + Offsets.GameFunctions.RuneCredit;
            CallSitePatcher.Redirect(GameMemory.ExeBase + Offsets.CallSites.KillingHit, GameMemory.ExeBase + Offsets.GameFunctions.CharacterOfModule,
                (nint)(delegate* unmanaged<nint, ulong, nint>)&KillingHitHook, PassAttacker);
            CallSitePatcher.Redirect(GameMemory.ExeBase + Offsets.CallSites.KillRuneCredit, originalCredit,
                (nint)(delegate* unmanaged<nint, float, nint, byte, int>)&DeathCreditHook);
            CallSitePatcher.Redirect(GameMemory.ExeBase + Offsets.CallSites.MessageRuneCredit, originalCredit,
                (nint)(delegate* unmanaged<nint, float, nint, byte, int>)&MessageCreditHook);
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
    /// GAME THREAD, the game's hit function, only for a hit that left the victim at HP 0 or less. Does what the game's own
    /// getter does (the module's character, [module+8]) and notes who struck the blow.
    /// </summary>
    [System.Runtime.InteropServices.UnmanagedCallersOnly]
    static nint KillingHitHook(nint module, ulong attacker)
    {
        nint victim = *(nint*)(module + 8);
        if (KillerOf(victim) is not null)
            return victim; // a hit on a body already at HP 0: the first killing blow stands
        int slot =(Interlocked.Increment(ref killNext) & int.MaxValue) % KillCount;
        killVictims[slot] = 0; // no half-written entry is ever matched
        killKillers[slot] = attacker;
        killTimes[slot] = Environment.TickCount64;
        Volatile.Write(ref killVictims[slot], victim);
        return victim;
    }

    static ulong? KillerOf(nint dying)
    {
        long now = Environment.TickCount64;
        int newest = Volatile.Read(ref killNext);
        for (int back = 0; back < KillCount; back++)
        {
            int slot = ((newest - back) & int.MaxValue) % KillCount;
            if (Volatile.Read(ref killVictims[slot]) == dying && now - killTimes[slot] <= KillMemoryMs)
                return killKillers[slot];
        }
        return null;
    }

    [System.Runtime.InteropServices.UnmanagedCallersOnly]
    static int DeathCreditHook(nint localPlayer, float amount, nint dying, byte flag)
    {
        if (active && amount > 0)
        {
            ulong? killer = dying != 0 ? KillerOf(dying) : null;
            bool block;
            string who;
            ulong shown;
            if (killer is { } blow)
            {
                who = Classify(blow);
                shown = blow;
                block = solo ? who != "this player" : who == "rival";
            }
            else
            {
                ulong last = dying != 0 ? *(ulong*)(dying + Offsets.Character.LastAttacker) : ulong.MaxValue;
                who = $"not seen on this game, last attacker {Classify(last)}";
                shown = last;
                string lastWho = Classify(last);
                block = solo ? lastWho != "this player" : lastWho is "rival" or "nobody recorded";
            }
            Record(new CreditEvent("death", amount, shown, who, block));
            if (block)
                amount = 0f;
        }
        return ((delegate* unmanaged<nint, float, nint, byte, int>)originalCredit)(localPlayer, amount, dying, flag);
    }

    [System.Runtime.InteropServices.UnmanagedCallersOnly]
    static int MessageCreditHook(nint localPlayer, float amount, nint source, byte flag)
    {
        if (active && amount > 0)
        {
            bool block = solo;
            Record(new CreditEvent("message", amount, ulong.MaxValue, "an enemy not loaded here", block));
            if (block)
                amount = 0f;
        }
        return ((delegate* unmanaged<nint, float, nint, byte, int>)originalCredit)(localPlayer, amount, source, flag);
    }

    static void Record(CreditEvent e)
    {
        Interlocked.Increment(ref e.Blocked ? ref blocked : ref passed);
        if (events.Count < MaxPendingEvents)
            events.Enqueue(e);
    }

    static string Classify(ulong handle)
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
