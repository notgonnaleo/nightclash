using System.Runtime.InteropServices;
using Nightclash.GameApi.Game;

namespace Nightclash.GameApi.Repositories;

// PlayerPadManipulator resets inputs before polling for movement and actions.
// Supply both at those exact points. All non-owned pads keep their native calls.
internal static unsafe class MatchDirections
{
    static volatile LocalMatchPlayer[] active = [];
    static bool moveInstalled, actionsInstalled, attackerInstalled, victimInstalled;
    static delegate* unmanaged<nint, byte> isLocal;
    static delegate* unmanaged<nint, nint, void> nativeMove, nativeActions;

    internal static bool Supported =>
        (attackerInstalled || TemporaryPlayerData.Calls(Offsets.CallSites.HitAttackerLocal, Offsets.GameFunctions.IsLocalCharacter)) &&
        (victimInstalled || TemporaryPlayerData.Calls(Offsets.CallSites.HitVictimLocal, Offsets.GameFunctions.IsLocalCharacter)) &&
        (moveInstalled || TemporaryPlayerData.Calls(Offsets.CallSites.ControllerMove, Offsets.GameFunctions.PadMovement)) &&
        (actionsInstalled || TemporaryPlayerData.Calls(Offsets.CallSites.ControllerActions, Offsets.GameFunctions.PadActions));

    internal static void Install()
    {
        nint exe = GameMemory.ExeBase;
        isLocal = (delegate* unmanaged<nint, byte>)(exe + Offsets.GameFunctions.IsLocalCharacter);
        if (!attackerInstalled)
        {
            CallSitePatcher.Redirect(exe + Offsets.CallSites.HitAttackerLocal, (nint)isLocal,
                (nint)(delegate* unmanaged<nint, byte>)&LocalHitActor);
            attackerInstalled = true;
        }
        if (!victimInstalled)
        {
            CallSitePatcher.Redirect(exe + Offsets.CallSites.HitVictimLocal, (nint)isLocal,
                (nint)(delegate* unmanaged<nint, byte>)&LocalHitActor);
            victimInstalled = true;
        }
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

    // The hit dispatcher chooses a resolution path from an attacker/victim
    // matrix. Two non-local players normally wait for a peer to resolve it.
    // Only classify our retained pads here, never in global player queries.
    [UnmanagedCallersOnly]
    static byte LocalHitActor(nint character)
    {
        if (isLocal(character) != 0)
            return 1;
        try
        {
            foreach (var player in active)
                if (player.OwnsCharacter(character))
                    return 1;
        }
        catch (Exception) { /* Actor unloaded. Keep the native result. */ }
        return 0;
    }

    internal static ulong RideAnswer(nint character, uint id, ulong answer)
    {
        try
        {
            foreach (var player in active)
                if (player.Ride.Active && player.OwnsCharacter(character))
                    return player.Ride.Answer(id, answer, Environment.TickCount64);
        }
        catch (Exception) { /* Never unwind through the script hook. */ }
        return answer;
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
