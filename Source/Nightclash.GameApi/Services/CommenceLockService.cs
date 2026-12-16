using Nightclash.GameApi.Game;

namespace Nightclash.GameApi.Services;

/// <summary>
/// Makes the expedition menu's Commence button the game's own "cannot press" while it is not the player's to press: a party
/// member (its host starts and stops the search) and everybody once a match is found (it starts by itself).
/// How (Ghidra, 2026-12-15): the button asks the game's CanCommence(menu) in three places, its press and two "greyed out?" checks
/// (= !CanCommence). When it answers false the press only plays the "cannot" sound. Those three calls are pointed at our function,
/// which answers false while Locked and the game's answer otherwise. It runs on the game thread: plain reads only, nothing logged.
/// </summary>
public static unsafe class CommenceLockService
{
    static bool hooked;
    static delegate* unmanaged<nint, byte> canCommence;

    /// <summary>
    /// Startup. Throws when the game's code is not the one we know (the button then stays as it is).
    /// </summary>
    public static void Init()
    {
        if (hooked)
            return;
        nint canCommenceAddress = GameMemory.ExeBase + Offsets.GameFunctions.CanCommence;
        canCommence = (delegate* unmanaged<nint, byte>)canCommenceAddress;
        nint hook = (nint)(delegate* unmanaged<nint, byte>)&OnCanCommence;
        foreach (int site in (int[])[Offsets.CallSites.CommencePress, Offsets.CallSites.CommenceGreyedA, Offsets.CallSites.CommenceGreyedB])
            CallSitePatcher.Redirect(GameMemory.ExeBase + site, canCommenceAddress, hook);
        hooked = true;
        Log.Info("[MATCHMAKING] the Commence button is locked for party members and found matches " +
                 $"(calls of exe+0x{Offsets.GameFunctions.CanCommence:X} at exe+0x{Offsets.CallSites.CommencePress:X}, " +
                 $"exe+0x{Offsets.CallSites.CommenceGreyedA:X}, exe+0x{Offsets.CallSites.CommenceGreyedB:X})");
    }

    /// <summary>
    /// The button is not the player's to press now.
    /// </summary>
    static bool Locked => CommenceService.PartyMember || CommenceService.CurrentPhase == CommenceService.Phase.Matched;

    [System.Runtime.InteropServices.UnmanagedCallersOnly]
    static byte OnCanCommence(nint menu) => Locked ? (byte)0 : canCommence(menu);
}
