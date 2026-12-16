namespace Nightclash.Shared;

/// <summary>
/// The Number of Players values of the expedition menu as our queues: Solo / Duo / Trio. The game asks for its own texts
/// (GameIds: One / Two / Three players, which Seamless Co-op turns into "Solo Mission" / "Up to 6 players"); the mod makes it ask
/// for ours (Ids, in CL_MenuText_dlc01 of the game data) instead. The same ids as the old build's.
/// </summary>
public static class NumberOfPlayersText
{
    public const int Solo = 99100100;
    public const int Duo = 99100101;
    public const int Trio = 99100102;

    public const int GameOne = 130409;
    public const int GameTwo = 130417;
    public const int GameThree = 130408;
}

/// <summary>
/// The expedition menu's Commence button: "Find a ... Match" while idle on our cards, "Stop Searching" while a search runs, and for
/// a party member or a found match a text that says the button is not theirs to press (ids in CL_MenuText_dlc01 of the game data,
/// the old build's where it had them). GameIds: the game's own labels of that button ("Commence Expedition" twice, "Commence Solo
/// Expedition", "Commence Two-Player Expedition", picked by Number of Players), asked only by the button's label code.
/// </summary>
public static class CommenceLabelText
{
    public const int StopSearching = 99100103;
    public const int FindBattleRoyaleMatch = 99100104;
    public const int WaitingForPartyHost = 99100105;
    public const int SearchingWithParty = 99100106;
    public const int MatchFoundStarting = 99100107;
    public const int FindArenaMatch = 99100108;
    public const int FindFreeForAllMatch = 99100109;

    public const int GameCommenceExpedition = 130300;
    public static readonly int[] GameIds = [130300, 130302, 130304, 130305];
}
