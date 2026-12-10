using Nightclash.Tools.GameData;

namespace Nightclash.Tools.Texts;

/// <summary>
/// The names and descriptions of our expedition cards (Params/ExpeditionCards.cs points the cards at these ids).
/// They sit next to the game's own card texts (131150 / 131151 = The Deep of Night) in CL_MenuText_dlc01:
/// the ids are the ones the old build used and were seen in game on the cards.
/// </summary>
public static class CardTexts
{
    public const int ArenaName = 131154;
    public const int ArenaDescription = 131155;
    public const int BattleRoyaleName = 131152;
    public const int BattleRoyaleDescription = 131153;
    public const int FreeForAllName = 131156;
    public const int FreeForAllDescription = 131157;
    public const int ExperimentalArenaName = 131158;
    public const int ExperimentalArenaDescription = 131159;

    public static readonly TextFilePatch Patch = new()
    {
        FmgName = "CL_MenuText_dlc01",
        Entries = new Dictionary<int, string>
        {
            [ArenaName] = "Arena",
            [ArenaDescription] = "Face to face. Best of three.\n\nStraight into the Tourney arena with the build you chose at the Sparring Grounds. Win two rounds to take the match.",
            [BattleRoyaleName] = "Battle Royale",
            [BattleRoyaleDescription] = "Rival teams. One victor.\n\nDefeat the other teams, take what they drop and outlast them all: the last team standing wins. Day 1 is free of the Night's Tide, so make it count; from Day 2 the Tide closes in.",
            [ExperimentalArenaName] = "Experimental Arena",
            [ExperimentalArenaDescription] = "Work in progress: the Arena match started through the game's own expedition departure, with character select and the departure cutscene skipped. Use the Arena card for normal play.",
            [FreeForAllName] = "Free-for-All",
            [FreeForAllDescription] = "Everyone for themselves. 3 to 6 players.\n\nStraight into the Tourney arena with the build you chose at the Sparring Grounds. The last one standing wins the round; the first to win two rounds takes the match.",
        },
    };
}
