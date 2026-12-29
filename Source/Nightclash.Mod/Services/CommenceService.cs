using Nightclash.Shared;
using Nightclash.Shared.ModFlags;

namespace Nightclash.Mod.Services;

/// <summary>
/// The Commence button of the expedition menu, on the Arena, Battle Royale or Free-for-All card, runs our matchmaking instead of
/// a solo expedition: Commence starts the search, Commence again stops it, and once a match is found it only says the match
/// starts by itself. Any other card is left to the game. The game's side (the press, the lock, the label) is
/// ExpeditionMenuRepository; this decides:
/// - what a press does and the line the game's dialog then shows (OnCommencePressed);
/// - the button's label (ChooseCommenceLabel, asked through NumberOfPlayersService);
/// - when the button is the game's own "cannot press" (IsCommenceLocked): a party member (its host starts and stops the search)
///   and everybody once a match is found (it starts by itself).
/// MatchmakingModule writes the phase and the party; it takes the requests the presses made.
/// </summary>
public static class CommenceService
{
    public enum Request { None, StartSearch, StartBattleRoyaleSearch, StartFreeForAllSearch, StopSearch }

    /// <summary>
    /// What the matchmaking is doing, as the button needs it (MatchmakingModule writes it).
    /// </summary>
    public enum Phase { Idle, Searching, Matched, InRoom }

    /// <summary>
    /// The card rows our queues start from (Nightclash.Tools ExpeditionCards).
    /// </summary>
    public const int ArenaCardRow = GameFlags.ExpeditionCards.ArenaRow;
    public const int BattleRoyaleCardRow = GameFlags.ExpeditionCards.BattleRoyaleRow;
    public const int FreeForAllCardRow = GameFlags.ExpeditionCards.FreeForAllRow;

    public static volatile Phase CurrentPhase = Phase.Idle;

    /// <summary>
    /// This game is in a party whose host is someone else (MatchmakingModule writes it): its Commence starts no search.
    /// </summary>
    public static volatile bool PartyMember;

    /// <summary>
    /// Players in this game's Seamless Co-op party, itself included (1 = alone). MatchmakingModule writes it while idle at the
    /// Roundtable. A party searches only with Number of Players at least its size (a larger team is filled with random players).
    /// </summary>
    public static volatile int PartySize = 1;

    /// <summary>
    /// The player has saved loadouts, so Commence on an Arena card asks which one before the search (MatchmakingModule writes it).
    /// </summary>
    public static volatile bool AsksArenaLoadout;

    /// <summary>
    /// The team size of the last search request: 1 Solo, 2 Duo, 3 Trio (Matchmaking Settings > Number of Players).
    /// </summary>
    public static int RequestedTeamSize => Volatile.Read(ref requestedTeamSize);

    private static int requestedTeamSize = 1;
    private static int pendingRequest;
    private static bool installed;

    // What the presses saw, for the log (written on the game thread, read by the main loop).
    private static int hits, loggedHits;
    private static long lastCards; // the first 4 chosen cards, 16 bits each (0xFFFF = none)
    private static int lastCardCount = -1; // -1 = the menu could not be read

