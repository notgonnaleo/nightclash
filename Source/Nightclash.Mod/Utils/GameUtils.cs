using Nightclash.Mod.Globals;

namespace Nightclash.Mod.Utils;

public static class GameUtils
{
    public static bool IsPlayerInRoundTable()
    {
        return EventFlags.TryRead(GameGlobals.BaseAddress + 0x3c0f0a8, out nint world) && world != 0 &&
            EventFlags.TryRead(world + 0x9a58, out nint entries) &&
            EventFlags.TryRead(entries, out nint player) && player != 0 &&
            EventFlags.TryRead(player + 0x70, out uint characterType) && characterType == 0;
    }

}
