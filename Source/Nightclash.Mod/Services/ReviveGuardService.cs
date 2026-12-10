using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Nightclash.Mod.Game;

namespace Nightclash.Mod.Services;

/// <summary>
/// Rivals never revive the local player (re/PROJECT_SCOPE.md §3), as the Rust build did it (T-041, verified both ways on two
/// games, MEMORY_MAP §6). Two hardware breakpoints, kept on every thread while the local player is downed; no game code is
/// patched:
/// 1. The hit (GameFunctions.ReviveBarStore, movss [rdi+0x714], xmm1 in the revive-hit function; rdi = the victim, rsi = the
///    hitter, its handle at +8): for the local player and a rival hitter, xmm1 gets the current bar back, so the bar never
///    drops and the revival animation never starts. Each such hit is counted (the downed rule takes seconds off the bleed-out).
/// 2. The revive itself (GameFunctions.ReviveCheck, cmp byte [rbx+0x732], 0 in the per-frame downed update; rbx = the downed
///    player): when the "revive completed" flag is set for the local player by a rival (the reviver at +0x728, else the last
///    attacker), the update goes to the game's own no-event exit (GameFunctions.ReviveNoEvent, which clears the flags): the
///    get-up never starts, whatever filled the bar. Clearing the flag alone is not enough: the game then stands the player up
///    at once (Rust T-041 run).
/// Without a teammate (Solo) nobody may revive the local player, so both block every hitter and every reviver; with
/// teammates only rivals are blocked. The hit uses slot 3; the revive check uses slot 2, which DeathHoldService takes only
/// for a defeated (dead, never downed) player.
/// </summary>
public static unsafe class ReviveGuardService
{
    const int HitSlot = 3, ReviveSlot = 2;

    static readonly byte[] HitSignature = [0xF3, 0x0F, 0x11, 0x8F, 0x14, 0x07, 0x00, 0x00];
    static readonly byte[] ReviveCheckSignature = [0x80, 0xBB, 0x32, 0x07, 0x00, 0x00, 0x00];
    static readonly byte[] NoEventSignature = [0x66, 0xC7, 0x83, 0x31, 0x07, 0x00, 0x00, 0x00, 0x00];

    const int MaxRivals = 8;

    static nint hitAddress, checkAddress, noEventAddress;
    static bool failed;
    static long lastApplyMs;
    static volatile nint localCharacter;
    static volatile bool blockEveryone;
    static readonly ulong[] rivalHandles = new ulong[MaxRivals];
    static volatile int rivalCount;
    static int rivalHits, hitsOnLocal;
    static int revivesBlocked;
    static bool wasDowned;
    static (int Hits, int Cancelled, int Revives) downStart;

    /// <summary>
    /// How many rival hits the guard has cancelled (a caller compares it with the count it saw before).
    /// </summary>
    public static int RivalHits => Volatile.Read(ref rivalHits);

    /// <summary>
    /// Every tick while a Battle Royale match runs: who the local player and the rivals are, whether the local player has a
    /// teammate, and whether they are downed now. The hit breakpoint is kept on every thread for the whole match (no race with
    /// the first revive hit after a down); the revive-check breakpoint while the player is downed (its slot is DeathHoldService's
    /// once the player is defeated). Each down ends with one line saying what the guard did.
    /// </summary>
    public static void Update(nint exeBase, nint local, IReadOnlyList<ulong> rivals, bool localHasTeammate, bool downed)
    {
        // The handles first, then the count: the hooks read the count first.
        int count = Math.Min(rivals.Count, MaxRivals);
        for (int index = 0; index < count; index++)
            rivalHandles[index] = rivals[index];
        rivalCount = count;
        blockEveryone = !localHasTeammate;
        localCharacter = local;

        if (!Install(exeBase))
            return;

        long now = Environment.TickCount64;
        if (downed != wasDowned)
        {
            wasDowned = downed;
            lastApplyMs = 0; // arm the revive check at once
            if (downed)
                downStart = (Volatile.Read(ref hitsOnLocal), Volatile.Read(ref rivalHits), Volatile.Read(ref revivesBlocked));
            else
                Log.Info($"[REVIVE-GUARD] down over: {Volatile.Read(ref hitsOnLocal) - downStart.Hits} hit(s) on the revive bar seen, " +
                         $"{Volatile.Read(ref rivalHits) - downStart.Cancelled} cancelled, {Volatile.Read(ref revivesBlocked) - downStart.Revives} revive frame(s) stopped");
        }

        if (now - lastApplyMs < 2000)
            return;
        lastApplyMs = now;
        // The slots are ours: take them over from anything left in them.
        int hitThreads = DebugRegisters.Apply(HitSlot, hitAddress, out _, takeOver: true);
        int checkThreads = downed ? DebugRegisters.Apply(ReviveSlot, checkAddress, out _, takeOver: true) : -1;
        if (hitThreads == 0 || checkThreads == 0)
            Log.Error($"[REVIVE-GUARD] breakpoints missing (hit on {hitThreads} thread(s), revive check on {checkThreads}): a rival may revive the player");
    }

    /// <summary>
    /// Off: the hooks stop acting (the breakpoints may stay on threads; they pass everything through).
    /// </summary>
    public static void Clear()
    {
        rivalCount = 0;
        localCharacter = 0;
    }