    // The lines the game's dialog shows after a press. The searching lines are by team size - 1 (Solo, Duo, Trio).
    private static readonly string[] ArenaSearchingTexts =
    [
        "Arena: searching for an opponent.\nYou will be told when the match is found.\nTo stop, press Stop Searching.",
        "Arena Duo (2 vs 2): searching for players.\nYour party queues together; a missing teammate is found for you.\nTo stop, press Stop Searching.",
        "Arena Trio (3 vs 3): searching for players.\nYour party queues together; missing teammates are found for you.\nTo stop, press Stop Searching.",
    ];
    private static readonly string[] BattleRoyaleSearchingTexts =
    [
        "Battle Royale: searching for players.\nYou will be told when the match is found.\nTo stop, press Stop Searching.",
        "Battle Royale Duo: searching for players.\nYour party queues together; a missing teammate is found for you.\nTo stop, press Stop Searching.",
        "Battle Royale Trio: searching for players.\nYour party queues together; missing teammates are found for you.\nTo stop, press Stop Searching.",
    ];
    // "Your party has N players" (Number of Players below the party size), by party size - 2 (Duo, Trio).
    private static readonly string[] PartySizeTexts =
    [
        "Your party has 2 players: Solo is not possible.\nSet Number of Players to Duo, or Trio to add a random teammate.",
        "Your party has 3 players.\nSet Number of Players to Trio to search together.",
    ];
    private const string FreeForAllSearchingText = "Free-for-All (3 to 6 players): searching for players.\nYour party joins as rivals; Number of Players does not apply.\nTo stop, press Stop Searching.";
    private const string StoppedText = "Stopped searching.";
    private const string ChooseLoadoutText = "Leave this menu to choose your Arena loadout.\nThe search starts once you pick one.";
    private const string MatchedText = "Match found.\nThe match starts by itself.";
    private const string InRoomText = "You are in a custom match room.\nLeave it to search for a match.";
    private const string PartyMemberText = "Your party's host searches for the whole party.\nYou join the search when the host starts it.";
    private const string HostSearchesText = "Your party's host is searching for the whole party.\nOnly the host can stop the search.";

    /// <summary>
    /// The request a Commence press made since the last call (main loop).
    /// </summary>
    public static Request TakeRequest() => (Request)Interlocked.Exchange(ref pendingRequest, (int)Request.None);

