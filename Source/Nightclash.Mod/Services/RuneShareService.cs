using Nightclash.Mod.Game;

namespace Nightclash.Mod.Services;

/// <summary>
/// Kill runes stay with the killer's team (re/PROJECT_SCOPE.md, Battle Royale; Rust build RW-8, MEMORY_MAP §21). The game
/// credits kill runes on every game separately, always to that game's own player, without asking who killed: when a character
/// dies, the death credit calls RuneCredit(local player, amount, dying, flag). We point that one call (CallSites.KillRuneCredit) at
/// CreditHook, which passes amount 0 while the filter is on and the kill is not ours:
/// - the dying character's last attacker is a rival: blocked;
/// - nobody is recorded (a game records only hits it applied itself) and the local player has no teammate: blocked (Solo:
///   the local player's own kills record the local player as the attacker);
/// - the local player, a teammate or an enemy: the game's own credit.
/// With amount 0 the game's function still runs its tail, as for an enemy worth no runes. The second credit path (enemies not
/// loaded on this game, from network messages) is left as it is: who killed is not in reach there.
/// </summary>
public static unsafe class RuneShareService
{
    const int MaxRivals = 8;

    static nint originalCredit;
    static bool installed, failed;
    static volatile bool active;
    static volatile bool solo;
    static ulong localHandle;
    static readonly ulong[] rivalHandles = new ulong[MaxRivals];
    static volatile int rivalCount;
    static int blocked, passed;
    static int blockedLogged;

    /// <summary>
    /// Every tick: the filter on during a Battle Royale match, with who the local player and the rivals are.
    /// </summary>
    public static void Update(nint exeBase, bool on, ulong local, IReadOnlyList<ulong> rivals, bool localHasTeammate)
    {
        if (on && !Install(exeBase))
            return;

        int count = Math.Min(rivals.Count, MaxRivals);
        for (int index = 0; index < count; index++)
            rivalHandles[index] = rivals[index];
        rivalCount = count;
        localHandle = local;
        solo = !localHasTeammate;
        if (active != on)
            Log.Info($"[RUNES] kill rune filter {(on ? "on: rivals' kills give this player nothing" : "off")} ({Volatile.Read(ref blocked)} blocked, {Volatile.Read(ref passed)} passed so far)");
        active = on;

        int now = Volatile.Read(ref blocked);
        if (now != blockedLogged && now % 10 == 1)
            Log.Info($"[RUNES] {now} kill credit(s) blocked so far");
        blockedLogged = now;
    }

    static bool Install(nint exeBase)
    {
        if (installed)
            return true;
        if (failed)
            return false;
        try
        {
            originalCredit = exeBase + Offsets.GameFunctions.RuneCredit;
            CallSitePatcher.Redirect(exeBase, exeBase + Offsets.CallSites.KillRuneCredit, originalCredit,
                (nint)(delegate* unmanaged<nint, float, nint, byte, int>)&CreditHook);
            installed = true;
            Log.Info("[RUNES] kill credit call redirected");
            return true;
        }
        catch (Exception error)
        {
            failed = true;
            Log.Error($"[RUNES] kill credit not filtered: {error.Message}");
            return false;
        }
    }

    [System.Runtime.InteropServices.UnmanagedCallersOnly]
    static int CreditHook(nint localPlayer, float amount, nint dying, byte flag)
    {
        if (active && amount > 0 && dying != 0 && Blocks(*(ulong*)(dying + Offsets.Character.LastAttacker)))
        {
            Interlocked.Increment(ref blocked);
            amount = 0f;
        }
        else if (active)
            Interlocked.Increment(ref passed);

        return ((delegate* unmanaged<nint, float, nint, byte, int>)originalCredit)(localPlayer, amount, dying, flag);
    }

    static bool Blocks(ulong killer)
    {
        if (killer == localHandle)
            return false;
        bool unknown = killer is 0 or ulong.MaxValue;
        if (unknown)
            return solo;
        int count = rivalCount;
        for (int index = 0; index < count; index++)
            if (rivalHandles[index] == killer)
                return true;
        return false;
    }
}
