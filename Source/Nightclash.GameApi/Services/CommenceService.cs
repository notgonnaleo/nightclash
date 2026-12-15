using System.Runtime.InteropServices;
using Nightclash.GameApi.Game;
using Nightclash.GameApi.Repositories;

namespace Nightclash.GameApi.Services;

/// <summary>
/// The Commence button of the expedition menu, on the Arena or Battle Royale card, runs our matchmaking instead of a solo expedition:
/// Commence starts the search, Commence again stops it, and once a match is found it only says the match starts by itself.
/// Any other card is left to the game.
/// How: a code detour (CallSitePatcher.Detour) on the first instruction after the prologue of the Commence checks
/// (mov rcx, [rip+..], 7 bytes), where r14 is the menu. Commence has a second path for a player in the game's lobby (a party:
/// menu state 2, exe+0x9ED090) that never reaches those checks; it starts with the same instruction and the same dialog branch,
/// so it gets the same detour, with the menu in rsi. Without it a party's Commence on our card ran the game's own expedition. The detour saves the volatile registers and calls OnCommence(menu).
/// For ours it records the request and the game goes to the checks' own branch that shows an OK dialog with text 506040
/// ("not fully installed", never shown on an installed game) and returns; that text's offset slot is pointed at our own line
/// just before, so the dialog says what happened. Otherwise the replaced instruction runs (with its absolute address) and the
/// game goes on. Until 2026-12-11 this was a hardware breakpoint re-applied to every thread every 2 s, which suspended
/// ~130 threads each time (11-330 ms per pass, [PERF] log 2026-12-11): the hitches at the Roundtable and in matches.
/// OnCommence runs on the game thread, takes no lock and never throws.
/// </summary>
public static unsafe class CommenceService
{
    public enum Request { None, StartSearch, StartBattleRoyaleSearch, StopSearch }

    /// <summary>
    /// What the matchmaking is doing, as the handler needs it (MatchmakingModule writes it).
    /// </summary>
    public enum Phase { Idle, Searching, Matched, InRoom }

    const int DialoguesCategory = 204; // CL_Dialogues
    const int NoticeTextId = 506040;

    // First bytes at the breakpoint and at the dialog branch on game 1.03.3.
    static readonly byte[] CommenceChecksBytes = [0x48, 0x8B, 0x0D, 0xA6, 0xFC, 0xA3, 0x03];
    static readonly byte[] CommenceNoticeBytes = [0x48, 0x8D, 0x45, 0x50, 0x48, 0x89, 0x45, 0x58, 0xBA, 0xB8, 0xB8, 0x07, 0x00];
    static readonly byte[] PartyChecksBytes = [0x48, 0x8B, 0x0D, 0xF6, 0x17, 0xA4, 0x03];
    static readonly byte[] PartyNoticeBytes = [0x48, 0x8D, 0x45, 0x77, 0x48, 0x89, 0x45, 0x7F, 0xBA, 0xB8, 0xB8, 0x07, 0x00];

    /// <summary>
    /// The detour (stack 16-aligned at the site: 5 pushes + sub 0x110 after the call). Saves rax, rcx, rdx, r8-r11 and
    /// xmm0-xmm5, calls OnCommence(r14) with 0x20 bytes of shadow space, restores them; a non-zero answer jumps to the notice
    /// branch, zero runs the replaced instruction (mov rcx, [global]) and jumps back after it.
    /// </summary>
    static readonly byte[] DetourCode =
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
        0x48, 0xB8, 0, 0, 0, 0, 0, 0, 0, 0,                               // mov rax, OnCommence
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
    const int CodeMenuRegister = 54, CodeHook = 59, CodeGlobal = 129, CodeBack = 146, CodeNotice = 160, CodeData = 168;
    const int ReplacedLength = 7;

