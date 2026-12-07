using Nightclash.Mod.Globals;

namespace Nightclash.Mod.Utils;

public static class GameUtils
{
    public static bool IsPlayerInRoundTable()
    {
        nint world = EventFlags.Read<nint>(GameGlobals.BaseAddress + 0x3c0f0a8);
        nint entries = EventFlags.Read<nint>(world + 0x9a58);
        nint player = EventFlags.Read<nint>(entries);
        return EventFlags.Read<uint>(player + 0x70) == 0;
    }

}