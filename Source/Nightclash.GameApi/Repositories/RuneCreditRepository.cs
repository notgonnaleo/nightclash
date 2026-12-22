using System.Runtime.InteropServices;
using Nightclash.GameApi.Game;
using Nightclash.GameApi.Models;

namespace Nightclash.GameApi.Repositories;

/// <summary>
/// The game's kill-rune credits. The game credits kill runes on every game separately, always to that game's own player,
/// without asking who killed (MEMORY_MAP §21). Three calls are pointed at hooks here (CallSitePatcher):
/// - The killing hit (CallSites.KillingHit, in the game's hit function): reached on this game only when a hit with damage and
///   an attacker left the victim at HP 0 or less. The trampoline hands the hook the attacker's handle (rbx); the hook notes
///   "victim -> killer" and answers what the game's own getter answers.
/// - The death credit (CallSites.KillRuneCredit; RuneCredit(local player, amount, dying, flag)): the runes of an enemy that died
///   on this game, with the killing blow this game saw (or the dying enemy's last attacker when it saw none).
/// - The message credit (CallSites.MessageRuneCredit): runes for an enemy that is not even loaded on this game.
/// At each credit the Mod is asked whether to pay (InstallRuneCreditHooks); not paid = the game's function runs with amount 0,
/// which still runs its tail, as for an enemy worth no runes.
/// </summary>
public static unsafe class RuneCreditRepository
{
    /// <summary>
    /// How many killing hits are kept (OnKillingHit writes them, FindKillingBlow reads them).
    /// </summary>
    private const int KillCount = 64;

    private static Func<RuneCredit, bool> shouldPay = static _ => true;
    private static nint originalCredit;

    // The last killing hits this game applied: a ring the hit hook writes and the death credit reads.
    private static readonly nint[] killVictims = new nint[KillCount];
    private static readonly ulong[] killKillers = new ulong[KillCount];
    private static readonly long[] killTimes = new long[KillCount];
    private static int killNext;

    /// <summary>
    /// Points the killing hit and the two credit calls at the hooks. `shouldPay` is asked on the game thread at every credit of
    /// more than 0 runes, so it must be quick and must not throw. Throws when a call cannot be patched.
    /// </summary>
    public static void InstallRuneCreditHooks(Func<RuneCredit, bool> shouldPay)
    {
        byte[] passAttacker = [0x48, 0x89, 0xDA]; // mov rdx, rbx: the attacker's handle becomes the hook's second argument

        RuneCreditRepository.shouldPay = shouldPay;
        originalCredit = GameMemory.ExeBase + Offsets.GameFunctions.RuneCredit;
        CallSitePatcher.Redirect(GameMemory.ExeBase + Offsets.CallSites.KillingHit, GameMemory.ExeBase + Offsets.GameFunctions.CharacterOfModule,
            (nint)(delegate* unmanaged<nint, ulong, nint>)&OnKillingHit, passAttacker);
        CallSitePatcher.Redirect(GameMemory.ExeBase + Offsets.CallSites.KillRuneCredit, originalCredit,
            (nint)(delegate* unmanaged<nint, float, nint, byte, int>)&OnDeathCredit);
        CallSitePatcher.Redirect(GameMemory.ExeBase + Offsets.CallSites.MessageRuneCredit, originalCredit,
            (nint)(delegate* unmanaged<nint, float, nint, byte, int>)&OnMessageCredit);
    }

    /// <summary>
    /// GAME THREAD, the game's hit function, only for a hit that left the victim at HP 0 or less. Does what the game's own
    /// getter does (the module's character, [module+8]) and notes who struck the blow.
    /// </summary>
    [UnmanagedCallersOnly]
    private static nint OnKillingHit(nint module, ulong attacker)
    {
        nint victim = *(nint*)(module + 8);
        if (FindKillingBlow(victim) is not null)
            return victim; // a hit on a body already at HP 0: the first killing blow stands
        int slot = (Interlocked.Increment(ref killNext) & int.MaxValue) % KillCount;
        killVictims[slot] = 0; // no half-written entry is ever matched
        killKillers[slot] = attacker;
        killTimes[slot] = Environment.TickCount64;
        Volatile.Write(ref killVictims[slot], victim);
        return victim;
    }

    /// <summary>
    /// Who landed the killing blow on `dying` in the last 30 s, as this game saw it; null when it saw none.
    /// </summary>
    private static ulong? FindKillingBlow(nint dying)
    {
        const long KillMemoryMs = 30_000;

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

    /// <summary>
    /// GAME THREAD: the runes of an enemy near this player that died.
    /// </summary>
    [UnmanagedCallersOnly]
    private static int OnDeathCredit(nint localPlayer, float amount, nint dying, byte flag)
    {
        if (amount > 0)
        {
            ulong? killer = dying != 0 ? FindKillingBlow(dying) : null;
            ulong lastAttacker = killer is null && dying != 0 ? *(ulong*)(dying + Offsets.Character.LastAttacker) : ulong.MaxValue;
            var credit = new RuneCredit { Type = RuneCreditType.EnemyNearby, Amount = amount, KillingBlowBy = killer, LastAttacker = lastAttacker };
            if (!shouldPay(credit))
                amount = 0f;
        }
        return ((delegate* unmanaged<nint, float, nint, byte, int>)originalCredit)(localPlayer, amount, dying, flag);
    }

    /// <summary>
    /// GAME THREAD: the runes of an enemy far from this player (another player's game told this one it died).
    /// </summary>
    [UnmanagedCallersOnly]
    private static int OnMessageCredit(nint localPlayer, float amount, nint source, byte flag)
    {
        if (amount > 0)
        {
            var credit = new RuneCredit { Type = RuneCreditType.EnemyFarAway, Amount = amount, KillingBlowBy = null, LastAttacker = ulong.MaxValue };
            if (!shouldPay(credit))
                amount = 0f;
        }
        return ((delegate* unmanaged<nint, float, nint, byte, int>)originalCredit)(localPlayer, amount, source, flag);
    }
}
