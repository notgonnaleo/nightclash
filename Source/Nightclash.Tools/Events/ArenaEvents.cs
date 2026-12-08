using Nightclash.Tools.GameData;
using static Nightclash.Tools.GameData.Instructions;

namespace Nightclash.Tools.Events;

public static class ArenaEvents
{
    public static readonly EventFilePatch[] Patches =
    [
        new()
        {
            FileName = "common.emevd.dcx",
            OriginalSha256 = "0018635B07959514CD9F1DF4E4889959B649C04E175567E6D8A8E2F11B0E2805",
            NewEvents =
            [
                // Event to teleport (aka Warp) into Nightlord arena when the mod turns WarpFlag ON.
                NewEvent(99100900,
                    NetworkSyncOff(),
                    WaitForFlagOn(10007500),
                    SetFlag(10007500, on: false),
                    WarpPlayer(18, 0, 0, 0, 18002200),
                    Restart()),
            ],
        },
    ];
}