using System.Runtime.InteropServices;
using Nightclash.GameApi.Game;
using Nightclash.GameApi.Models;
using Nightclash.Shared;

namespace Nightclash.GameApi.Repositories;

/// <summary>
/// The expedition menu (the cards and Matchmaking Settings at the Roundtable) and its Commence button. What to do with a press,
/// which label the button shows and when it is locked is the Mod's (CommenceService, NumberOfPlayersService); this holds the hooks:
/// - The press (InstallCommencePress): a code detour (CallSitePatcher.Detour) on the first instruction after the prologue of the
///   Commence checks (mov rcx, [rip+..], 7 bytes), where r14 is the menu. Commence has a second path for a player in the game's
///   lobby (a party: menu state 2, exe+0x9ED090) that never reaches those checks; it starts with the same instruction and the
///   same dialog branch, so it gets the same detour, with the menu in rsi. The detour calls OnCommencePressed(menu). When the Mod
///   gives a text, the game goes to the checks' own branch that shows an OK dialog with text 506040 ("not fully installed",
///   never shown on an installed game) and returns; that text's offset slot is pointed at the Mod's text just before, so the
///   dialog says what happened. Otherwise the replaced instruction runs (with its absolute address) and the game goes on. Until
///   2026-12-11 this was a hardware breakpoint re-applied to every thread every 2 s, which suspended ~130 threads each time
///   (11-330 ms per pass, [PERF] log 2026-12-11): the hitches at the Roundtable and in matches.
/// - The lock (InstallCommenceLock): the button asks the game's CanCommence(menu) in three places, its press and two "greyed
///   out?" checks (= !CanCommence; Ghidra, 2026-12-15). When it answers false the press only plays the "cannot" sound. Those
///   three calls are pointed at OnCanCommence, which answers false while the Mod says locked.
/// - The texts (InstallMenuTexts): one detour on the first instruction of the game's CL_MenuText getter (edx = the text id).
///   That getter runs before Seamless Co-op's hook of the text lookup, so Seamless Co-op never sees the ids swapped here
///   (MEMORY_MAP "CL_MenuText getter"). Some ids are swapped for others in the detour itself (any thread may ask for a text). The
///   Commence button's four label ids are asked only by the button's label code (exe+0x9EF3F0, the only code with those ids,
///   read statically), where rbx is the expedition menu; for them the detour calls OnCommenceLabelAsked(menu, id).
/// The hooks run on the game thread, take no lock and never throw.
/// </summary>
public static unsafe class ExpeditionMenuRepository
{
    /// <summary>
    /// The replaced instruction of the Commence detours: mov rcx, [rip + disp32] (InstallCommencePress, CreateCommenceDetour).
    /// </summary>
    private const int CommenceReplacedLength = 7;

    /// <summary>
    /// mov [rsp+8], rcx at the CL_MenuText getter's entry on game 1.03.3 (push rbx; sub rsp, 0x30 follow): InstallMenuTexts,
    /// AddJumpBack.
    /// </summary>
    private static readonly byte[] TextGetterEntryBytes = [0x48, 0x89, 0x4C, 0x24, 0x08];

    private static Func<ExpeditionMenu, string?> commencePressed = static _ => null;
    private static bool pressInstalled, pressFailed;
    private static nint dialoguesTable, noticeSlot;
    private static readonly Dictionary<string, nint> noticeTexts = []; // the Mod's dialog texts, kept for the game: game thread only

    private static Func<bool> commenceLocked = static () => false;
    private static delegate* unmanaged<nint, byte> canCommence;
    private static bool lockInstalled;

    private static Func<ExpeditionMenu, int, int> commenceLabel = static (_, id) => id;
    private static bool menuTextsInstalled;

