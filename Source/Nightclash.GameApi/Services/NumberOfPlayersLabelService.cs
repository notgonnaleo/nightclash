using System.Runtime.InteropServices;
using Nightclash.GameApi.Game;
using Nightclash.GameApi.Repositories;
using Nightclash.Shared;

namespace Nightclash.GameApi.Services;

/// <summary>
/// The expedition menu's texts that depend on our queues, from one detour on the first instruction of the game's CL_MenuText
/// getter (edx = the text id). That getter runs before Seamless Co-op's hook of the text lookup, so Seamless Co-op never sees
/// the ids swapped here (MEMORY_MAP "CL_MenuText getter", seen in game and on two PCs with the old build's breakpoint).
/// - Matchmaking Settings > Number of Players reads Solo / Duo / Trio: the game's three value ids (One / Two / Three players,
///   which Seamless Co-op turns into "Solo Mission" / "Up to 6 players") become ours. Plain code: any thread may ask for a text.
/// - The Commence button: its four label ids are asked only by the button's label code (exe+0x9EF3F0, the only code with those
///   ids, read statically), where rbx is the expedition menu (its settings at [rbx+0xFC8]). For them the detour calls OnCommenceLabel
///   (menu, id), which picks the label (CommenceService.CommenceLabel) and, in a party, keeps Number of Players at the party's size.
/// Installed only once our texts are loaded (the game data package): without them the row and the button would be blank.
/// </summary>
public static class NumberOfPlayersLabelService
{
    // mov [rsp+8], rcx at the getter's entry on game 1.03.3 (push rbx; sub rsp, 0x30 follow).
    static readonly byte[] GetterEntryBytes = [0x48, 0x89, 0x4C, 0x24, 0x08];
    const long RetryEveryMs = 2000;

    static bool installed, failed;
    static long nextTryMs;

    /// <summary>
    /// Main loop, every tick once the game is up: installs the detour once our texts are there, then reports what the menu side did.
    /// </summary>
    public static void Update()
    {
        if (installed)
        {
            Report();
            return;
        }
        if (failed)
            return;
        long now = Environment.TickCount64;
        if (now < nextTryMs)
            return;
        nextTryMs = now + RetryEveryMs;
        try
        {
            foreach (int id in (int[])[NumberOfPlayersText.Solo, NumberOfPlayersText.Duo, NumberOfPlayersText.Trio,
                         CommenceLabelText.StopSearching, CommenceLabelText.FindArenaMatch, CommenceLabelText.FindBattleRoyaleMatch,
                         CommenceLabelText.FindFreeForAllMatch, CommenceLabelText.WaitingForPartyHost, CommenceLabelText.SearchingWithParty, CommenceLabelText.MatchFoundStarting])
                if (TextRepository.FindText(id) == 0)
                    return; // the text tables are not loaded yet, or the game data package is missing: the game's labels stay
        }
        catch (InvalidOperationException)
        {
            return; // the tables cannot be read yet (a map load): next try
        }

        try
        {
            byte[] code = DetourCode(out int dataPointerAt);
            CallSitePatcher.Detour(GameMemory.ExeBase + Offsets.GameFunctions.MenuTextGetter, GetterEntryBytes, code, 0, dataPointerAt);
            installed = true;
            Log.Info($"[MATCHMAKING] Number of Players shows Solo / Duo / Trio, Commence reads Find / Stop Searching on our cards " +
                     $"(detour at exe+0x{Offsets.GameFunctions.MenuTextGetter:X})");
        }
        catch (InvalidOperationException error)
        {
            failed = true;
            Log.Error($"[MATCHMAKING] Number of Players and Commence keep the game's labels: {error.Message}");
        }
    }

    // ---- The menu side (GAME THREAD, from the detour) ----

    const long NewVisitAfterMs = 2000; // no label asked for this long: the menu was closed, the next ask is a new visit

