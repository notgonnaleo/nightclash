using Nightclash.Shared.ModFlags;
using Nightclash.Tools.GameData;
using static Nightclash.Tools.GameData.Instructions;

namespace Nightclash.Tools.Events;

internal static class MatchmakingEvents
{
    const int SearchingMessage = 99100500;

    internal static readonly EventFilePatch Patch = new()
    {
        FileName = "m10_00_00_00.emevd.dcx",
        OriginalSha256 = "A4D87CAEBE834496F66B958E1FCDE0190006CB97ACE6805AB1A02A00C642D55B",
        NewEvents =
        [
            NewEvent(SearchingMessage,
                NetworkSyncOff(),
                WaitForFlagOn(GameFlags.Matchmaking.Searching),
                ShowBlinkingMessage(SearchingMessage),
                SetFlag(GameFlags.Matchmaking.Searching, on: false),
                Restart()),
        ],
    };

    internal static readonly TextFilePatch Texts = new()
    {
        FmgName = "EventTextForMap_dlc01",
        Entries = new Dictionary<int, string> { [SearchingMessage] = "Searching for players..." },
    };
}
