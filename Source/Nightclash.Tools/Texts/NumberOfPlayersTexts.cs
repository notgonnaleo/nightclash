using Nightclash.Shared;
using Nightclash.Tools.GameData;

namespace Nightclash.Tools.Texts;

/// <summary>
/// Solo / Duo / Trio for Matchmaking Settings > Number of Players, and the Commence button's labels on our cards (the mod shows
/// them in place of the game's).
/// </summary>
public static class NumberOfPlayersTexts
{
    public static readonly TextFilePatch Patch = new()
    {
        FmgName = "CL_MenuText_dlc01",
        Entries = new Dictionary<int, string>
        {
            [NumberOfPlayersText.Solo] = "Solo",
            [NumberOfPlayersText.Duo] = "Duo",
            [NumberOfPlayersText.Trio] = "Trio",
            [CommenceLabelText.StopSearching] = "Stop Searching",
            [CommenceLabelText.FindBattleRoyaleMatch] = "Find a Battle Royale Match",
            [CommenceLabelText.FindArenaMatch] = "Find an Arena Match",
            [CommenceLabelText.FindFreeForAllMatch] = "Find a Free-for-All Match",
            [CommenceLabelText.WaitingForPartyHost] = "Waiting for Party Host",
            [CommenceLabelText.SearchingWithParty] = "Searching with Your Party",
            [CommenceLabelText.MatchFoundStarting] = "Match Found: Starting...",
        },
    };
}
