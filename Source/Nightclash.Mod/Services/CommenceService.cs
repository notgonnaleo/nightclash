using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Nightclash.Mod.Game;
using Nightclash.Mod.Repositories;

namespace Nightclash.Mod.Services;

/// <summary>
/// The Commence button of the expedition menu, on the Arena card, runs our matchmaking instead of a solo expedition:
/// Commence starts the search, Commence again stops it, and once a match is found it only says the match starts by itself.
/// Any other card is left to the game.
/// How (no code byte is written): a hardware execute breakpoint (DebugRegisters slot 1) on the first instruction of the
/// Commence checks, where r14 is the menu. For ours, the handler records the request and moves the game to the checks' own
/// branch that shows an OK dialog with text 506040 ("not fully installed", never shown on an installed game) and returns;
/// that text's offset slot is pointed at our own line just before, so the dialog says what happened.
/// The handler runs on the game thread, takes no lock and never throws.
/// </summary>
public static unsafe class CommenceService
{
    public enum Request { None, StartSearch, StopSearch }

    /// <summary>
    /// What the matchmaking is doing, as the handler needs it (MatchmakingModule writes it).
    /// </summary>
    public enum Phase { Idle, Searching, Matched }

    const int DebugRegisterSlot = 1;
    const int DialoguesCategory = 204; // CL_Dialogues
    const int NoticeTextId = 506040;

    // First bytes at the breakpoint and at the dialog branch on game 1.03.3.
    static readonly byte[] CommenceChecksBytes = [0x48, 0x8B, 0x0D, 0xA6, 0xFC, 0xA3, 0x03];
    static readonly byte[] CommenceNoticeBytes = [0x48, 0x8D, 0x45, 0x50, 0x48, 0x89, 0x45, 0x58, 0xBA, 0xB8, 0xB8, 0x07, 0x00];

    const int ContextR14 = 0xE8, ContextRip = 0xF8, ContextEFlags = 0x44;
    const uint SingleStep = 0x80000004;
    const uint ResumeFlag = 0x10000;

    /// <summary>
    /// The card row the Arena is started from (Nightclash.Tools ExpeditionCards.ArenaRow).
    /// </summary>
    public const int ArenaCardRow = 8;

    static nint checksAddress, noticeAddress, dialoguesTable, noticeSlot;
    static nint searchingText, stoppedText, matchedText;
    static long lastApplyMs;

    public static volatile Phase CurrentPhase = Phase.Idle;
    static int pendingRequest;

    /// <summary>
    /// The menu's expedition object and settings at the last Commence on the Arena card (0 = none yet). The game's own Commence
    /// copies the settings into the expedition object; the matchmaking does the same at the start (GameLobbyRepository.MarkReady).
    /// </summary>
    public static nint MenuExpedition, MenuSettings;
    static nint loggedExpedition;

    // What the handler saw, for the log (written on the game thread, read by the main loop).
    static int hits, loggedHits;
    static long lastCards; // the first 4 chosen cards, 16 bits each (0xFFFF = none)
    static int lastCardCount = -1; // -1 = the menu could not be read
    static int lastThreads;

    /// <summary>
    /// The request a Commence press made since the last call (main loop).
    /// </summary>
    public static Request TakeRequest() => (Request)Interlocked.Exchange(ref pendingRequest, (int)Request.None);

