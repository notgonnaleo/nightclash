using System.Runtime.InteropServices;
using Nightclash.GameApi.Game;

namespace Nightclash.GameApi.Repositories;

// PlayerPadManipulator resets inputs before polling for movement and actions.
// Supply both at those exact points. All non-owned pads keep their native calls.
internal static unsafe class MatchDirections
{
    static volatile LocalMatchPlayer[] active = [];
    static bool moveInstalled, actionsInstalled;
    static delegate* unmanaged<nint, nint, void> nativeMove, nativeActions;

    internal static bool Supported =>
        (moveInstalled || TemporaryPlayerData.Calls(Offsets.CallSites.ControllerMove, Offsets.GameFunctions.PadMovement)) &&
        (actionsInstalled || TemporaryPlayerData.Calls(Offsets.CallSites.ControllerActions, Offsets.GameFunctions.PadActions));

    internal static void Install()
    {
        nint exe = GameMemory.ExeBase;
        if (!moveInstalled)
        {
            nativeMove = (delegate* unmanaged<nint, nint, void>)(exe + Offsets.GameFunctions.PadMovement);
            CallSitePatcher.Redirect(exe + Offsets.CallSites.ControllerMove, (nint)nativeMove,
                (nint)(delegate* unmanaged<nint, nint, void>)&Move);
            moveInstalled = true;
        }
        if (!actionsInstalled)
        {
            nativeActions = (delegate* unmanaged<nint, nint, void>)(exe + Offsets.GameFunctions.PadActions);
            CallSitePatcher.Redirect(exe + Offsets.CallSites.ControllerActions, (nint)nativeActions,
                (nint)(delegate* unmanaged<nint, nint, void>)&Actions);
            actionsInstalled = true;
        }
    }

    internal static void SetPlayers(LocalMatchPlayer[] players) => active = players;

    [UnmanagedCallersOnly]
    static void Move(nint input, nint frame)
    {
        if (!Dispatch(input, frame, true))
            nativeMove(input, frame);
    }

    [UnmanagedCallersOnly]
    static void Actions(nint input, nint frame)
    {
        if (!Dispatch(input, frame, false))
            nativeActions(input, frame);
    }

    static bool Dispatch(nint input, nint frame, bool movement)
    {
        foreach (var player in active)
        {
            if (player.Controller != input)
                continue;
            try
            {
                if (!player.Controls(input))
                    return false;
                if (movement)
                    player.Move();
                else
                    player.Actions(frame);
            }
            catch (Exception error) { player.InputError = error.Message; }
            return true;
        }
        return false;
    }
}
