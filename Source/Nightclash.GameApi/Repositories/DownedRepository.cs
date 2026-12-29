using Nightclash.GameApi.Game;
using Nightclash.GameApi.Models;

namespace Nightclash.GameApi.Repositories;

/// <summary>
/// What the game lets us change while a player lies downed (MEMORY_MAP §6): the revive bar, the bleed-out clock and its pause,
/// and which players' hits and revives the game ignores. Everything here only lasts on this game's own player (slot 0).
/// Reading the state is Player.Downed.
///
/// Blocking revives (the Rust build's T-041) needs two small patches inside the game, because a hit can empty the bar
/// between two of the mod's ticks:
/// 1. The hit (GameFunctions.ReviveBarStore, movss [rdi+0x714], xmm1 in the revive-hit function exe+0x66DEC0; rdi = the
///    victim, rsi = the hitter, its handle at +8): a blocked player's hit on the local player never stores its new bar, so the
///    bar never moves, the player script never sees it empty and the revival never starts. The Rust build changed xmm1 from a
///    hardware breakpoint; in the C# build the game threads lose their debug registers all the time (2026-12-10: the
///    breakpoint saw 6 of ~300 downed frames on one game), so here the store is detoured in code (CallSitePatcher.Detour): a
///    few machine instructions decide, nothing is missed. A cancelled hit also skips the hit's pause (exe+0x66DFCC..0x66DFF4),
///    so the bleed-out keeps running; each one is counted.
///    The same patch on the attacker's game leaves the bar of a downed blocked player's copy alone when the local player hits
///    it (the Rust build's display rule, remote_step): the gauge does not move on either screen.
/// 2. The revive itself (GameFunctions.ReviveCheck, cmp byte [rbx+0x732], 0 in the per-frame downed update; rbx = the downed
///    player): when the "revive completed" flag is set for the local player by a blocked player (the reviver at +0x728, else
///    the last attacker), the update goes to the game's own no-event exit (GameFunctions.ReviveNoEvent), where the game itself
///    goes when there is no revive. A code detour too (since 2026-12-11; it was a hardware breakpoint in slot 2, re-applied
///    every 2 s while downed, which suspended every thread of the game: up to 213 ms per pass, and it saw few frames).
/// </summary>
public static unsafe class DownedRepository
{
    // The data block both patches read, filled by BlockRevivesFrom. These positions are also written inside
    // the machine code of both patches (the 0x50 in "mov r8d, DataCancelled" is DataCancelled): they stay together here, and
    // one changes only together with those bytes.
    private const int DataLocal = 0x00;          // u64: the local player's character (0 = off)
    private const int DataBlockEveryone = 0x08;  // u32: 1 = every hitter and reviver is blocked
    private const int DataBlockedCount = 0x0C;   // u32
    private const int DataBlocked = 0x10;        // u64 x 8: blocked players' handles
    private const int DataCancelled = 0x50;      // u32: hits on the local player cancelled
    private const int DataHitsOnLocal = 0x54;    // u32: hits on the local player seen
    private const int DataCopiesKept = 0x58;     // u32: the local player's hits on a downed blocked player's copy left alone
    private const int DataCheckFrames = 0x60;    // u32: downed frames of the local player the revive check ran in
    private const int DataRevivesBlocked = 0x64; // u32: revive frames sent to the no-event exit
    private const int DataSize = 0x68;

    // The revive code we know: checked before either patch goes in, and used again by the revive check's patch.
    private static readonly byte[] ReviveCheckSignature = [0x80, 0xBB, 0x32, 0x07, 0x00, 0x00, 0x00]; // cmp byte [rbx+0x732], 0
    private static readonly byte[] NoEventSignature = [0x66, 0xC7, 0x83, 0x31, 0x07, 0x00, 0x00, 0x00, 0x00]; // the game's "no revive" exit

    private static nint data; // the data block, 0 = the patches are not installed
    private static bool installFailed;