    static nint visitMenu;
    static long lastAskMs;
    static int keptSize; // the party size Number of Players was kept at in this visit (0 = not yet)
    static int labelAsks, presets, blocks, lastSet;
    static int reportedAsks, reportedPresets, reportedBlocks;

    /// <summary>
    /// GAME THREAD, from the detour, each time the Commence button asks for its text: the text id it gets.
    /// </summary>
    [UnmanagedCallersOnly]
    static int OnCommenceLabel(nint menu, int id)
    {
        try
        {
            Interlocked.Increment(ref labelAsks);
            KeepPartySize(menu);
            return CommenceService.CommenceLabel(menu, id);
        }
        catch (Exception)
        {
            return id; // an unreadable menu: the game's own label
        }
    }

    /// <summary>
    /// In a party of 2 or 3, idle, as its host: Number of Players is at least the party's size (a larger team is filled with random
    /// players). Raised to the party's size when the menu opens with less; a lower choice later in the visit is put back and the
    /// player is told (Commence refuses it anyway).
    /// </summary>
    static void KeepPartySize(nint menu)
    {
        long now = Environment.TickCount64;
        if (menu != visitMenu || now - lastAskMs > NewVisitAfterMs)
        {
            visitMenu = menu;
            keptSize = 0;
        }
        lastAskMs = now;

        int party = CommenceService.PartySize;
        if (CommenceService.CurrentPhase != CommenceService.Phase.Idle || CommenceService.PartyMember || party is < 2 or > 3 ||
            !CommenceService.OnQueueCard(menu))
            return; // a vanilla card keeps the game's own Number of Players
        if (CommenceService.ReadTeamSize(menu) < party)
        {
            CommenceService.WriteTeamSize(menu, party);
            Volatile.Write(ref lastSet, party);
            if (keptSize == party)
                Interlocked.Increment(ref blocks);
            else
                Interlocked.Increment(ref presets);
        }
        keptSize = party;
    }

    /// <summary>
    /// Main loop: logs what the menu side did and tells the player when a choice was put back.
    /// </summary>
    static void Report()
    {
        int asks = Volatile.Read(ref labelAsks), preset = Volatile.Read(ref presets), blocked = Volatile.Read(ref blocks);
        string size = Volatile.Read(ref lastSet) == 3 ? "Trio" : "Duo";
        if (reportedAsks == 0 && asks > 0)
            Log.Info("[MATCHMAKING] the Commence button asked for its label (first time)");
        reportedAsks = asks;
        if (preset != reportedPresets)
        {
            reportedPresets = preset;
            Log.Info($"[MATCHMAKING] Number of Players set to {size} (the party's size) as the menu opened");
        }
        if (blocked != reportedBlocks)
        {
            reportedBlocks = blocked;
            Log.Info($"[MATCHMAKING] Number of Players put back to {size}: a party searches with at least its own size");
            ToastService.Show(size == "Trio" ? "Your party has 3 players: Number of Players stays Trio"
                : "Your party has 2 players: choose Duo or Trio");
        }
    }

    // ---- The detour ----