    /// <summary>
    /// Main loop, every tick once the game is up: makes the press ours once (ExpeditionMenuRepository), then logs the presses.
    /// False while it cannot work yet (the text tables are not loaded) or never will (the log says why).
    /// </summary>
    public static bool UpdateCommencePresses()
    {
        if (!installed)
        {
            installed = ExpeditionMenuRepository.InstallCommencePress(OnCommencePressed);
            if (!installed)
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

    /// <summary>
    /// GAME THREAD, whenever the button asks whether it may be pressed: it is not the player's to press now.
    /// </summary>
    public static bool IsCommenceLocked() => PartyMember || CurrentPhase == Phase.Matched;

    /// <summary>
    /// GAME THREAD, at every Commence press: the line the game's dialog shows instead of its own Commence, or null to let the
    /// game's Commence go on.
    /// </summary>
    private static string? OnCommencePressed(ExpeditionMenu menu)
    {
        Interlocked.Increment(ref hits);
        int card = FindQueueCard(menu, out long cards, out int count);
        lastCards = cards;
        lastCardCount = count;
        // A party member has no cards in its menu: while it is in its host's search or match, Commence is still ours (only the
        // host decides, so it only says so); idle, a card-less Commence is the game's own ready for the host's vanilla expedition.
        if (card == -1 && !(PartyMember && CurrentPhase != Phase.Idle))
            return null;

        Phase phase = CurrentPhase;
        bool isPartyMember = PartyMember;
        bool needsNumberOfPlayers = phase == Phase.Idle && !isPartyMember && card != FreeForAllCardRow;
        int? numberOfPlayers = needsNumberOfPlayers ? ExpeditionMenuRepository.GetNumberOfPlayers(menu) : null;

        var answer = GetPressAnswer(phase, isPartyMember, PartySize, card, numberOfPlayers, AsksArenaLoadout);
        if (answer.Request != Request.None)
        {
            if (numberOfPlayers != null)
            {
                Volatile.Write(ref requestedTeamSize, numberOfPlayers.Value);
            }
            Interlocked.Exchange(ref pendingRequest, (int)answer.Request);
        }
        return answer.Text;
    }

    /// <summary>
    /// What a Commence press does: the request it makes and the line the game's dialog shows. No text = the game's own Commence.
    /// `numberOfPlayers`: the team size chosen in the menu, null when it could not be read.
    /// </summary>
    internal static (Request Request, string? Text) GetPressAnswer(
        Phase phase, bool isPartyMember, int partySize, int card, int? numberOfPlayers, bool asksArenaLoadout)
    {
        switch (phase)
        {
            case Phase.Idle when isPartyMember:
                return (Request.None, PartyMemberText);

            case Phase.Idle when card == FreeForAllCardRow:
                // Everyone alone: Number of Players does not apply, a party of any size searches as rivals.
                return (Request.StartFreeForAllSearch, asksArenaLoadout ? ChooseLoadoutText : FreeForAllSearchingText);

            case Phase.Idle when numberOfPlayers == null:
                return (Request.None, null); // an unreadable menu: the game's own Commence

            case Phase.Idle when partySize is 2 or 3 && numberOfPlayers.Value < partySize:
                return (Request.None, PartySizeTexts[partySize - 2]);

            case Phase.Idle when card == BattleRoyaleCardRow:
                return (Request.StartBattleRoyaleSearch, BattleRoyaleSearchingTexts[numberOfPlayers.Value - 1]);

            case Phase.Idle:
                // With saved loadouts MatchmakingModule asks for one first, and the search starts after.
                return (Request.StartSearch, asksArenaLoadout ? ChooseLoadoutText : ArenaSearchingTexts[numberOfPlayers.Value - 1]);

            case Phase.Searching when isPartyMember:
                return (Request.None, HostSearchesText);

            case Phase.Searching:
                return (Request.StopSearch, StoppedText);

            case Phase.InRoom:
                return (Request.None, InRoomText);

            default:
                return (Request.None, MatchedText);
        }
    }

    /// <summary>
    /// GAME THREAD, while the expedition menu asks for its Commence button's text: our label for the button, or `gameId` to keep
    /// the game's. A party member's button (locked) says it waits for its host or searches with it; a found match (locked too)
    /// says it starts; a search, "Stop Searching"; idle on our card, "Find a ... Match"; on another card "Commence Expedition",
    /// never the game's per-size "Commence Two-Player Expedition".
    /// </summary>
    internal static int ChooseCommenceLabel(ExpeditionMenu menu, int gameId)
    {
        if (CurrentPhase == Phase.Matched)
            return CommenceLabelText.MatchFoundStarting;
        if (PartyMember)
            return CurrentPhase == Phase.Searching ? CommenceLabelText.SearchingWithParty : CommenceLabelText.WaitingForPartyHost;
        if (CurrentPhase == Phase.Searching)
            return CommenceLabelText.StopSearching;
        if (CurrentPhase != Phase.Idle)
            return gameId;
        return FindQueueCard(menu, out _, out _) switch
        {
            ArenaCardRow => CommenceLabelText.FindArenaMatch,
            BattleRoyaleCardRow => CommenceLabelText.FindBattleRoyaleMatch,
            FreeForAllCardRow => CommenceLabelText.FindFreeForAllMatch,
            _ => CommenceLabelText.GameCommenceExpedition,
        };
    }

    /// <summary>
    /// The chosen card that has a queue (the Arena or Free-for-All card first, then Battle Royale), -1 for none; `cards` holds the
    /// first 4 chosen cards (16 bits each), `count` how many there are (-1 = the menu could not be read).
    /// </summary>
    internal static int FindQueueCard(ExpeditionMenu menu, out long cards, out int count)
    {
        cards = -1;
        count = -1;
        Span<int> chosen = stackalloc int[20];
        if (ExpeditionMenuRepository.GetChosenCards(menu, chosen) is not { } length)
            return -1;

        int selected = -1;
        for (int index = 0; index < length; index++)
        {
            int card = chosen[index];
            if (index < 4)
                cards = (cards & ~(0xFFFFL << (index * 16))) | ((long)(card & 0xFFFF) << (index * 16));
            if (card is ArenaCardRow or FreeForAllCardRow || (card == BattleRoyaleCardRow && selected == -1))
                selected = card;
        }
        count = length;
        return selected;
    }
}
