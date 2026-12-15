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