    static bool Install(nint exeBase)
    {
        if (hitAddress != 0)
            return true;
        if (failed)
            return false;

        nint hit = exeBase + Offsets.GameFunctions.ReviveBarStore;
        nint check = exeBase + Offsets.GameFunctions.ReviveCheck;
        nint noEvent = exeBase + Offsets.GameFunctions.ReviveNoEvent;
        if (!Matches(hit, HitSignature) || !Matches(check, ReviveCheckSignature) || !Matches(noEvent, NoEventSignature))
        {
            failed = true;
            Log.Error("[REVIVE-GUARD] the revive code's bytes do not match this game build: rivals can revive");
            return false;
        }

        try
        {
            BreakpointExceptionHandler.Install(hit, &OnHit);
            BreakpointExceptionHandler.Install(check, &OnReviveCheck);
        }
        catch (Exception error)
        {
            failed = true;
            Log.Error($"[REVIVE-GUARD] cannot install the handlers: {error.Message}");
            return false;
        }

        noEventAddress = noEvent;
        checkAddress = check;
        hitAddress = hit;
        Log.Info("[REVIVE-GUARD] on: a rival's hit never fills the revive bar and a rival's revive never starts the get-up");
        return true;
    }

    static bool Matches(nint address, byte[] signature)
    {
        for (int index = 0; index < signature.Length; index++)
            if (GameMemory.Read<byte>(address + index) != signature[index])
                return false;
        return true;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    static int OnHit(nint pointers)
    {
        if (pointers == 0)
            return 0;
        nint record = *(nint*)pointers;
        byte* context = *(byte**)(pointers + IntPtr.Size);
        if (record == 0 || context == null || *(uint*)record != ThreadContext.SingleStep || hitAddress == 0 || *(nint*)(context + ThreadContext.Rip) != hitAddress)
            return 0; // not ours

        nint victim = *(nint*)(context + ThreadContext.Rdi);
        nint hitter = *(nint*)(context + ThreadContext.Rsi);
        if (victim != 0 && victim == localCharacter)
        {
            Interlocked.Increment(ref hitsOnLocal);
            if (hitter > 0x10000 && (blockEveryone || IsRival(*(ulong*)(hitter + Offsets.Character.Handle))))
            {
                // The store writes the current bar back: the hit takes nothing off.
                *(float*)(context + ThreadContext.Xmm1) = *(float*)(victim + Offsets.Character.ReviveBar);
                Interlocked.Increment(ref rivalHits);
            }
        }

        *(uint*)(context + ThreadContext.EFlags) |= ThreadContext.ResumeFlag;
        return -1; // EXCEPTION_CONTINUE_EXECUTION
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    static int OnReviveCheck(nint pointers)
    {
        if (pointers == 0)
            return 0;
        nint record = *(nint*)pointers;
        byte* context = *(byte**)(pointers + IntPtr.Size);
        if (record == 0 || context == null || *(uint*)record != ThreadContext.SingleStep || checkAddress == 0 || *(nint*)(context + ThreadContext.Rip) != checkAddress)
            return 0; // not ours

        nint character = *(nint*)(context + ThreadContext.Rbx);
        if (character != 0 && character == localCharacter)
            KeepHitBreakpoint(context);
        if (character != 0 && character == localCharacter && noEventAddress != 0 && *(byte*)(character + Offsets.Character.ReviveDone) != 0)
        {
            ulong reviver = *(ulong*)(character + Offsets.Character.Reviver);
            ulong who = reviver is not (0 or ulong.MaxValue) ? reviver : *(ulong*)(character + Offsets.Character.LastAttacker);
            if (blockEveryone || IsRival(who))
            {
                // Leave the way the game does when there is no revive event (same frame and registers).
                *(nint*)(context + ThreadContext.Rip) = noEventAddress;
                Interlocked.Increment(ref revivesBlocked);
                return -1;
            }
        }

        *(uint*)(context + ThreadContext.EFlags) |= ThreadContext.ResumeFlag;
        return -1; // EXCEPTION_CONTINUE_EXECUTION
    }

    /// <summary>
    /// The thread that runs the downed update every frame gets the hit breakpoint back in the context Windows restores when
    /// the handler returns, so it can never miss it (a SetThreadContext from our thread can be undone by that restore).
    /// </summary>
    static void KeepHitBreakpoint(byte* context)
    {
        const int dr7Enable = 1 << (HitSlot * 2);
        const ulong dr7Condition = 0xFul << (16 + HitSlot * 4); // 0 = execute, 1 byte
        *(uint*)(context + ThreadContext.ContextFlags) |= ThreadContext.DebugRegistersFlag;
        *(nint*)(context + ThreadContext.Dr0 + HitSlot * 8) = hitAddress;
        ulong* dr7 = (ulong*)(context + ThreadContext.Dr7);
        *dr7 = (*dr7 & ~dr7Condition) | dr7Enable;
    }

    static bool IsRival(ulong handle)
    {
        if (handle is 0 or ulong.MaxValue)
            return false;
        int count = rivalCount;
        for (int index = 0; index < count; index++)
            if (rivalHandles[index] == handle)
                return true;
        return false;
    }
}