    /// <summary>
    /// Updates the near death gauge progress of the specified player (e.g Also used to block player from reviving at the actual mod.)
    /// </summary>
    public static bool UpdateReviveBar(Player player, float value)
    {
        if (GameMemory.Read<nint>(player.Address) != GameMemory.ExeBase + Offsets.Executable.PlayerClassTable)
        {
            return false;
        }

        GameMemory.Write(player.Address + Offsets.Player.ReviveBar, value);
        return true;
    }

    /// <summary>
    /// Sets the seconds a downed player has left before they die. False when the player is no longer in the game.
    /// </summary>
    public static bool UpdateBleedOutClock(Player player, float seconds)
    {
        if (GameMemory.Read<nint>(player.Address) != GameMemory.ExeBase + Offsets.Executable.PlayerClassTable)
        {
            return false;
        }

        GameMemory.Write(player.Address + Offsets.Player.BleedOutClock, seconds);
        return true;
    }

    /// <summary>
    /// Sets how long the bleed-out clock stays frozen; 0 lets it run again at once. False when the player is no longer in the game.
    /// </summary>
    public static bool UpdateBleedOutPause(Player player, float seconds)
    {
        if (GameMemory.Read<nint>(player.Address) != GameMemory.ExeBase + Offsets.Executable.PlayerClassTable)
        {
            return false;
        }

        GameMemory.Write(player.Address + Offsets.Player.BleedOutPause, seconds);
        return true;
    }

    /// <summary>
    /// From now on the game ignores these players' hits on the local player's revive bar and their revives of the local
    /// player (blockEveryone = every player's). Call it again whenever the list changes (every tick is fine). False when the
    /// patches cannot go in on this game build: then nobody is blocked.
    /// </summary>
    public static bool BlockRevivesFrom(Player local, IReadOnlyList<ulong> blockedHandles, bool blockEveryone)
    {
        const int MaxBlocked = 8; // the data block has room for 8 handles

        if (!InstallPatches())
            return false;

        // The handles first, then the count: the patches read the count first.
        int count = Math.Min(blockedHandles.Count, MaxBlocked);
        for (int index = 0; index < count; index++)
            *(ulong*)(data + DataBlocked + index * 8) = blockedHandles[index];
        Volatile.Write(ref *(int*)(data + DataBlockedCount), count);
        *(int*)(data + DataBlockEveryone) = blockEveryone ? 1 : 0;
        Volatile.Write(ref *(nint*)(data + DataLocal), local.Address);
        return true;
    }

    /// <summary>
    /// The game handles hits and revives as usual again (the patches stay in but let everything through).
    /// </summary>
    public static void AllowAllRevives()
    {
        if (data != 0)
        {
            Volatile.Write(ref *(int*)(data + DataBlockedCount), 0);
            Volatile.Write(ref *(nint*)(data + DataLocal), 0);
        }
    }

    /// <summary>
    /// What the blocking did since the game started (the counts only grow: compare with what you saw before). Null while
    /// nothing was ever blocked (the patches are not in).
    /// </summary>
    public static ReviveBlockCounts? GetReviveBlockCounts()
    {
        if (data == 0)
            return null;

        return new ReviveBlockCounts
        {
            HitsSeen = Volatile.Read(ref *(int*)(data + DataHitsOnLocal)),
            HitsBlocked = Volatile.Read(ref *(int*)(data + DataCancelled)),
            RevivesBlocked = Volatile.Read(ref *(int*)(data + DataRevivesBlocked)),
            DownedFramesChecked = Volatile.Read(ref *(int*)(data + DataCheckFrames)),
            HitsOnBlockedPlayers = Volatile.Read(ref *(int*)(data + DataCopiesKept)),
        };
    }

