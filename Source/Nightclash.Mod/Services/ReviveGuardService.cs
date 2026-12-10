using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Nightclash.Mod.Game;

namespace Nightclash.Mod.Services;

/// <summary>
/// Rivals never revive the local player (re/PROJECT_SCOPE.md §3), with the Rust build's rule (T-041, MEMORY_MAP §6):
/// 1. The hit (GameFunctions.ReviveBarStore, movss [rdi+0x714], xmm1 in the revive-hit function exe+0x66DEC0; rdi = the
///    victim, rsi = the hitter, its handle at +8): a rival's hit on the local player never stores its new bar, so the bar never
///    moves, the player script never sees it empty and the revival never starts. The Rust build changed xmm1 from a hardware
///    breakpoint; in the C# build the game threads lose their debug registers all the time (2026-12-10: the breakpoint saw 6 of
///    ~300 downed frames on one game), so here the store is detoured in code (CallSitePatcher.Detour): a few machine
///    instructions decide, nothing is missed. A cancelled hit also skips the hit's pause (exe+0x66DFCC..0x66DFF4), so the
///    bleed-out keeps running; each one is counted (the downed rule takes seconds off the bleed-out).
///    The same detour on the attacker's game leaves the bar of a downed rival's copy alone when the local player hits it (the
///    Rust build's display rule, remote_step): the gauge does not move on either screen.
/// 2. The revive itself (GameFunctions.ReviveCheck, cmp byte [rbx+0x732], 0 in the per-frame downed update; rbx = the downed
///    player): when the "revive completed" flag is set for the local player by a rival (the reviver at +0x728, else the last
///    attacker), the update goes to the game's own no-event exit (GameFunctions.ReviveNoEvent). A hardware breakpoint in slot
///    2 while the player is downed, a second layer only.
/// Without a teammate (Solo) nobody may revive the local player, so every hitter and every reviver is blocked; with teammates
/// only rivals are.
/// </summary>
public static unsafe class ReviveGuardService
{
    const int ReviveSlot = 2;
    const int MaxRivals = 8;

    static readonly byte[] HitSignature = [0xF3, 0x0F, 0x11, 0x8F, 0x14, 0x07, 0x00, 0x00];
    static readonly byte[] ReviveCheckSignature = [0x80, 0xBB, 0x32, 0x07, 0x00, 0x00, 0x00];
    static readonly byte[] NoEventSignature = [0x66, 0xC7, 0x83, 0x31, 0x07, 0x00, 0x00, 0x00, 0x00];

    // The detour's data block, shared with its machine code.
    const int DataLocal = 0x00;          // u64: the local player's character (0 = off)
    const int DataBlockEveryone = 0x08;  // u32: 1 = Solo, every hitter is blocked
    const int DataRivalCount = 0x0C;     // u32
    const int DataRivals = 0x10;         // u64 x MaxRivals: rival handles
    const int DataCancelled = 0x50;      // u32: hits on the local player cancelled
    const int DataHitsOnLocal = 0x54;    // u32: hits on the local player seen
    const int DataCopiesKept = 0x58;     // u32: the local player's hits on a downed rival's copy left alone
    const int DataSize = 0x60;
    const int CodeData = 8, CodeSkip = 111, CodeBack = 139; // where the code takes the data block and its two jump targets

