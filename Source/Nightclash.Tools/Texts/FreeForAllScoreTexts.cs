using Nightclash.Shared;
using Nightclash.Tools.GameData;

namespace Nightclash.Tools.Texts;

/// <summary>
/// Placeholders for the score between two rounds of a Free-for-All (FreeForAllScoreScreen): long runs of '_' the mod writes over.
/// </summary>
public static class FreeForAllScoreTexts
{
    public static readonly TextFilePatch Patch = new()
    {
        FmgName = "CL_MenuText_dlc01",
        Entries = new()
        {
            [FreeForAllScoreScreen.WinnerTextId] = new string('_', FreeForAllScoreScreen.PlaceholderLength),
            [FreeForAllScoreScreen.PlayersTextId] = new string('_', FreeForAllScoreScreen.PlaceholderLength),
            [FreeForAllScoreScreen.MorePlayersTextId] = new string('_', FreeForAllScoreScreen.PlaceholderLength),
        },
    };
}