    /// <summary>
    /// Points the Commence press (and its party path) at OnCommencePressed. `whenPressed` is asked on the game thread at every
    /// press: the text of the dialog the game then shows instead of its own Commence, or null to let the game's Commence go on.
    /// Call it every tick until true: false while the text tables are not loaded, and for good when the game's code is not the
    /// one we know (the log says so; Commence then stays the game's).
    /// </summary>
    public static bool InstallCommencePress(Func<ExpeditionMenu, string?> whenPressed)
    {
        const int DialoguesCategory = 204; // CL_Dialogues
        const int NoticeTextId = 506040;
        byte[] checksBytes = [0x48, 0x8B, 0x0D, 0xA6, 0xFC, 0xA3, 0x03]; // first bytes at the detour on game 1.03.3
        byte[] noticeBytes = [0x48, 0x8D, 0x45, 0x50, 0x48, 0x89, 0x45, 0x58, 0xBA, 0xB8, 0xB8, 0x07, 0x00]; // and at the dialog branch

        if (pressInstalled)
            return true;
        if (pressFailed)
            return false;
        try
        {
            nint site = GameMemory.ExeBase + Offsets.GameFunctions.CommenceChecks;
            nint notice = GameMemory.ExeBase + Offsets.GameFunctions.CommenceNotice;
            if (!HasBytes(site, checksBytes) || !HasBytes(notice, noticeBytes))
            {
                pressFailed = true;
                Log.Error("[MATCHMAKING] the Commence checks do not match game 1.03.3: Commence stays vanilla, no matchmaking");
                return false;
            }

            (nint table, nint slot) = TextRepository.FindOffsetSlot(DialoguesCategory, NoticeTextId);
            if (table == 0 || slot == 0)
                return false; // the text tables are not loaded yet: try again next tick

            commencePressed = whenPressed;
            dialoguesTable = table;
            noticeSlot = slot;
            nint global = site + CommenceReplacedLength + GameMemory.Read<int>(site + 3); // read before the detour overwrites these bytes
            try
            {
                CallSitePatcher.Detour(site, checksBytes, CreateCommenceDetour(site, notice, 0x4C), sizeof(long), CommenceDetourData);
            }
            catch (Exception error) when (error is InvalidOperationException or ArgumentException)
            {
                pressFailed = true;
                Log.Error($"[MATCHMAKING] cannot install the Commence detour: {error.Message}");
                return false;
            }
            pressInstalled = true;
            Log.Info($"[MATCHMAKING] Commence presses are ours (detour at exe+0x{Offsets.GameFunctions.CommenceChecks:X})");
            InstallCommencePartyPath(global);
            return true;
        }
        catch (InvalidOperationException)
        {
            return false; // the game's memory cannot be read yet (a map load): next tick
        }
    }

    /// <summary>
    /// Startup: points the button's three CanCommence calls at OnCanCommence. `isLocked` is asked on the game thread whenever the
    /// button asks whether it may be pressed: true = the game's own "cannot press". Throws when the game's code is not the one we
    /// know (the button then stays as it is).
    /// </summary>
    public static void InstallCommenceLock(Func<bool> isLocked)
    {
        if (lockInstalled)
            return;
        commenceLocked = isLocked;
        nint canCommenceAddress = GameMemory.ExeBase + Offsets.GameFunctions.CanCommence;
        canCommence = (delegate* unmanaged<nint, byte>)canCommenceAddress;
        nint hook = (nint)(delegate* unmanaged<nint, byte>)&OnCanCommence;
        foreach (int site in (int[])[Offsets.CallSites.CommencePress, Offsets.CallSites.CommenceGreyedA, Offsets.CallSites.CommenceGreyedB])
            CallSitePatcher.Redirect(GameMemory.ExeBase + site, canCommenceAddress, hook);
        lockInstalled = true;
        Log.Info("[MATCHMAKING] the Commence button can be locked " +
                 $"(calls of exe+0x{Offsets.GameFunctions.CanCommence:X} at exe+0x{Offsets.CallSites.CommencePress:X}, " +
                 $"exe+0x{Offsets.CallSites.CommenceGreyedA:X}, exe+0x{Offsets.CallSites.CommenceGreyedB:X})");
    }