    /// <summary>
    /// The detour (assembled and checked with capstone, 2026-12-10). In order: victim == local? count it; a hitter (rsi >
    /// 0x10000) that is blocked (Solo) or a rival (its handle [rsi+8] in the list) -> cancel. Else hitter == local and the
    /// victim a rival -> cancel (display copy). Cancel = skip the store and the hit's pause (jump to exe+0x66DFFC); otherwise
    /// the game's own store runs and it goes on at exe+0x66DFCC. Flags and the registers it uses are saved.
    /// </summary>
    static readonly byte[] HitDetourCode =
    [
        0x9C, 0x50, 0x51, 0x52, 0x41, 0x50,                         // pushfq; push rax; push rcx; push rdx; push r8
        0x48, 0xB8, 0, 0, 0, 0, 0, 0, 0, 0,                         // mov rax, data
        0x48, 0x3B, 0x38, 0x75, 0x1F,                               // cmp rdi, [rax]; jne caseB
        0x41, 0xB8, 0x50, 0x00, 0x00, 0x00,                         // mov r8d, DataCancelled
        0xF0, 0xFF, 0x40, 0x54,                                     // lock inc dword [rax+DataHitsOnLocal]
        0x48, 0x81, 0xFE, 0x00, 0x00, 0x01, 0x00, 0x76, 0x4F,       // cmp rsi, 0x10000; jbe store
        0x83, 0x78, 0x08, 0x00, 0x75, 0x30,                         // cmp dword [rax+DataBlockEveryone], 0; jne cancel
        0x48, 0x8B, 0x4E, 0x08, 0xEB, 0x18,                         // mov rcx, [rsi+8]; jmp check
        0x48, 0x3B, 0x30, 0x75, 0x3E,                               // caseB: cmp rsi, [rax]; jne store
        0x48, 0x81, 0xFF, 0x00, 0x00, 0x01, 0x00, 0x76, 0x35,       // cmp rdi, 0x10000; jbe store
        0x41, 0xB8, 0x58, 0x00, 0x00, 0x00,                         // mov r8d, DataCopiesKept
        0x48, 0x8B, 0x4F, 0x08,                                     // mov rcx, [rdi+8]
        0x31, 0xD2,                                                 // check: xor edx, edx
        0x3B, 0x50, 0x0C, 0x73, 0x24,                               // loop: cmp edx, [rax+DataRivalCount]; jae store
        0x48, 0x3B, 0x4C, 0xD0, 0x10, 0x74, 0x04,                   // cmp rcx, [rax+rdx*8+DataRivals]; je cancel
        0xFF, 0xC2, 0xEB, 0xF0,                                     // inc edx; jmp loop
        0xF0, 0x42, 0xFF, 0x04, 0x00,                               // cancel: lock inc dword [rax+r8]
        0x41, 0x58, 0x5A, 0x59, 0x58, 0x9D,                         // pop r8; pop rdx; pop rcx; pop rax; popfq
        0xFF, 0x25, 0x00, 0x00, 0x00, 0x00, 0, 0, 0, 0, 0, 0, 0, 0, // jmp [exe+0x66DFFC]
        0x41, 0x58, 0x5A, 0x59, 0x58, 0x9D,                         // store: pop r8; pop rdx; pop rcx; pop rax; popfq
        0xF3, 0x0F, 0x11, 0x8F, 0x14, 0x07, 0x00, 0x00,             // movss [rdi+0x714], xmm1 (the game's own store)
        0xFF, 0x25, 0x00, 0x00, 0x00, 0x00, 0, 0, 0, 0, 0, 0, 0, 0, // jmp [exe+0x66DFCC]
    ];

    static nint data, checkAddress, noEventAddress;
    static bool failed;
    static long lastApplyMs;
    static volatile nint localCharacter;
    static volatile bool blockEveryone;
    static readonly ulong[] rivalHandles = new ulong[MaxRivals];
    static volatile int rivalCount;
    static int revivesBlocked, checkFrames;
    static bool wasDowned;
    static (int Hits, int Cancelled, int Revives, int Frames) downStart;
    static int copiesLogged;

    /// <summary>
    /// How many rival hits on the local player were cancelled (a caller compares it with the count it saw before).
    /// </summary>
    public static int RivalHits => data == 0 ? 0 : Volatile.Read(ref *(int*)(data + DataCancelled));

    static int HitsOnLocal => data == 0 ? 0 : Volatile.Read(ref *(int*)(data + DataHitsOnLocal));
    static int CopiesKept => data == 0 ? 0 : Volatile.Read(ref *(int*)(data + DataCopiesKept));

