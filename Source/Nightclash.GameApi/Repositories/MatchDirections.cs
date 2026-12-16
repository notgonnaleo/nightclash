using System.Numerics;
using System.Runtime.InteropServices;
using Nightclash.GameApi.Game;

namespace Nightclash.GameApi.Repositories;

// NetworkManipulator updates its own vectors during the game update. Supply
// input at the player controller's two reads, after that update, leaving the
// original facing block's other fields (flags and secondary vector) untouched.
internal static unsafe class MatchDirections
{
    static volatile LocalMatchPlayer[] active = [];
    static bool moveInstalled, facingInstalled;
    static delegate* unmanaged<nint, nint, nint> readMove, readFacing;

    internal static bool Supported =>
        (moveInstalled || TemporaryPlayerData.Calls(Offsets.CallSites.ControllerMove, Offsets.GameFunctions.ReadMove)) &&
        (facingInstalled || TemporaryPlayerData.Calls(Offsets.CallSites.ControllerFacing, Offsets.GameFunctions.ReadFacing));

    internal static void Install()
    {
        nint exe = GameMemory.ExeBase;
        if (!moveInstalled)
        {
            readMove = (delegate* unmanaged<nint, nint, nint>)(exe + Offsets.GameFunctions.ReadMove);
            CallSitePatcher.Redirect(exe + Offsets.CallSites.ControllerMove, (nint)readMove,
                (nint)(delegate* unmanaged<nint, nint, nint>)&Move);
            moveInstalled = true;
        }
        if (!facingInstalled)
        {
            readFacing = (delegate* unmanaged<nint, nint, nint>)(exe + Offsets.GameFunctions.ReadFacing);
            CallSitePatcher.Redirect(exe + Offsets.CallSites.ControllerFacing, (nint)readFacing,
                (nint)(delegate* unmanaged<nint, nint, nint>)&Facing);
            facingInstalled = true;
        }
    }

    internal static void SetPlayers(LocalMatchPlayer[] players) => active = players;

    [UnmanagedCallersOnly]
    static nint Move(nint input, nint output) => Supply(input, readMove(input, output), false);

    [UnmanagedCallersOnly]
    static nint Facing(nint input, nint output) => Supply(input, readFacing(input, output), true);

    static nint Supply(nint input, nint output, bool facing)
    {
        if (input == 0 || output == 0)
            return output;
        try
        {
            foreach (var player in active)
                if (player.TryDirection(input, facing, out Vector4 vector))
                {
                    *(Vector4*)output = vector;
                    break;
                }
        }
        catch (Exception) { /* A transition leaves the game's original output intact. */ }
        return output;
    }
}