    /// <summary>
    /// The card row the Arena is started from (Nightclash.Tools ExpeditionCards.ArenaRow).
    /// </summary>
    public const int ArenaCardRow = Nightclash.Shared.ModFlags.GameFlags.ExpeditionCards.ArenaRow;
    public const int BattleRoyaleCardRow = Nightclash.Shared.ModFlags.GameFlags.ExpeditionCards.BattleRoyaleRow;

    static nint checksAddress, noticeAddress, dialoguesTable, noticeSlot;
    static nint stoppedText, matchedText, inRoomText, partyMemberText;
    // The searching texts, by team size - 1 (Solo, Duo, Trio).
    static nint[] arenaSearchingTexts = [], battleRoyaleSearchingTexts = [];

    public static volatile Phase CurrentPhase = Phase.Idle;

    /// <summary>
    /// This game is in a party whose host is someone else (MatchmakingModule writes it): its Commence starts no search.
    /// </summary>
    public static volatile bool PartyMember;
    static int pendingRequest;

    /// <summary>
    /// The team size of the last search request: 1 Solo, 2 Duo, 3 Trio (Matchmaking Settings > Number of Players).
    /// </summary>
    public static int RequestedTeamSize => Volatile.Read(ref requestedTeamSize);
    static int requestedTeamSize = 1;

    // What the handler saw, for the log (written on the game thread, read by the main loop).
    static int hits, loggedHits;
    static long lastCards; // the first 4 chosen cards, 16 bits each (0xFFFF = none)
    static int lastCardCount = -1; // -1 = the menu could not be read

    /// <summary>
    /// The request a Commence press made since the last call (main loop).
    /// </summary>
    public static Request TakeRequest() => (Request)Interlocked.Exchange(ref pendingRequest, (int)Request.None);

    /// <summary>
    /// Main loop, every tick once the game is up: finds the dialog text slot and installs the detour once, then only logs the
    /// presses. False while it cannot work yet (the text tables are not loaded).
    /// </summary>
    public static bool Update()
    {
        if (checksAddress == 0)
        {
            if (!Install())
                return false;
        }

        int seen = Volatile.Read(ref hits);
        if (seen != loggedHits)
        {
            loggedHits = seen;
            var cards = new List<int>();
            for (int index = 0; index < Math.Min(lastCardCount, 4); index++)
                cards.Add((int)((lastCards >> (index * 16)) & 0xFFFF));
            Log.Info($"[MATCHMAKING] Commence pressed (hit {seen}): {(lastCardCount < 0 ? "menu not readable" : $"{lastCardCount} card(s) [{string.Join(", ", cards)}]")}, " +
                     $"phase {CurrentPhase}");
        }
        return true;
    }

    static bool installFailed;