    /// <summary>
    /// Puts both patches into the game the first time it is called. False when they cannot be (the guard then stays off).
    /// The revive code is checked first, so on a game build we do not know neither patch goes in.
    /// </summary>
    private static bool InstallPatches()
    {
        if (data != 0)
            return true;
        if (installFailed)
            return false;

        if (!HasExpectedBytes(GameMemory.ExeBase + Offsets.GameFunctions.ReviveCheck, ReviveCheckSignature)
            || !HasExpectedBytes(GameMemory.ExeBase + Offsets.GameFunctions.ReviveNoEvent, NoEventSignature))
        {
            installFailed = true;
            Log.Error("[REVIVE-GUARD] the revive code's bytes do not match this game build: blocked players can revive");
            return false;
        }

        try
        {
            nint block = InstallHitPatch();
            InstallReviveCheckPatch(block);
            data = block;
        }
        catch (Exception error)
        {
            installFailed = true;
            Log.Error($"[REVIVE-GUARD] cannot install: {error.Message}");
            return false;
        }

        Log.Info("[REVIVE-GUARD] on: a blocked player's hit never touches the revive bar and their revive never starts the get-up (code detours, no breakpoint)");
        return true;
    }

    /// <summary>
    /// Patch 1, on the store of the new revive bar. Answers the data block both patches share.
    /// The code (assembled and checked with capstone, 2026-12-10), in order: victim == local? count it; a hitter (rsi >
    /// 0x10000) when everyone is blocked or its handle [rsi+8] is in the list -> cancel. Else hitter == local and the
    /// victim in the list -> cancel (display copy). Cancel = skip the store and the hit's pause (jump to exe+0x66DFFC); otherwise
    /// the game's own store runs and it goes on at exe+0x66DFCC. Flags and the registers it uses are saved.
    /// </summary>
    private static nint InstallHitPatch()
    {
        byte[] signature = [0xF3, 0x0F, 0x11, 0x8F, 0x14, 0x07, 0x00, 0x00]; // movss [rdi+0x714], xmm1: the game's store
        const int CodeData = 8, CodeSkip = 111, CodeBack = 139; // where the code takes the data block and its two jump targets

        byte[] code =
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
            0x3B, 0x50, 0x0C, 0x73, 0x24,                               // loop: cmp edx, [rax+DataBlockedCount]; jae store
            0x48, 0x3B, 0x4C, 0xD0, 0x10, 0x74, 0x04,                   // cmp rcx, [rax+rdx*8+DataBlocked]; je cancel
            0xFF, 0xC2, 0xEB, 0xF0,                                     // inc edx; jmp loop
            0xF0, 0x42, 0xFF, 0x04, 0x00,                               // cancel: lock inc dword [rax+r8]
            0x41, 0x58, 0x5A, 0x59, 0x58, 0x9D,                         // pop r8; pop rdx; pop rcx; pop rax; popfq
            0xFF, 0x25, 0x00, 0x00, 0x00, 0x00, 0, 0, 0, 0, 0, 0, 0, 0, // jmp [exe+0x66DFFC]
            0x41, 0x58, 0x5A, 0x59, 0x58, 0x9D,                         // store: pop r8; pop rdx; pop rcx; pop rax; popfq
            0xF3, 0x0F, 0x11, 0x8F, 0x14, 0x07, 0x00, 0x00,             // movss [rdi+0x714], xmm1 (the game's own store)
            0xFF, 0x25, 0x00, 0x00, 0x00, 0x00, 0, 0, 0, 0, 0, 0, 0, 0, // jmp [exe+0x66DFCC]
        ];

        nint hit = GameMemory.ExeBase + Offsets.GameFunctions.ReviveBarStore;

        // The targets go into the code before the copy: the jump to it is the last thing written.
        fixed (byte* bytes = code)
        {
            *(nint*)(bytes + CodeSkip) = GameMemory.ExeBase + Offsets.GameFunctions.ReviveHitAfterPause;
            *(nint*)(bytes + CodeBack) = hit + signature.Length;
        }

