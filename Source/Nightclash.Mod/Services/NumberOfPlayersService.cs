using Nightclash.Shared;

namespace Nightclash.Mod.Services;

/// <summary>
/// The expedition menu's texts that depend on our queues (ExpeditionMenuRepository.InstallMenuTexts):
/// - Matchmaking Settings > Number of Players reads Solo / Duo / Trio: the game's three value ids (One / Two / Three players,
///   which Seamless Co-op turns into "Solo Mission" / "Up to 6 players") show ours.
/// - The Commence button's label (CommenceService.ChooseCommenceLabel); while it is asked, in a party, Number of Players is kept
///   at the party's size (KeepPartySize).
/// Installed only once our texts are loaded (the game data package): without them the row and the button would be blank.
/// </summary>
public static class NumberOfPlayersService
{
    private static bool installed, failed;
    private static long nextTryMs;

    // The menu side (written on the game thread, read by the main loop).
    private static ExpeditionMenu visitMenu;
    private static long lastAskMs;
    private static int keptSize; // the party size Number of Players was kept at in this visit (0 = not yet)
    private static int labelAsks, presets, blocks, lastSet;
    private static int reportedAsks, reportedPresets, reportedBlocks;

    /// <summary>
    /// Main loop, every tick once the game is up: installs the texts once ours are there, then reports what the menu side did.
    /// </summary>
    public static void UpdateMenuTexts()
    {
        const long RetryEveryMs = 2000;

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
        foreach (int id in (int[])[NumberOfPlayersText.Solo, NumberOfPlayersText.Duo, NumberOfPlayersText.Trio,
                     CommenceLabelText.StopSearching, CommenceLabelText.FindArenaMatch, CommenceLabelText.FindBattleRoyaleMatch,
                     CommenceLabelText.FindFreeForAllMatch, CommenceLabelText.WaitingForPartyHost, CommenceLabelText.SearchingWithParty, CommenceLabelText.MatchFoundStarting])
            if (!TextRepository.IsTextLoaded(id))
                return; // the text tables are not loaded yet, or the game data package is missing: the game's labels stay

        var shownInstead = new Dictionary<int, int>
        {
            [NumberOfPlayersText.GameOne] = NumberOfPlayersText.Solo,
            [NumberOfPlayersText.GameTwo] = NumberOfPlayersText.Duo,
            [NumberOfPlayersText.GameThree] = NumberOfPlayersText.Trio,
        };
        try
        {
            ExpeditionMenuRepository.InstallMenuTexts(shownInstead, OnCommenceLabelAsked);
            installed = true;
            Log.Info("[MATCHMAKING] Number of Players shows Solo / Duo / Trio, Commence reads Find / Stop Searching on our cards");
        }
        catch (InvalidOperationException error)
        {
            failed = true;
            Log.Error($"[MATCHMAKING] Number of Players and Commence keep the game's labels: {error.Message}");
        }
    }

    /// <summary>
    /// GAME THREAD, each time the Commence button asks for its text: the text id it gets.
    /// </summary>
    private static int OnCommenceLabelAsked(ExpeditionMenu menu, int id)
    {
        Interlocked.Increment(ref labelAsks);
        KeepPartySize(menu);
        return CommenceService.ChooseCommenceLabel(menu, id);
    }

    /// <summary>
    /// GAME THREAD. In a party of 2 or 3, idle, as its host: Number of Players is at least the party's size (a larger team is
    /// filled with random players). Raised to the party's size when the menu opens with less; a lower choice later in the visit
    /// is put back and the player is told (Commence refuses it anyway).
    /// </summary>
    private static void KeepPartySize(ExpeditionMenu menu)
    {
        const long NewVisitAfterMs = 2000; // no label asked for this long: the menu was closed, the next ask is a new visit

        long now = Environment.TickCount64;
        if (menu != visitMenu || now - lastAskMs > NewVisitAfterMs)
        {
            visitMenu = menu;
            keptSize = 0;
        }
        lastAskMs = now;

        int party = CommenceService.PartySize;
        if (!NeedsPartySize(CommenceService.CurrentPhase, CommenceService.PartyMember, party) ||
            CommenceService.FindQueueCard(menu, out _, out _) == -1)
            return; // a vanilla card keeps the game's own Number of Players
        if (ExpeditionMenuRepository.GetNumberOfPlayers(menu) is { } players && players < party)
        {
            ExpeditionMenuRepository.UpdateNumberOfPlayers(menu, party);
            Volatile.Write(ref lastSet, party);
            if (keptSize == party)
                Interlocked.Increment(ref blocks);
            else
                Interlocked.Increment(ref presets);
        }
        keptSize = party;
    }

    /// <summary>
    /// The player hosts a party of 2 or 3 and has not started a search: Number of Players must be at least the party's size.
    /// </summary>
    internal static bool NeedsPartySize(CommenceService.Phase phase, bool isPartyMember, int partySize)
    {
        return phase == CommenceService.Phase.Idle && !isPartyMember && partySize is 2 or 3;
    }

    /// <summary>
    /// Main loop: logs what the menu side did and tells the player when a choice was put back.
    /// </summary>
    private static void Report()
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
            ToastRepository.ShowToast(size == "Trio" ? "Your party has 3 players: Number of Players stays Trio"
                : "Your party has 2 players: choose Duo or Trio");
        }
    }
}
