using Nightclash.Shared;
using Nightclash.Tools.GameData;

namespace Nightclash.Tools.Texts;

/// <summary>
/// Placeholders for the score between two Arena rounds (ArenaScoreScreen): long runs of '_' the mod writes the names and the score over.
/// </summary>
public static class ArenaScoreTexts
{
    public static readonly TextFilePatch Patch = new()
    {
        FmgName = "CL_MenuText_dlc01",
        Entries = new()
        {
            [ArenaScoreScreen.LocalNameTextId] = new string('_', ArenaScoreScreen.PlaceholderLength),
            [ArenaScoreScreen.ScoreTextId] = new string('_', ArenaScoreScreen.PlaceholderLength),
            [ArenaScoreScreen.RivalNameTextId] = new string('_', ArenaScoreScreen.PlaceholderLength),
        },
    };
}