    /// <summary>
    /// Detours the CL_MenuText getter: each game text id in `shownInstead` shows the text id it maps to, and the Commence button's
    /// label ids (CommenceLabelText.GameIds) ask `commenceLabel(menu, id)` on the game thread for the id to show (`id` = the
    /// game's own). Install it only once those texts are loaded (TextRepository.IsTextLoaded), or the menu shows blanks. Throws
    /// when the detour cannot be made.
    /// </summary>
    public static void InstallMenuTexts(IReadOnlyDictionary<int, int> shownInstead, Func<ExpeditionMenu, int, int> commenceLabel)
    {
        if (menuTextsInstalled)
            return;
        ExpeditionMenuRepository.commenceLabel = commenceLabel;
        byte[] code = CreateMenuTextDetour(shownInstead, out int dataPointerAt);
        CallSitePatcher.Detour(GameMemory.ExeBase + Offsets.GameFunctions.MenuTextGetter, TextGetterEntryBytes, code, 0, dataPointerAt);
        menuTextsInstalled = true;
    }

    /// <summary>
    /// The cards chosen in the menu's expedition list (NightBossMenuParam rows), as many as fit in `cards`. The answer is how many
    /// there are; null when the menu cannot be read.
    /// </summary>
    public static int? GetChosenCards(ExpeditionMenu menu, Span<int> cards)
    {
        const int MaxCards = 20; // more than this = the list is not readable

        try
        {
            nint settings = GetSettings(menu);
            if (settings == 0)
                return null;
            nint begin = GameMemory.Read<nint>(settings + Offsets.ExpeditionSettings.TargetsBegin);
            nint end = GameMemory.Read<nint>(settings + Offsets.ExpeditionSettings.TargetsEnd);
            long length = (end - begin) / 4;
            if (length is < 0 or > MaxCards)
                return null;
            for (int index = 0; index < length && index < cards.Length; index++)
                cards[index] = GameMemory.Read<int>(begin + index * 4);
            return (int)length;
        }
        catch (InvalidOperationException)
        {
            return null;
        }
    }

    /// <summary>
    /// Matchmaking Settings > Number of Players: 1 (Solo), 2 or 3. Null when the menu cannot be read.
    /// </summary>
    public static int? GetNumberOfPlayers(ExpeditionMenu menu)
    {
        try
        {
            nint settings = GetSettings(menu);
            if (settings == 0)
                return null;
            return GameMemory.Read<byte>(settings + Offsets.ExpeditionSettings.NumberOfPlayers) switch
            {
                1 => 2,
                0 => 3,
                _ => 1,
            };
        }
        catch (InvalidOperationException)
        {
            return null;
        }
    }

    /// <summary>
    /// GAME THREAD. Sets Number of Players to `players` (1, 2 or 3): what the game's own list does, in the menu and in the choice the
    /// game remembers for the next time the menu opens. False when either cannot be read.
    /// </summary>
    public static bool UpdateNumberOfPlayers(ExpeditionMenu menu, int players)
    {
        try
        {
            nint settings = GetSettings(menu);
            nint gameDataMan = GameMemory.Read<nint>(GameMemory.ExeBase + Offsets.Executable.GameDataMan);
            nint choices = gameDataMan == 0 ? 0 : GameMemory.Read<nint>(gameDataMan + Offsets.GameDataMan.MenuChoices);
            if (settings == 0 || choices == 0)
            {
                return false;
            }

            // Only 0, 1 and 2 exist: anything else is not the remembered choice.
            const byte HighestValue = 2;
            if (GameMemory.Read<byte>(choices + Offsets.MenuChoices.NumberOfPlayers) > HighestValue)
            {
                return false;
            }

            byte value = (byte)(players switch { 2 => 1, 3 => 0, _ => 2 });
            GameMemory.Write(settings + Offsets.ExpeditionSettings.NumberOfPlayers, value);
            GameMemory.Write(choices + Offsets.MenuChoices.NumberOfPlayers, value);
            return true;
        }
        catch (InvalidOperationException)
        {
            return false;
        }
    }