    static bool Install()
    {
        if (installFailed)
            return false;
        try
        {
            if (!Matches(GameMemory.ExeBase + Offsets.GameFunctions.CommenceChecks, CommenceChecksBytes) ||
                !Matches(GameMemory.ExeBase + Offsets.GameFunctions.CommenceNotice, CommenceNoticeBytes))
            {
                installFailed = true;
                Log.Error("[MATCHMAKING] the Commence checks do not match game 1.03.3: Commence stays vanilla, no matchmaking");
                return false;
            }

            (nint table, nint slot) = TextRepository.FindOffsetSlot(DialoguesCategory, NoticeTextId);
            if (table == 0 || slot == 0)
                return false; // the text tables are not loaded yet: try again next tick

            arenaSearchingTexts =
            [
                Marshal.StringToHGlobalUni("Arena: searching for an opponent.\nYou will be told when the match is found.\nTo stop, press Commence again."),
                Marshal.StringToHGlobalUni("Arena Duo (2 vs 2): searching for players.\nYour party queues together; a missing teammate is found for you.\nTo stop, press Commence again."),
                Marshal.StringToHGlobalUni("Arena Trio (3 vs 3): searching for players.\nYour party queues together; missing teammates are found for you.\nTo stop, press Commence again."),
            ];
            battleRoyaleSearchingTexts =
            [
                Marshal.StringToHGlobalUni("Battle Royale: searching for players.\nYou will be told when the match is found.\nTo stop, press Commence again."),
                Marshal.StringToHGlobalUni("Battle Royale Duo: searching for players.\nYour party queues together; a missing teammate is found for you.\nTo stop, press Commence again."),
                Marshal.StringToHGlobalUni("Battle Royale Trio: searching for players.\nYour party queues together; missing teammates are found for you.\nTo stop, press Commence again."),
            ];
            stoppedText = Marshal.StringToHGlobalUni("Stopped searching.");
            matchedText = Marshal.StringToHGlobalUni("Match found.\nThe match starts by itself.");
            inRoomText = Marshal.StringToHGlobalUni("You are in a custom match room.\nLeave it to search for a match.");
            partyMemberText = Marshal.StringToHGlobalUni("Your party's host searches for the whole party.\nYou follow it when it presses Commence.");

            dialoguesTable = table;
            noticeSlot = slot;
            noticeAddress = GameMemory.ExeBase + Offsets.GameFunctions.CommenceNotice;
            nint site = GameMemory.ExeBase + Offsets.GameFunctions.CommenceChecks;
            try
            {
                CallSitePatcher.Detour(site, CommenceChecksBytes, DetourFor(site, noticeAddress, 0x4C), sizeof(long), CodeData);
            }
            catch (Exception error) when (error is InvalidOperationException or ArgumentException)
            {
                installFailed = true;
                Log.Error($"[MATCHMAKING] cannot install the Commence detour: {error.Message}");
                return false;
            }
            checksAddress = site;
            Log.Info($"[MATCHMAKING] Commence on the Arena and Battle Royale cards is ours (detour at exe+0x{Offsets.GameFunctions.CommenceChecks:X})");
            InstallPartyPath();
            return true;
        }
        catch (InvalidOperationException)
        {
            return false;
        }
    }

    /// <summary>
    /// The party path (a player in the game's lobby). A failure here leaves the solo path working: a party's Commence on our card
    /// is then the game's own expedition, as before.
    /// </summary>
    static void InstallPartyPath()
    {
        nint site = GameMemory.ExeBase + Offsets.GameFunctions.CommencePartyChecks;
        nint notice = GameMemory.ExeBase + Offsets.GameFunctions.CommencePartyNotice;
        try
        {
            if (!Matches(site, PartyChecksBytes) || !Matches(notice, PartyNoticeBytes) ||
                site + ReplacedLength + GameMemory.Read<int>(site + 3) != checksAddress + ReplacedLength + GameMemory.Read<int>(checksAddress + 3))
            {
                Log.Error("[MATCHMAKING] Commence's party path does not match game 1.03.3: a party's Commence stays vanilla");
                return;
            }
            CallSitePatcher.Detour(site, PartyChecksBytes, DetourFor(site, notice, 0x48), sizeof(long), CodeData);
            Log.Info($"[MATCHMAKING] Commence in a party is ours too (detour at exe+0x{Offsets.GameFunctions.CommencePartyChecks:X})");
        }
        catch (Exception error) when (error is InvalidOperationException or ArgumentException)
        {
            Log.Error($"[MATCHMAKING] cannot install the party Commence detour: {error.Message}");
        }
    }

    /// <summary>
    /// The detour's code for one site. menuRex: 0x4C = mov rcx, r14; 0x48 = mov rcx, rsi (both 89 F1).
    /// </summary>
    static byte[] DetourFor(nint site, nint notice, byte menuRex)
    {
        // The replaced instruction is mov rcx, [rip + disp32]: its absolute address goes into the detour.
        nint global = site + ReplacedLength + GameMemory.Read<int>(site + 3);
        byte[] code = (byte[])DetourCode.Clone();
        code[CodeMenuRegister] = menuRex;
        BitConverter.TryWriteBytes(code.AsSpan(CodeHook), (long)(nint)(delegate* unmanaged<nint, int>)&OnCommence);
        BitConverter.TryWriteBytes(code.AsSpan(CodeGlobal), (long)global);
        BitConverter.TryWriteBytes(code.AsSpan(CodeBack), (long)(site + ReplacedLength));
        BitConverter.TryWriteBytes(code.AsSpan(CodeNotice), (long)notice);
        return code;
    }

