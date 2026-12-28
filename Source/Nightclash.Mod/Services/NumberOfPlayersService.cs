using Nightclash.Shared;

namespace Nightclash.Mod.Services;

/// <summary>
/// The expedition menu's texts that depend on our queues (ExpeditionMenuRepository.InstallMenuTexts):
/// - Matchmaking Settings > Number of Players reads Solo / Duo / Trio: the game's three value ids (One / Two / Three players,
///   which Seamless Co-op turns into "Solo Mission" / "Up to 6 players") show ours.
/// - The Commence button's label (CommenceService.ChooseCommenceLabel); while it is asked, Number of Players is set to the party's
///   size (KeepPartySize): the game itself turns Solo into Trio in every party, so also in every match, and saves it.
/// Installed only once our texts are loaded (the game data package): without them the row and the button would be blank.
/// </summary>
public static class NumberOfPlayersService
{
    private static bool installed, failed;
    private static long nextTryMs;

    // The menu side (written on the game thread, read by the main loop).
    private static bool wasLoaded; // main loop only
    private static int visit; // counts up each time the player's character loads: the main menu, a match and back
    private static int setVisit; // the visit, and the party size, Number of Players was last set for
    private static int setSize;
    private static int labelAsks, presets, blocks, lastFound, lastSet;
    private static int reportedAsks, reportedPresets, reportedBlocks;
    private static volatile bool updateFailed;
    private static bool reportedFailure;

    /// <summary>
    /// Main loop, every tick: a character that loads starts a new visit, where Number of Players is set to the party's size again.
    /// </summary>
    public static void UpdateVisit(bool isLoaded)
    {
        if (isLoaded && !wasLoaded)
        {
            Interlocked.Increment(ref visit);
        }
        wasLoaded = isLoaded;
    }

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
    /// GAME THREAD. Alone or as the host of a party of 2 or 3, idle: Number of Players is set to the party's size (Solo, Duo, Trio)
    /// once per visit to the Roundtable, whatever card is chosen, and again when the party's size changes. The player may choose more
    /// after that (a larger team is filled with random players); on our cards less than the party is put back and the player is told
    /// (Commence refuses it anyway).
    /// </summary>
    private static void KeepPartySize(ExpeditionMenu menu)
    {
        int party = CommenceService.PartySize;
        if (!NeedsPartySize(CommenceService.CurrentPhase, CommenceService.PartyMember, party))
        {
            return;
        }

        int currentVisit = Volatile.Read(ref visit);
        bool isFirstTime = currentVisit != setVisit || party != setSize;
        if (!isFirstTime && CommenceService.FindQueueCard(menu, out _, out _) == -1)
        {
            return; // on a vanilla card the player chooses freely
        }

        int? players = ExpeditionMenuRepository.GetNumberOfPlayers(menu);
        if (players == null)
        {
            return;
        }

        if (NeedsChange(players.Value, party, isFirstTime) && !ExpeditionMenuRepository.UpdateNumberOfPlayers(menu, party))
        {
            updateFailed = true;
            return;
        }

        if (isFirstTime)
        {
            Volatile.Write(ref lastFound, players.Value);
            Volatile.Write(ref lastSet, party);
            Interlocked.Increment(ref presets);
        }
        else if (players.Value < party)
        {
            Volatile.Write(ref lastSet, party);
            Interlocked.Increment(ref blocks);
        }
        setVisit = currentVisit;
        setSize = party;
    }

    /// <summary>
    /// Number of Players must change to the party's size: the first time whenever it is another number, later only when the player
    /// chose less than the party.
    /// </summary>
    internal static bool NeedsChange(int numberOfPlayers, int partySize, bool isFirstTime)
    {
        return isFirstTime ? numberOfPlayers != partySize : numberOfPlayers < partySize;
    }

    /// <summary>
    /// The player is alone or hosts a party of 2 or 3, and has not started a search: Number of Players follows the party's size.
    /// </summary>
    internal static bool NeedsPartySize(CommenceService.Phase phase, bool isPartyMember, int partySize)
    {
        return phase == CommenceService.Phase.Idle && !isPartyMember && partySize is 1 or 2 or 3;
    }

    /// <summary>
    /// Main loop: logs what the menu side did and tells the player when a choice was put back.
    /// </summary>
    private static void Report()
    {
        int asks = Volatile.Read(ref labelAsks), preset = Volatile.Read(ref presets), blocked = Volatile.Read(ref blocks);
        string size = GetSizeName(Volatile.Read(ref lastSet));
        if (reportedAsks == 0 && asks > 0)
            Log.Info("[MATCHMAKING] the Commence button asked for its label (first time)");
        reportedAsks = asks;
        if (updateFailed && !reportedFailure)
        {
            reportedFailure = true;
            Log.Error("[MATCHMAKING] Number of Players could not be set to the party's size: the game's remembered choice is not readable");
        }
        if (preset != reportedPresets)
        {
            reportedPresets = preset;
            Log.Info($"[MATCHMAKING] Number of Players was {GetSizeName(Volatile.Read(ref lastFound))}, set to {size} (the party's size)");
        }
        if (blocked != reportedBlocks)
        {
            reportedBlocks = blocked;
            Log.Info($"[MATCHMAKING] Number of Players put back to {size}: a party searches with at least its own size");
            ToastRepository.ShowToast(size == "Trio" ? "Your party has 3 players: Number of Players stays Trio"
                : "Your party has 2 players: choose Duo or Trio");
        }
    }

    private static string GetSizeName(int numberOfPlayers)
    {
        return numberOfPlayers switch { 1 => "Solo", 2 => "Duo", _ => "Trio" };
    }
}
