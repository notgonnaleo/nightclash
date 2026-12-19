using System.Runtime.InteropServices;
using Nightclash.GameApi.Game;

namespace Nightclash.GameApi.Repositories;

/// <summary>
/// Keeps chosen players off the HUD parts that show allies. Six per-frame HUD producers look a player (or a placed map marker)
/// up through a call; each of those calls is pointed at a hook here (CallSitePatcher) that calls the same game function and
/// answers "nothing" for a hidden player, so the game skips it as if that player were not there:
/// - the world map and the compass, the party bar (portrait, name and HP at the top left), the name over the head;
/// - the markers a hidden player places: on the map and the compass, in the 3D world, and their beam of light.
/// The enemy HP bar the game shows on lock-on or a hit (with the player's name over it) is another producer and stays.
/// Which players to hide is the Mod's (RivalHudModule: the rivals). The hooks run on the game thread every frame.
/// </summary>
public static unsafe class HudRepository
{
    // Written by the main loop, read by the hooks: each array is replaced whole, never changed in place.
    private static volatile bool active;
    private static volatile ulong[] hiddenHandles = [];
    private static volatile ushort[] hiddenMapIds = [];

    private static nint findByMapId, findByHandle, addMapPin, addWorldMarker, syncMarkerBeam;
    private static bool installTried;


    /// <summary>
    /// Main loop, once: points the six calls at the hooks. A site that fails is logged and left vanilla.
    /// </summary>
    public static void InstallHudHooks()
    {
        if (installTried)
            return;
        installTried = true;

        findByMapId = GameMemory.ExeBase + Offsets.GameFunctions.FindCharacterByMapId;
        findByHandle = GameMemory.ExeBase + Offsets.GameFunctions.FindCharacterByHandle;
        addMapPin = GameMemory.ExeBase + Offsets.GameFunctions.AddMapPin;
        addWorldMarker = GameMemory.ExeBase + Offsets.GameFunctions.AddWorldMarker;
        syncMarkerBeam = GameMemory.ExeBase + Offsets.GameFunctions.SyncMarkerBeam;

        (string Name, int Site, nint Callee, nint Hook)[] sites =
        [
            ("map / compass", Offsets.HudCallSites.MapAndCompass, findByMapId, (nint)(delegate* unmanaged<nint, uint, nint>)&FindByMapIdHook),
            ("party bar", Offsets.HudCallSites.PartyBar, findByHandle, (nint)(delegate* unmanaged<nint, ulong*, nint>)&FindByHandleHook),
            ("name tag", Offsets.HudCallSites.NameTag, findByHandle, (nint)(delegate* unmanaged<nint, ulong*, nint>)&FindByHandleHook),
            ("markers on map", Offsets.HudCallSites.MarkerOnMap, addMapPin, (nint)(delegate* unmanaged<nint, nint, nint, nint, nint>)&AddMapPinHook),
            ("markers in 3D", Offsets.HudCallSites.MarkerInWorld, addWorldMarker, (nint)(delegate* unmanaged<nint, nint, nint>)&AddWorldMarkerHook),
            ("marker beams", Offsets.HudCallSites.MarkerBeam, syncMarkerBeam, (nint)(delegate* unmanaged<nint, uint, nint, nint>)&SyncMarkerBeamHook),
        ];

        foreach ((string name, int site, nint callee, nint hook) in sites)
        {
            try
            {
                CallSitePatcher.Redirect(GameMemory.ExeBase + site, callee, hook);
                Log.Info($"[RIVAL-HUD] {name} hooked at exe+0x{site:X}");
            }
            catch (Exception error)
            {
                Log.Error($"[RIVAL-HUD] {name} NOT hooked: {error.Message}");
            }
        }
    }

    /// <summary>
    /// Main loop: the players to keep off the HUD (their character handles, and the map ids their markers carry) and whether to
    /// hide them now.
    /// </summary>
    public static void UpdateHiddenPlayers(bool hide, ulong[] handles, ushort[] mapIds)
    {
        if (!hiddenHandles.AsSpan().SequenceEqual(handles))
            hiddenHandles = handles;
        if (!hiddenMapIds.AsSpan().SequenceEqual(mapIds))
            hiddenMapIds = mapIds;
        if (active != hide)
        {
            active = hide;
            Log.Info($"[RIVAL-HUD] rivals {(hide ? "hidden from" : "back on")} the map, compass, party bar, name tags and markers " +
                     $"(handles [{string.Join(", ", handles.Select(h => $"0x{h:X}"))}], map ids [{string.Join(", ", mapIds)}])");
        }
    }

    /// <summary>
    /// The character a lookup found, or null when it is a player to hide.
    /// </summary>
    private static nint CharacterOrNull(nint character)
    {
        if (character == 0 || !active)
            return character;
        try
        {
            ulong handle = GameMemory.Read<ulong>(character + Offsets.Character.Handle);
            return Array.IndexOf(hiddenHandles, handle) >= 0 ? 0 : character;
        }
        catch (InvalidOperationException)
        {
            return character;
        }
    }

    /// <summary>
    /// A placed marker record is a hidden player's (its owner's map id is one of theirs).
    /// </summary>
    private static bool IsHiddenMarker(nint record)
    {
        if (record == 0 || !active)
            return false;
        try
        {
            ushort owner = GameMemory.Read<ushort>(record + Offsets.MarkerRecord.OwnerMapId);
            return owner != 0 && Array.IndexOf(hiddenMapIds, owner) >= 0;
        }
        catch (InvalidOperationException)
        {
            return false;
        }
    }

    // GAME THREAD, every frame. A hook never throws: an exception here would take the game down.

    [UnmanagedCallersOnly]
    private static nint FindByMapIdHook(nint characterManager, uint mapId) =>
        CharacterOrNull(((delegate* unmanaged<nint, uint, nint>)findByMapId)(characterManager, mapId));

    [UnmanagedCallersOnly]
    private static nint FindByHandleHook(nint characterManager, ulong* handle) =>
        CharacterOrNull(((delegate* unmanaged<nint, ulong*, nint>)findByHandle)(characterManager, handle));

    /// <summary>
    /// The pin sync gets the record + 4; false = "do not add this pin".
    /// </summary>
    [UnmanagedCallersOnly]
    private static nint AddMapPinHook(nint viewModel, nint output, nint recordPlus4, nint extra) =>
        recordPlus4 >= 4 && IsHiddenMarker(recordPlus4 - 4)
            ? 0
            : ((delegate* unmanaged<nint, nint, nint, nint, nint>)addMapPin)(viewModel, output, recordPlus4, extra);

    [UnmanagedCallersOnly]
    private static nint AddWorldMarkerHook(nint markerList, nint record) =>
        IsHiddenMarker(record) ? 0 : ((delegate* unmanaged<nint, nint, nint>)addWorldMarker)(markerList, record);

    [UnmanagedCallersOnly]
    private static nint SyncMarkerBeamHook(nint context, uint index, nint record) =>
        IsHiddenMarker(record) ? 0 : ((delegate* unmanaged<nint, uint, nint, nint>)syncMarkerBeam)(context, index, record);
}
