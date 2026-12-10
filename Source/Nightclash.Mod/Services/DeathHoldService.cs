using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Nightclash.Mod.Game;

namespace Nightclash.Mod.Services;

/// <summary>
/// Keeps the local player dead (a Battle Royale defeat). A dead player's comeback is a chain of timed steps; its first step
/// (GameFunctions.RespawnSequenceStart) queues the fade, the "begin respawn" step and the respawn. While the hold is on, a
/// hardware breakpoint on that step returns at once, so nothing after it is queued and the player stays dead (Rust build
/// M5-9, MEMORY_MAP §17). No game code is patched. The hold is never released: a defeated player leaves through the match
/// ending (the result screen, then the Roundtable).
/// </summary>
public static unsafe class DeathHoldService
{
    /// <summary>
    /// The breakpoint slot (GameThreadService has DR0, CommenceService DR1; DR2/DR3 are used only by the arena-trace
    /// diagnostics when its file is present).
    /// </summary>
    const int DebugRegisterSlot = 2;

    /// <summary>
    /// The step's first bytes on game 1.03.3 (mov [rsp+8],rbx; mov ...): another build moves it and the hold stays off.
    /// </summary>
    static readonly byte[] Signature = [0x48, 0x89, 0x5C, 0x24, 0x08, 0x48];

    static nint stepAddress;
    static volatile bool hold;
    static int holds;
    static int holdsLogged;
    static long lastApplyMs;
    static bool failed;

    public static bool IsHolding => hold;

    /// <summary>
    /// How many times the comeback was stopped (the body is hidden from the others once it was).
    /// </summary>
    public static int Holds => Volatile.Read(ref holds);

    /// <summary>
    /// Holds (or stops holding) the local player's comeback. False when the hold cannot work on this build.
    /// </summary>
    public static bool SetHold(nint exeBase, bool on)
    {
        if (on && !Install(exeBase))
            return false;
        if (hold != on)
            Log.Info($"[DEATH-HOLD] {(on ? "on: the local player stays dead" : "off")}");
        hold = on;
        lastApplyMs = 0;
        return true;
    }

    /// <summary>
    /// Every tick: keeps the breakpoint on every thread while holding, and logs the held steps.
    /// </summary>
    public static void Update()
    {
        if (holds != holdsLogged)
        {
            holdsLogged = holds;
            Log.Info($"[DEATH-HOLD] the comeback was stopped ({holds} so far)");
        }

        if (!hold || stepAddress == 0)
            return;

        long now = Environment.TickCount64;
        if (now - lastApplyMs < 2000)
            return;
        lastApplyMs = now;
        // The slot is ours while holding (the revive block uses it only while the player is downed, never at the same time).
        int threads = DebugRegisters.Apply(DebugRegisterSlot, stepAddress, out _, takeOver: true);
        if (threads == 0)
            Log.Error("[DEATH-HOLD] no thread holds the breakpoint (slot taken?): the player may come back");
    }

    static bool Install(nint exeBase)
    {
        if (stepAddress != 0)
            return true;
        if (failed)
            return false;

        nint address = exeBase + Offsets.GameFunctions.RespawnSequenceStart;
        for (int index = 0; index < Signature.Length; index++)
        {
            if (GameMemory.Read<byte>(address + index) != Signature[index])
            {
                failed = true;
                Log.Error("[DEATH-HOLD] the respawn step's bytes do not match this game build: no hold");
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
            Log.Error($"[DEATH-HOLD] cannot install the handler: {error.Message}");
            return false;
        }

        stepAddress = address;
        return true;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    static int OnException(nint pointers)
    {
        if (pointers == 0)
            return 0;
        nint record = *(nint*)pointers;
        byte* context = *(byte**)(pointers + IntPtr.Size);
        if (record == 0 || context == null || *(uint*)record != ThreadContext.SingleStep || stepAddress == 0 || *(nint*)(context + ThreadContext.Rip) != stepAddress)
            return 0; // not ours

        if (hold)
        {
            // Return from the step at once (a "ret": the return address is on top of the stack). The step is void.
            nint* stack = *(nint**)(context + ThreadContext.Rsp);
            *(nint*)(context + ThreadContext.Rip) = *stack;
            *(nint*)(context + ThreadContext.Rsp) = (nint)(stack + 1);
            Interlocked.Increment(ref holds);
            return -1; // EXCEPTION_CONTINUE_EXECUTION
        }

        *(uint*)(context + ThreadContext.EFlags) |= ThreadContext.ResumeFlag; // run the step as usual
        return -1;
    }
}