    /// <summary>
    /// cmp edx, Commence id; je to the call block (four times); then cmp edx, game id; jne +5; mov edx, our id (Number of Players,
    /// three times); the replaced mov [rsp+8], rcx; jmp back after it. The call block (after that, too far for the short jumps to
    /// skip it): save the volatile registers, call OnCommenceLabel(rbx, edx), put its result in the saved rdx, restore, then its own
    /// copy of the replaced instruction and jump back. Last, 8 unused bytes for the data pointer (the detour needs no data). At the
    /// getter's entry rsp is 8 past a 16 boundary: 7 pushes and sub 0x80 align it for the call.
    /// </summary>
    static unsafe byte[] DetourCode(out int dataPointerAt)
    {
        var code = new List<byte>();
        var toCall = new List<int>(); // rel8 slots of the jumps to the call block
        foreach (int id in CommenceLabelText.GameIds)
        {
            code.AddRange([0x81, 0xFA, .. BitConverter.GetBytes(id)]); // cmp edx, imm32
            code.AddRange([0x74, 0x00]);                                // je the call block
            toCall.Add(code.Count - 1);
        }

        foreach (var (game, ours) in new[]
                 {
                     (NumberOfPlayersText.GameOne, NumberOfPlayersText.Solo),
                     (NumberOfPlayersText.GameTwo, NumberOfPlayersText.Duo),
                     (NumberOfPlayersText.GameThree, NumberOfPlayersText.Trio),
                 })
        {
            code.AddRange([0x81, 0xFA, .. BitConverter.GetBytes(game)]); // cmp edx, imm32
            code.AddRange([0x75, 0x05]);                                  // jne past the mov
            code.AddRange([0xBA, .. BitConverter.GetBytes(ours)]);        // mov edx, imm32
        }
        AddJumpBack(code);

        foreach (int slot in toCall)
        {
            int distance = code.Count - (slot + 1);
            if (distance > 127)
                throw new InvalidOperationException($"the detour's jump to its call block is {distance} bytes, more than a short jump");
            code[slot] = (byte)distance;
        }
        code.AddRange([0x50, 0x51, 0x52, 0x41, 0x50, 0x41, 0x51, 0x41, 0x52, 0x41, 0x53]); // push rax, rcx, rdx, r8, r9, r10, r11
        code.AddRange([0x48, 0x81, 0xEC, 0x80, 0x00, 0x00, 0x00]);                     // sub rsp, 0x80
        for (int xmm = 0; xmm < 6; xmm++)
            code.AddRange([0xF3, 0x0F, 0x7F, (byte)(0x44 | (xmm << 3)), 0x24, (byte)(0x20 + xmm * 0x10)]); // movdqu [rsp+..], xmmN
        code.AddRange([0x48, 0x89, 0xD9]);                                              // mov rcx, rbx (the menu); edx = the id
        code.AddRange([0x48, 0xB8, .. BitConverter.GetBytes((long)(nint)(delegate* unmanaged<nint, int, int>)&OnCommenceLabel)]); // mov rax, imm64
        code.AddRange([0xFF, 0xD0]);                                                    // call rax
        code.AddRange([0x89, 0xC0]);                                                    // mov eax, eax
        code.AddRange([0x48, 0x89, 0x84, 0x24, 0xA0, 0x00, 0x00, 0x00]);               // mov [rsp+0xA0], rax (the saved rdx)
        for (int xmm = 0; xmm < 6; xmm++)
            code.AddRange([0xF3, 0x0F, 0x6F, (byte)(0x44 | (xmm << 3)), 0x24, (byte)(0x20 + xmm * 0x10)]); // movdqu xmmN, [rsp+..]
        code.AddRange([0x48, 0x81, 0xC4, 0x80, 0x00, 0x00, 0x00]);                     // add rsp, 0x80
        code.AddRange([0x41, 0x5B, 0x41, 0x5A, 0x41, 0x59, 0x41, 0x58, 0x5A, 0x59, 0x58]); // pop r11, r10, r9, r8, rdx, rcx, rax
        AddJumpBack(code);

        dataPointerAt = code.Count;
        code.AddRange(new byte[8]);
        return [.. code];
    }

    /// <summary>
    /// The replaced mov [rsp+8], rcx and jmp [rip] back to the getter right after it.
    /// </summary>
    static void AddJumpBack(List<byte> code)
    {
        code.AddRange(GetterEntryBytes);
        code.AddRange([0xFF, 0x25, 0x00, 0x00, 0x00, 0x00]);
        code.AddRange(BitConverter.GetBytes((long)(GameMemory.ExeBase + Offsets.GameFunctions.MenuTextGetter + GetterEntryBytes.Length)));
    }
}
