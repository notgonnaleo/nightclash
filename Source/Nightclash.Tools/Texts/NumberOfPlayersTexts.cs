using Nightclash.Shared;
using Nightclash.Tools.GameData;

namespace Nightclash.Tools.Texts;

/// <summary>
/// Solo / Duo / Trio for Matchmaking Settings > Number of Players (the mod shows them in place of the game's values).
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
        },
    };
}
