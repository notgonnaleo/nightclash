using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Nightclash.Mod.Game;

namespace Nightclash.Mod.Services;

/// <summary>
/// A rival's hit never fills the local player's revive bar (re/PROJECT_SCOPE.md §3: rivals cannot revive rivals). A downed
/// player gets up when hits empty their revive bar; the game applies such a hit in its revive-hit function, on the victim's
/// own game, by one store of the new bar value (GameFunctions.ReviveBarStore: movss [rdi+0x714], xmm1; rdi = the victim, rsi =
/// the hitter, its handle at +8). A hardware breakpoint on that store puts the current bar back into xmm1 when the victim is
/// the local player and the hitter a rival, so the bar never drops: no revival. Teammates' hits are untouched. Each rival hit
/// is counted, so the downed rule can take seconds off the bleed-out (BattleRoyaleCombatModule). Rust build T-041, verified
/// both ways on two games (MEMORY_MAP §6). No game code is patched.
/// </summary>
public static unsafe class ReviveGuardService
{
    /// <summary>
    /// The breakpoint slot (DR0 GameThreadService, DR1 CommenceService, DR2 DeathHoldService).
    /// </summary>
    const int DebugRegisterSlot = 3;

    static readonly byte[] Signature = [0xF3, 0x0F, 0x11, 0x8F, 0x14, 0x07, 0x00, 0x00];

    const int MaxRivals = 8;

    static nint storeAddress;
    static bool failed;
    static long lastApplyMs;
    static volatile nint localCharacter;
    static readonly ulong[] rivalHandles = new ulong[MaxRivals];
    static volatile int rivalCount;
    static int rivalHits;

    /// <summary>
    /// How many rival hits the guard has cancelled (a caller compares it with the count it saw before).
    /// </summary>
    public static int RivalHits => Volatile.Read(ref rivalHits);

    /// <summary>
    /// Every tick while a Battle Royale match runs: who the local player and the rivals are, and the breakpoint kept on every
    /// thread while the local player is downed (`armed`).
    /// </summary>
    public static void Update(nint exeBase, nint local, IReadOnlyList<ulong> rivals, bool armed)
    {
        // The handles first, then the count: the hook reads the count first.
        int count = Math.Min(rivals.Count, MaxRivals);
        for (int index = 0; index < count; index++)
            rivalHandles[index] = rivals[index];
        rivalCount = count;
        localCharacter = local;

        if (!armed || !Install(exeBase))
            return;

        long now = Environment.TickCount64;
        if (now - lastApplyMs < 2000)
            return;
        lastApplyMs = now;
        if (DebugRegisters.Apply(DebugRegisterSlot, storeAddress, out _) == 0)
            Log.Error("[REVIVE-GUARD] no thread holds the breakpoint (slot taken?): a rival may revive the player");
    }

    /// <summary>
    /// Off: the hook stops acting (the breakpoint may stay on threads; it passes every hit through).
    /// </summary>
    public static void Clear()
    {
        rivalCount = 0;
        localCharacter = 0;
    }

    static bool Install(nint exeBase)
    {
        if (storeAddress != 0)
            return true;
        if (failed)
            return false;

        nint address = exeBase + Offsets.GameFunctions.ReviveBarStore;
        for (int index = 0; index < Signature.Length; index++)
        {
            if (GameMemory.Read<byte>(address + index) != Signature[index])
            {
                failed = true;
                Log.Error("[REVIVE-GUARD] the revive-bar store's bytes do not match this game build: rivals can revive");
                return false;
            }
        }

        try
        {
            BreakpointExceptionHandler.Install(address, &OnException);
        }
        catch (Exception error)
        {
            failed = true;
            Log.Error($"[REVIVE-GUARD] cannot install the handler: {error.Message}");
            return false;
        }

        storeAddress = address;
        Log.Info("[REVIVE-GUARD] on: a rival's hit never fills the local player's revive bar");
        return true;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    static int OnException(nint pointers)
    {
        if (pointers == 0)
            return 0;
        nint record = *(nint*)pointers;
        byte* context = *(byte**)(pointers + IntPtr.Size);
        if (record == 0 || context == null || *(uint*)record != ThreadContext.SingleStep || storeAddress == 0 || *(nint*)(context + ThreadContext.Rip) != storeAddress)
            return 0; // not ours

        nint victim = *(nint*)(context + ThreadContext.Rdi);
        nint hitter = *(nint*)(context + ThreadContext.Rsi);
        if (victim != 0 && victim == localCharacter && hitter != 0 && IsRival(*(ulong*)(hitter + Offsets.Character.Handle)))
        {
            // The store writes the current bar back: the hit takes nothing off.
            *(float*)(context + ThreadContext.Xmm1) = *(float*)(victim + Offsets.Character.ReviveBar);
            Interlocked.Increment(ref rivalHits);
        }

        *(uint*)(context + ThreadContext.EFlags) |= ThreadContext.ResumeFlag;
        return -1; // EXCEPTION_CONTINUE_EXECUTION
    }

    static bool IsRival(ulong handle)
    {
        int count = rivalCount;
        for (int index = 0; index < count; index++)
            if (rivalHandles[index] == handle)
                return true;
        return false;
    }
}