    /// <summary>
    /// The matchmaking settings the menu edits, 0 when there are none.
    /// </summary>
    private static nint GetSettings(ExpeditionMenu menu) =>
        menu.Address == 0 ? 0 : GameMemory.Read<nint>(menu.Address + Offsets.ExpeditionMenu.Settings);

    // ---- The Commence press ----

    /// <summary>
    /// The party path (a player in the game's lobby). A failure here leaves the solo path working: a party's Commence on our card
    /// is then the game's own expedition, as before.
    /// </summary>
    private static void InstallCommencePartyPath(nint checksGlobal)
    {
        byte[] partyChecksBytes = [0x48, 0x8B, 0x0D, 0xF6, 0x17, 0xA4, 0x03]; // first bytes on game 1.03.3
        byte[] partyNoticeBytes = [0x48, 0x8D, 0x45, 0x77, 0x48, 0x89, 0x45, 0x7F, 0xBA, 0xB8, 0xB8, 0x07, 0x00];

        nint site = GameMemory.ExeBase + Offsets.GameFunctions.CommencePartyChecks;
        nint notice = GameMemory.ExeBase + Offsets.GameFunctions.CommencePartyNotice;
        try
        {
            if (!HasBytes(site, partyChecksBytes) || !HasBytes(notice, partyNoticeBytes) ||
                site + CommenceReplacedLength + GameMemory.Read<int>(site + 3) != checksGlobal)
            {
                Log.Error("[MATCHMAKING] Commence's party path does not match game 1.03.3: a party's Commence stays vanilla");
                return;
            }
            CallSitePatcher.Detour(site, partyChecksBytes, CreateCommenceDetour(site, notice, 0x48), sizeof(long), CommenceDetourData);
            Log.Info($"[MATCHMAKING] Commence in a party is ours too (detour at exe+0x{Offsets.GameFunctions.CommencePartyChecks:X})");
        }
        catch (Exception error) when (error is InvalidOperationException or ArgumentException)
        {
            Log.Error($"[MATCHMAKING] cannot install the party Commence detour: {error.Message}");
        }
    }