    /// <summary>
    /// GAME THREAD, from the detour, on every run of the Commence checks: 1 = ours (the notice dialog shows our line), 0 = the
    /// game's own Commence goes on.
    /// </summary>
    [UnmanagedCallersOnly]
    static int OnCommence(nint menu)
    {
        try
        {
            Interlocked.Increment(ref hits);
            int card = ReadQueueCard(menu);
            if (card == -1)
                return 0;

            nint text;
            switch (CurrentPhase)
            {
                case Phase.Idle when PartyMember:
                    text = partyMemberText;
                    break;
                case Phase.Idle:
                    Request request = card == BattleRoyaleCardRow ? Request.StartBattleRoyaleSearch : Request.StartSearch;
                    int teamSize = ReadTeamSize(menu);
                    Volatile.Write(ref requestedTeamSize, teamSize);
                    Interlocked.Exchange(ref pendingRequest, (int)request);
                    text = (card == BattleRoyaleCardRow ? battleRoyaleSearchingTexts : arenaSearchingTexts)[teamSize - 1];
                    break;
                case Phase.Searching:
                    Interlocked.Exchange(ref pendingRequest, (int)Request.StopSearch);
                    text = stoppedText;
                    break;
                case Phase.InRoom:
                    text = inRoomText;
                    break;
                default:
                    text = matchedText;
                    break;
            }
            GameMemory.Write(noticeSlot, (long)text - (long)dialoguesTable);
            return 1;
        }
        catch (Exception)
        {
            return 0; // an unreadable menu: let the game's own Commence run
        }
    }

    /// <summary>
    /// Finds the selected card that has a queue: the Arena card first, then Battle Royale.
    /// </summary>
    static int ReadQueueCard(nint menu)
    {
        lastCardCount = -1;
        if (menu == 0)
            return -1;
        nint settings = GameMemory.Read<nint>(menu + Offsets.ExpeditionMenu.Settings);
        if (settings == 0)
            return -1;
        nint begin = GameMemory.Read<nint>(settings + Offsets.ExpeditionSettings.TargetsBegin);
        nint end = GameMemory.Read<nint>(settings + Offsets.ExpeditionSettings.TargetsEnd);
        long count = (end - begin) / 4;
        if (count is < 0 or > 20)
            return -1;

        int selected = -1;
        long cards = -1;
        for (int index = 0; index < count; index++)
        {
            int card = GameMemory.Read<int>(begin + index * 4);
            if (index < 4)
                cards = (cards & ~(0xFFFFL << (index * 16))) | ((long)(card & 0xFFFF) << (index * 16));
            if (card == ArenaCardRow || (card == BattleRoyaleCardRow && selected == -1))
                selected = card;
        }
        lastCards = cards;
        lastCardCount = (int)count;
        return selected;
    }

    /// <summary>
    /// Matchmaking Settings > Number of Players as a team size: the byte is 2 for one player, 1 for two, 0 for three.
    /// </summary>
    static int ReadTeamSize(nint menu)
    {
        nint settings = GameMemory.Read<nint>(menu + Offsets.ExpeditionMenu.Settings);
        return GameMemory.Read<byte>(settings + Offsets.ExpeditionSettings.NumberOfPlayers) switch
        {
            1 => 2,
            0 => 3,
            _ => 1,
        };
    }

    static bool Matches(nint address, byte[] expected)
    {
        for (int index = 0; index < expected.Length; index++)
            if (GameMemory.Read<byte>(address + index) != expected[index])
                return false;
        return true;
    }
}