    /// <summary>
    /// Main loop, every tick once the game is up: finds the dialog text slot once, then keeps the breakpoint on every thread.
    /// False while it cannot work yet (the text tables are not loaded).
    /// </summary>
    public static bool Update(nint exeBase)
    {
        if (checksAddress == 0)
        {
            if (!Install(exeBase))
                return false;
        }

        long now = Environment.TickCount64;
        if (now - lastApplyMs >= 2000)
        {
            lastApplyMs = now;
            int threads = DebugRegisters.Apply(DebugRegisterSlot, checksAddress, out int lost);
            if (lost > 0)
                Log.Info($"[MATCHMAKING] Commence breakpoint put back on {lost} thread(s) that had lost it");
            if (threads != lastThreads)
            {
                Log.Info($"[MATCHMAKING] Commence breakpoint on {threads} thread(s)");
                lastThreads = threads;
            }
        }

        if (MenuExpedition != 0 && MenuExpedition != loggedExpedition)
        {
            loggedExpedition = MenuExpedition;
            Log.Info($"[MATCHMAKING] menu objects: expedition 0x{MenuExpedition:X} (held by {FindGlobals(exeBase, MenuExpedition)}), " +
                     $"settings 0x{MenuSettings:X} (held by {FindGlobals(exeBase, MenuSettings)})");
        }

        int seen = Volatile.Read(ref hits);
        if (seen != loggedHits)
        {
            loggedHits = seen;
            var cards = new List<int>();
            for (int index = 0; index < Math.Min(lastCardCount, 4); index++)
                cards.Add((int)((lastCards >> (index * 16)) & 0xFFFF));
            Log.Info($"[MATCHMAKING] Commence pressed (hit {seen}): {(lastCardCount < 0 ? "menu not readable" : $"{lastCardCount} card(s) [{string.Join(", ", cards)}]")}, " +
                     $"Arena card {ArenaCardRow} {(cards.Contains(ArenaCardRow) ? "chosen: ours" : "not chosen: the game's own Commence")}, phase {CurrentPhase}");
        }
        return true;
    }

    /// <summary>
    /// The exe's .data slots that hold `pointer` (game 1.03.3 section bounds), for the log: a slot = the object outlives the menu.
    /// </summary>
    static string FindGlobals(nint exeBase, nint pointer)
    {
        const int DataStart = 0x3985000, DataSize = 0xD87D0C;
        var found = new List<string>();
        nint* slot = (nint*)(exeBase + DataStart);
        for (int index = 0; index < DataSize / 8 && found.Count < 4; index++)
            if (slot[index] == pointer)
                found.Add($"exe+0x{DataStart + index * 8:X}");
        return found.Count == 0 ? "no exe slot" : string.Join(", ", found);
    }

    static bool installFailed;

    static bool Install(nint exeBase)
    {
        if (installFailed)
            return false;
        try
        {
            if (!Matches(exeBase + Offsets.GameFunctions.CommenceChecks, CommenceChecksBytes) ||
                !Matches(exeBase + Offsets.GameFunctions.CommenceNotice, CommenceNoticeBytes))
            {
                installFailed = true;
                Log.Error("[MATCHMAKING] the Commence checks do not match game 1.03.3: Commence stays vanilla, no matchmaking");
                return false;
            }

            (nint table, nint slot) = TextRepository.FindOffsetSlot(exeBase, DialoguesCategory, NoticeTextId);
            if (table == 0 || slot == 0)
                return false; // the text tables are not loaded yet: try again next tick

            searchingText = Marshal.StringToHGlobalUni("Arena: searching for an opponent.\nYou will be told when the match is found.\nTo stop, press Commence again.");
            stoppedText = Marshal.StringToHGlobalUni("Stopped searching for an opponent.");
            matchedText = Marshal.StringToHGlobalUni("Opponent found.\nThe match starts by itself.");

            dialoguesTable = table;
            noticeSlot = slot;
            noticeAddress = exeBase + Offsets.GameFunctions.CommenceNotice;
            checksAddress = exeBase + Offsets.GameFunctions.CommenceChecks;
            if (AddVectoredExceptionHandler(1, &OnException) == 0)
            {
                installFailed = true;
                checksAddress = 0;
                Log.Error("[MATCHMAKING] cannot install the Commence handler: no matchmaking");
                return false;
            }
            Log.Info("[MATCHMAKING] Commence on the Arena card is ours (breakpoint at exe+0x9EEBFB)");
            return true;
        }
        catch (InvalidOperationException)
        {
            return false;
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    static int OnException(nint pointers)
    {
        if (pointers == 0)
            return 0;
        nint record = *(nint*)pointers;
        byte* context = *(byte**)(pointers + IntPtr.Size);
        if (record == 0 || context == null || *(uint*)record != SingleStep || checksAddress == 0 || *(nint*)(context + ContextRip) != checksAddress)
            return 0; // not ours

        try
        {
            Interlocked.Increment(ref hits);
            nint menu = *(nint*)(context + ContextR14);
            if (IsArenaCard(menu))
            {
                MenuExpedition = GameMemory.Read<nint>(menu + Offsets.ExpeditionMenu.Expedition);
                MenuSettings = GameMemory.Read<nint>(menu + Offsets.ExpeditionMenu.Settings);
                nint text;
                switch (CurrentPhase)
                {
                    case Phase.Idle:
                        Interlocked.Exchange(ref pendingRequest, (int)Request.StartSearch);
                        text = searchingText;
                        break;
                    case Phase.Searching:
                        Interlocked.Exchange(ref pendingRequest, (int)Request.StopSearch);
                        text = stoppedText;
                        break;
                    default:
                        text = matchedText;
                        break;
                }
                GameMemory.Write(noticeSlot, (long)text - (long)dialoguesTable);
                *(nint*)(context + ContextRip) = noticeAddress;
            }
        }
        catch (Exception)
        {
            // an unreadable menu: let the game's own Commence run
        }

        *(uint*)(context + ContextEFlags) |= ResumeFlag;
        return -1; // EXCEPTION_CONTINUE_EXECUTION
    }

    /// <summary>
    /// The Arena card is among the cards chosen in the menu's settings.
    /// </summary>
    static bool IsArenaCard(nint menu)
    {
        lastCardCount = -1;
        if (menu == 0)
            return false;
        nint settings = GameMemory.Read<nint>(menu + Offsets.ExpeditionMenu.Settings);
        if (settings == 0)
            return false;
        nint begin = GameMemory.Read<nint>(settings + Offsets.ExpeditionSettings.TargetsBegin);
        nint end = GameMemory.Read<nint>(settings + Offsets.ExpeditionSettings.TargetsEnd);
        long count = (end - begin) / 4;
        if (count is < 0 or > 20)
            return false;

        bool found = false;
        long cards = -1;
        for (int index = 0; index < count; index++)
        {
            int card = GameMemory.Read<int>(begin + index * 4);
            if (index < 4)
                cards = (cards & ~(0xFFFFL << (index * 16))) | ((long)(card & 0xFFFF) << (index * 16));
            found |= card == ArenaCardRow;
        }
        lastCards = cards;
        lastCardCount = (int)count;
        return found;
    }

    static bool Matches(nint address, byte[] expected)
    {
        for (int index = 0; index < expected.Length; index++)
            if (GameMemory.Read<byte>(address + index) != expected[index])
                return false;
        return true;
    }

    [DllImport("kernel32")]
    static extern nint AddVectoredExceptionHandler(uint first, delegate* unmanaged[Stdcall]<nint, int> handler);
}