    /// <summary>
    /// The Commence detour (stack 16-aligned at the site: 5 pushes + sub 0x110 after the call). Saves rax, rcx, rdx, r8-r11 and
    /// xmm0-xmm5, calls OnCommencePressed(r14) with 0x20 bytes of shadow space, restores them; a non-zero answer jumps to the
    /// notice branch, zero runs the replaced instruction (mov rcx, [global]) and jumps back after it. The positions of the parts
    /// CreateCommenceDetour fills in follow.
    /// </summary>
    private static readonly byte[] CommenceDetourCode =
    [
        0x50, 0x51, 0x52, 0x41, 0x50, 0x41, 0x51, 0x41, 0x52, 0x41, 0x53, // push rax, rcx, rdx, r8, r9, r10, r11
        0x48, 0x81, 0xEC, 0x88, 0x00, 0x00, 0x00,                         // sub rsp, 0x88
        0xF3, 0x0F, 0x7F, 0x44, 0x24, 0x20,                               // movdqu [rsp+0x20], xmm0
        0xF3, 0x0F, 0x7F, 0x4C, 0x24, 0x30,                               // movdqu [rsp+0x30], xmm1
        0xF3, 0x0F, 0x7F, 0x54, 0x24, 0x40,                               // movdqu [rsp+0x40], xmm2
        0xF3, 0x0F, 0x7F, 0x5C, 0x24, 0x50,                               // movdqu [rsp+0x50], xmm3
        0xF3, 0x0F, 0x7F, 0x64, 0x24, 0x60,                               // movdqu [rsp+0x60], xmm4
        0xF3, 0x0F, 0x7F, 0x6C, 0x24, 0x70,                               // movdqu [rsp+0x70], xmm5
        0x4C, 0x89, 0xF1,                                                 // mov rcx, r14 (the party path: mov rcx, rsi)
        0x48, 0xB8, 0, 0, 0, 0, 0, 0, 0, 0,                               // mov rax, OnCommencePressed
        0xFF, 0xD0,                                                       // call rax
        0xF3, 0x0F, 0x6F, 0x44, 0x24, 0x20,                               // movdqu xmm0, [rsp+0x20]
        0xF3, 0x0F, 0x6F, 0x4C, 0x24, 0x30,                               // movdqu xmm1, [rsp+0x30]
        0xF3, 0x0F, 0x6F, 0x54, 0x24, 0x40,                               // movdqu xmm2, [rsp+0x40]
        0xF3, 0x0F, 0x6F, 0x5C, 0x24, 0x50,                               // movdqu xmm3, [rsp+0x50]
        0xF3, 0x0F, 0x6F, 0x64, 0x24, 0x60,                               // movdqu xmm4, [rsp+0x60]
        0xF3, 0x0F, 0x6F, 0x6C, 0x24, 0x70,                               // movdqu xmm5, [rsp+0x70]
        0x48, 0x81, 0xC4, 0x88, 0x00, 0x00, 0x00,                         // add rsp, 0x88
        0x85, 0xC0,                                                       // test eax, eax
        0x41, 0x5B, 0x41, 0x5A, 0x41, 0x59, 0x41, 0x58, 0x5A, 0x59, 0x58, // pop r11, r10, r9, r8, rdx, rcx, rax
        0x75, 0x1B,                                                       // jnz notice
        0x48, 0xB9, 0, 0, 0, 0, 0, 0, 0, 0,                               // mov rcx, global (the replaced instruction's address)
        0x48, 0x8B, 0x09,                                                 // mov rcx, [rcx]
        0xFF, 0x25, 0x00, 0x00, 0x00, 0x00, 0, 0, 0, 0, 0, 0, 0, 0,       // jmp [back]
        0xFF, 0x25, 0x00, 0x00, 0x00, 0x00, 0, 0, 0, 0, 0, 0, 0, 0,       // notice: jmp [notice branch]
        0, 0, 0, 0, 0, 0, 0, 0,                                           // the data block's address (unused)
    ];
    private const int CommenceDetourMenuRegister = 54, CommenceDetourHook = 59, CommenceDetourGlobal = 129, CommenceDetourBack = 146,
        CommenceDetourNotice = 160, CommenceDetourData = 168;

    /// <summary>
    /// The Commence detour's code for one site. menuRex: 0x4C = mov rcx, r14; 0x48 = mov rcx, rsi (both 89 F1).
    /// </summary>
    private static byte[] CreateCommenceDetour(nint site, nint notice, byte menuRex)
    {
        // The replaced instruction is mov rcx, [rip + disp32]: its absolute address goes into the detour.
        nint global = site + CommenceReplacedLength + GameMemory.Read<int>(site + 3);
        byte[] code = (byte[])CommenceDetourCode.Clone();
        code[CommenceDetourMenuRegister] = menuRex;
        BitConverter.TryWriteBytes(code.AsSpan(CommenceDetourHook), (long)(nint)(delegate* unmanaged<nint, int>)&OnCommencePressed);
        BitConverter.TryWriteBytes(code.AsSpan(CommenceDetourGlobal), (long)global);
        BitConverter.TryWriteBytes(code.AsSpan(CommenceDetourBack), (long)(site + CommenceReplacedLength));
        BitConverter.TryWriteBytes(code.AsSpan(CommenceDetourNotice), (long)notice);
        return code;
    }