        (_, nint block) = CallSitePatcher.Detour(hit, signature, code, DataSize, CodeData);
        return block;
    }

    /// <summary>
    /// Patch 2, on the revive check (cmp byte [rbx+0x732], 0; rbx = the downed character), sharing patch 1's data block.
    /// Local player: count the frame; "revive completed" set and the reviver (else the last attacker) blocked (everyone, or in the list)
    /// -> count it and go to the no-event exit. Otherwise the replaced cmp runs and the je after it decides as before.
    /// </summary>
    private static void InstallReviveCheckPatch(nint block)
    {
        const int CodeData = 5, CodeNoEvent = 92, CodeBack = 116, CodeOwnData = 124;

        nint check = GameMemory.ExeBase + Offsets.GameFunctions.ReviveCheck;
        nint noEvent = GameMemory.ExeBase + Offsets.GameFunctions.ReviveNoEvent;

        byte[] code =
        [
            0x50, 0x51, 0x52,                                           // push rax; push rcx; push rdx
            0x48, 0xB8, 0, 0, 0, 0, 0, 0, 0, 0,                         // mov rax, data (the hit patch's block)
            0x48, 0x3B, 0x18, 0x75, 0x52,                               // cmp rbx, [rax+DataLocal]; jne original
            0xF0, 0xFF, 0x40, 0x60,                                     // lock inc dword [rax+DataCheckFrames]
            0x80, 0xBB, 0x32, 0x07, 0x00, 0x00, 0x00, 0x74, 0x45,       // cmp byte [rbx+0x732], 0; je original
            0x48, 0x8B, 0x8B, 0x28, 0x07, 0x00, 0x00,                   // mov rcx, [rbx+0x728] (reviver)
            0x48, 0x8D, 0x51, 0x01, 0x48, 0x83, 0xFA, 0x01, 0x77, 0x07, // lea rdx, [rcx+1]; cmp rdx, 1; ja who (not 0, not -1)
            0x48, 0x8B, 0x8B, 0xA0, 0x01, 0x00, 0x00,                   // mov rcx, [rbx+0x1A0] (last attacker)
            0x83, 0x78, 0x08, 0x00, 0x75, 0x12,                         // who: cmp dword [rax+DataBlockEveryone], 0; jne block
            0x31, 0xD2,                                                 // xor edx, edx
            0x3B, 0x50, 0x0C, 0x73, 0x20,                               // loop: cmp edx, [rax+DataBlockedCount]; jae original
            0x48, 0x3B, 0x4C, 0xD0, 0x10, 0x74, 0x04,                   // cmp rcx, [rax+rdx*8+DataBlocked]; je block
            0xFF, 0xC2, 0xEB, 0xF0,                                     // inc edx; jmp loop
            0xF0, 0xFF, 0x40, 0x64,                                     // block: lock inc dword [rax+DataRevivesBlocked]
            0x5A, 0x59, 0x58,                                           // pop rdx; pop rcx; pop rax
            0xFF, 0x25, 0x00, 0x00, 0x00, 0x00, 0, 0, 0, 0, 0, 0, 0, 0, // jmp [exe+0x67539F] (no event)
            0x5A, 0x59, 0x58,                                           // original: pop rdx; pop rcx; pop rax
            0x80, 0xBB, 0x32, 0x07, 0x00, 0x00, 0x00,                   // cmp byte [rbx+0x732], 0 (the game's own)
            0xFF, 0x25, 0x00, 0x00, 0x00, 0x00, 0, 0, 0, 0, 0, 0, 0, 0, // jmp [exe+0x675160] (its je)
            0, 0, 0, 0, 0, 0, 0, 0,                                     // this patch's own data block address (unused)
        ];

        fixed (byte* bytes = code)
        {
            *(nint*)(bytes + CodeData) = block;
            *(nint*)(bytes + CodeNoEvent) = noEvent;
            *(nint*)(bytes + CodeBack) = check + ReviveCheckSignature.Length;
        }

        CallSitePatcher.Detour(check, ReviveCheckSignature, code, sizeof(long), CodeOwnData);
    }

    /// <summary>
    /// True when the game has exactly these bytes at that address (the code we know, not a patched build).
    /// </summary>
    private static bool HasExpectedBytes(nint address, byte[] bytes)
    {
        for (int index = 0; index < bytes.Length; index++)
            if (GameMemory.Read<byte>(address + index) != bytes[index])
                return false;
        return true;
    }
}
