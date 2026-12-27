using System.Runtime.InteropServices;
using Nightclash.GameApi.Game;

namespace Nightclash.GameApi.Repositories;

/// <summary>
/// What only the Duchess has in the game. Her clock (the skill Restage) repeats the damage a target took in the last seconds.
/// Each repeated hit takes HP only when this game controls the target, and the game answers that by who owns the piece of map the
/// target belongs to. That works for enemies. Players belong to no piece of map, so the answer was always no: the hits were
/// shown again on a rival, but their HP never changed. The game's other damage functions also accept this game's own player; here
/// the clock does the same (MEMORY_MAP §40).
/// </summary>
public static unsafe class DuchessRepository
{
    private static delegate* unmanaged<nint, nint, byte> controlsCharacter;
    private static int clockHits;

    /// <summary>
    /// Makes the clock's repeated hits take HP from this game's own player. Every game of the match needs it: the HP changes on the
    /// victim's game, which then tells the others. Throws when the game's code is not the one of game 1.03.3.
    /// </summary>
    public static void InstallClockDamageHook()
    {
        byte[] passTarget = [0x49, 0x89, 0xD8]; // mov r8, rbx: the target's damage module becomes the hook's third argument

        nint callee = GameMemory.ExeBase + Offsets.GameFunctions.ControlsCharacter;
        controlsCharacter = (delegate* unmanaged<nint, nint, byte>)callee;
        CallSitePatcher.Redirect(GameMemory.ExeBase + Offsets.CallSites.ClockDamage, callee, (nint)(delegate* unmanaged<nint, nint, nint, byte>)&OnClockHit, passTarget);
    }

    /// <summary>
    /// How many repeated hits this game's own player took from a clock since the game started (it only grows).
    /// </summary>
    public static int GetClockHitCount()
    {
        return Volatile.Read(ref clockHits);
    }

    /// <summary>
    /// GAME THREAD, at each repeated hit: whether it takes HP here. The game's own answer, and also yes for this game's own player.
    /// </summary>
    [UnmanagedCallersOnly]
    private static byte OnClockHit(nint worldCharacterManager, nint sessionId, nint damageModule)
    {
        const int CharacterOfModule = 8; // where every module of a character keeps the character it belongs to (MEMORY_MAP §21)

        byte controlled = controlsCharacter(worldCharacterManager, sessionId);
        if (controlled != 0)
        {
            return controlled;
        }

        nint target = *(nint*)(damageModule + CharacterOfModule);
        nint localPlayer = *(nint*)(worldCharacterManager + Offsets.WorldCharacterManager.LocalPlayer);
        if (target == 0 || target != localPlayer)
        {
            return 0;
        }

        Interlocked.Increment(ref clockHits);
        return 1;
    }
}