    /// <summary>
    /// GAME THREAD, from the detour, on every run of the Commence checks: 1 = the Mod's (the notice dialog shows its text), 0 =
    /// the game's own Commence goes on.
    /// </summary>
    [UnmanagedCallersOnly]
    private static int OnCommencePressed(nint menu)
    {
        try
        {
            if (commencePressed(new ExpeditionMenu { Address = menu }) is not { } text)
                return 0;

            // Made once per text and never freed: the game reads it while the dialog is open.
            if (!noticeTexts.TryGetValue(text, out nint unmanagedText))
            {
                unmanagedText = Marshal.StringToHGlobalUni(text);
                noticeTexts[text] = unmanagedText;
            }
            GameMemory.Write(noticeSlot, (long)unmanagedText - (long)dialoguesTable);
            return 1;
        }
        catch (Exception)
        {
            return 0; // an unreadable menu: let the game's own Commence run
        }
    }

    // ---- The lock ----

    [UnmanagedCallersOnly]
    private static byte OnCanCommence(nint menu)
    {
        try
        {
            return commenceLocked() ? (byte)0 : canCommence(menu);
        }
        catch (Exception)
        {
            return canCommence(menu);
        }
    }

    // ---- The texts ----

    /// <summary>
    /// GAME THREAD, from the text detour, each time the Commence button asks for its text: the text id it gets.
    /// </summary>
    [UnmanagedCallersOnly]
    private static int OnCommenceLabelAsked(nint menu, int id)
    {
        try
        {
            return commenceLabel(new ExpeditionMenu { Address = menu }, id);
        }
        catch (Exception)
        {
            return id; // an unreadable menu: the game's own label
        }
    }

    /// <summary>
    /// cmp edx, Commence id; je to the call block (four times); then cmp edx, game id; jne +5; mov edx, shown id (once per
    /// swap); the replaced mov [rsp+8], rcx; jmp back after it. The call block (after that, too far for the short jumps to skip
    /// it): save the volatile registers, call OnCommenceLabelAsked(rbx, edx), put its result in the saved rdx, restore, then its
    /// own copy of the replaced instruction and jump back. Last, 8 unused bytes for the data pointer (the detour needs no data).
    /// At the getter's entry rsp is 8 past a 16 boundary: 7 pushes and sub 0x80 align it for the call.
    /// </summary>
    private static byte[] CreateMenuTextDetour(IReadOnlyDictionary<int, int> shownInstead, out int dataPointerAt)
    {
        var code = new List<byte>();
        var toCall = new List<int>(); // rel8 slots of the jumps to the call block
        foreach (int id in CommenceLabelText.GameIds)
        {
            code.AddRange([0x81, 0xFA, .. BitConverter.GetBytes(id)]); // cmp edx, imm32
            code.AddRange([0x74, 0x00]);                                // je the call block
            toCall.Add(code.Count - 1);
        }

        foreach ((int game, int shown) in shownInstead)
        {
            code.AddRange([0x81, 0xFA, .. BitConverter.GetBytes(game)]); // cmp edx, imm32
            code.AddRange([0x75, 0x05]);                                  // jne past the mov
            code.AddRange([0xBA, .. BitConverter.GetBytes(shown)]);       // mov edx, imm32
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
        code.AddRange([0x48, 0xB8, .. BitConverter.GetBytes((long)(nint)(delegate* unmanaged<nint, int, int>)&OnCommenceLabelAsked)]); // mov rax, imm64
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
    private static void AddJumpBack(List<byte> code)
    {
        code.AddRange(TextGetterEntryBytes);
        code.AddRange([0xFF, 0x25, 0x00, 0x00, 0x00, 0x00]);
        code.AddRange(BitConverter.GetBytes((long)(GameMemory.ExeBase + Offsets.GameFunctions.MenuTextGetter + TextGetterEntryBytes.Length)));
    }

    private static bool HasBytes(nint address, byte[] expected)
    {
        for (int index = 0; index < expected.Length; index++)
            if (GameMemory.Read<byte>(address + index) != expected[index])
                return false;
        return true;
    }
}