    /// <summary>
    /// Every tick while a Battle Royale match runs: who the local player and the rivals are, whether the local player has a
    /// teammate, and whether they are downed now. Each down ends with one line saying what the guard did.
    /// </summary>
    public static void Update(nint exeBase, nint local, IReadOnlyList<ulong> rivals, bool localHasTeammate, bool downed)
    {
        if (!Install(exeBase))
            return;

        // The handles first, then the count: the detour and the handler read the count first.
        int count = Math.Min(rivals.Count, MaxRivals);
        for (int index = 0; index < count; index++)
        {
            rivalHandles[index] = rivals[index];
            *(ulong*)(data + DataRivals + index * 8) = rivals[index];
        }
        rivalCount = count;
        Volatile.Write(ref *(int*)(data + DataRivalCount), count);
        blockEveryone = !localHasTeammate;
        *(int*)(data + DataBlockEveryone) = localHasTeammate ? 0 : 1;
        localCharacter = local;
        Volatile.Write(ref *(nint*)(data + DataLocal), local);

        int copies = CopiesKept;
        if (copies != copiesLogged)
        {
            Log.Info($"[REVIVE-GUARD] a downed rival's gauge left alone on this screen: {copies - copiesLogged} hit(s) by this player");
            copiesLogged = copies;
        }

        long now = Environment.TickCount64;
        if (downed != wasDowned)
        {
            wasDowned = downed;
            lastApplyMs = 0; // arm the revive check at once
            if (downed)
                downStart = (HitsOnLocal, RivalHits, Volatile.Read(ref revivesBlocked), Volatile.Read(ref checkFrames));
            else
                Log.Info($"[REVIVE-GUARD] down over: {HitsOnLocal - downStart.Hits} hit(s) on the revive bar seen, " +
                         $"{RivalHits - downStart.Cancelled} cancelled, {Volatile.Read(ref revivesBlocked) - downStart.Revives} revive frame(s) stopped, " +
                         $"revive-check breakpoint in {Volatile.Read(ref checkFrames) - downStart.Frames} downed frame(s)");
        }

        if (!downed || now - lastApplyMs < 2000)
            return;
        lastApplyMs = now;
        DebugRegisters.Apply(ReviveSlot, checkAddress, out _, takeOver: true);
    }

    /// <summary>
    /// Off: the detour and the handler stop acting (they let every hit and revive through).
    /// </summary>
    public static void Clear()
    {
        rivalCount = 0;
        localCharacter = 0;
        if (data != 0)
        {
            Volatile.Write(ref *(int*)(data + DataRivalCount), 0);
            Volatile.Write(ref *(nint*)(data + DataLocal), 0);
        }
    }

    static bool Install(nint exeBase)
    {
        if (data != 0)
            return true;
        if (failed)
            return false;

        nint hit = exeBase + Offsets.GameFunctions.ReviveBarStore;
        nint check = exeBase + Offsets.GameFunctions.ReviveCheck;
        nint noEvent = exeBase + Offsets.GameFunctions.ReviveNoEvent;
        if (!Matches(check, ReviveCheckSignature) || !Matches(noEvent, NoEventSignature))
        {
            failed = true;
            Log.Error("[REVIVE-GUARD] the revive code's bytes do not match this game build: rivals can revive");
            return false;
        }

        try
        {
            noEventAddress = noEvent;
            checkAddress = check;
            BreakpointExceptionHandler.Install(check, &OnReviveCheck);

            // The targets go into the code before the copy: the jump to it is the last thing written.
            byte[] code = (byte[])HitDetourCode.Clone();
            fixed (byte* bytes = code)
            {
                *(nint*)(bytes + CodeSkip) = exeBase + Offsets.GameFunctions.ReviveHitAfterPause;
                *(nint*)(bytes + CodeBack) = hit + HitSignature.Length;
            }
            (_, nint block) = CallSitePatcher.Detour(exeBase, hit, HitSignature, code, DataSize, CodeData);
            data = block;
        }
        catch (Exception error)
        {
            failed = true;
            Log.Error($"[REVIVE-GUARD] cannot install: {error.Message}");
            return false;
        }

        Log.Info("[REVIVE-GUARD] on: a rival's hit never touches the revive bar (code detour) and a rival's revive never starts the get-up");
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
        {
            Interlocked.Increment(ref checkFrames);
            if (noEventAddress != 0 && *(byte*)(character + Offsets.Character.ReviveDone) != 0)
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
        }

        *(uint*)(context + ThreadContext.EFlags) |= ThreadContext.ResumeFlag;
        return -1; // EXCEPTION_CONTINUE_EXECUTION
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
