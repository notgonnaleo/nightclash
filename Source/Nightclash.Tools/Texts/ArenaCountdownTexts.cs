using Nightclash.Shared;
using Nightclash.Tools.GameData;

namespace Nightclash.Tools.Texts;

/// <summary>
/// "ROUND 1", "ROUND 2"..., "MATCH POINT" and "FINAL ROUND": the line over the Arena countdown's numbers.
/// </summary>
public static class ArenaCountdownTexts
{
    public static readonly TextFilePatch Patch = new()
    {
        FmgName = "CL_MenuText_dlc01",
        Entries = new(Enumerable.Range(0, ArenaCountdown.RoundTextCount)
            .ToDictionary(index => ArenaCountdown.FirstRoundTextId + index, index => $"ROUND {index + 1}"))
        {
            [ArenaCountdown.MatchPointTextId] = "MATCH POINT",
            [ArenaCountdown.FinalRoundTextId] = "FINAL ROUND",
        },
    };
}
