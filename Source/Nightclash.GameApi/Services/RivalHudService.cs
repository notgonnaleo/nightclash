using System.Runtime.InteropServices;
using Nightclash.GameApi.Game;
using Nightclash.GameApi.Repositories;

namespace Nightclash.GameApi.Services;

/// <summary>
/// Keeps rivals off the HUD parts that show allies. Six per-frame HUD producers look a player (or a placed map marker) up
/// through a call; each of those calls is pointed at a hook here (CallSitePatcher) that calls the same game function and
/// answers "nothing" for a rival, so the game skips it as if that player were not there:
/// - the world map and the compass, the party bar (portrait, name and HP at the top left), the name over the head;
/// - the markers a rival places: on the map and the compass, in the 3D world, and their beam of light.
/// The enemy HP bar the game shows on lock-on or a hit (with the rival's name over it) is another producer and stays.
/// Teammates are not rivals, so a team keeps its own players on the HUD. The hooks run on the game thread every frame.
/// </summary>
public static unsafe class RivalHudService
{
    // Written by the main loop, read by the hooks: each array is replaced whole, never changed in place.
    static volatile bool active;
    static volatile ulong[] rivalHandles = [];
    static volatile ushort[] rivalMapIds = [];

    static nint findByMapId, findByHandle, addMapPin, addWorldMarker, syncMarkerBeam;
    static bool installTried;

    /// <summary>
    /// UserDispLogParam rows of the "Ally is showing location" / "Ally is also showing location" toasts and their vanilla texts.
    /// A negative text id makes the game skip the toast. Row 6100 (known text) tells the param apart from the others.
    /// </summary>
    const uint KnownRow = 6100;
    const int KnownRowText = 337740;
    static readonly (uint Row, int VanillaText)[] AllyMarkerToasts = [(6120, 337750), (6130, 337720)];
    const int NoText = -1;

    static int toastParamIndex = -2; // -2 = not looked for yet, -1 = not found
    static bool? toastsOff;

    /// <summary>
    /// Main loop, once: points the six calls at the hooks. A site that fails is logged and left vanilla.
    /// </summary>
    public static void Install()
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
    /// Main loop: who the rivals are (their character handles, and the map ids their markers carry) and whether to hide them.
    /// </summary>
    public static void SetRivals(bool hide, ulong[] handles, ushort[] mapIds)
    {
        if (!rivalHandles.AsSpan().SequenceEqual(handles))
            rivalHandles = handles;
        if (!rivalMapIds.AsSpan().SequenceEqual(mapIds))
            rivalMapIds = mapIds;
        if (active != hide)
        {
            active = hide;
            Log.Info($"[RIVAL-HUD] rivals {(hide ? "hidden from" : "back on")} the map, compass, party bar, name tags and markers " +
                     $"(handles [{string.Join(", ", handles.Select(h => $"0x{h:X}"))}], map ids [{string.Join(", ", mapIds)}])");
        }
    }

    /// <summary>
    /// The "Ally is showing location" toasts (another player placed or moved a marker). Off = the toast rows point at no text;
    /// on = their vanilla texts. A row holding anything else is left alone.
    /// </summary>
    public static void SetAllyMarkerToasts(bool off)
    {
        if (toastsOff == off)
            return;
        if (toastParamIndex == -2)
            toastParamIndex = ParamRepository.FindParamIndex(KnownRow, KnownRowText);
        if (toastParamIndex < 0)
        {
            if (toastsOff is null)
                Log.Error("[RIVAL-HUD] toast param not found: the \"Ally is showing location\" toasts stay");
            toastsOff = off;
            return;
        }

        foreach ((uint row, int vanillaText) in AllyMarkerToasts)
        {
            nint address = ParamRepository.GetRow(toastParamIndex, row);
            if (address == 0)
                continue;
            int text = GameMemory.Read<int>(address + Offsets.ToastRow.TextId);
            if (text == vanillaText || text == NoText)
                GameMemory.Write(address + Offsets.ToastRow.TextId, off ? NoText : vanillaText);
        }
        toastsOff = off;
        Log.Info($"[RIVAL-HUD] \"Ally is showing location\" toasts {(off ? "off" : "on")}");
    }

    /// <summary>
    /// The character a lookup found, or null when it is a rival to hide.
    /// </summary>
    static nint CharacterOrNull(nint character)
    {
        if (character == 0 || !active)
            return character;
        try
        {
            ulong handle = GameMemory.Read<ulong>(character + Offsets.Character.Handle);
            return Array.IndexOf(rivalHandles, handle) >= 0 ? 0 : character;
        }
        catch (InvalidOperationException)
        {
            return character;
        }
    }

    /// <summary>
    /// A placed marker record is a rival's (its owner's map id is a rival's).
    /// </summary>
    static bool IsRivalMarker(nint record)
    {
        if (record == 0 || !active)
            return false;
        try
        {
            ushort owner = GameMemory.Read<ushort>(record + Offsets.MarkerRecord.OwnerMapId);
            return owner != 0 && Array.IndexOf(rivalMapIds, owner) >= 0;
        }
        catch (InvalidOperationException)
        {
            return false;
        }
    }

    // GAME THREAD, every frame. A hook never throws: an exception here would take the game down.

    [UnmanagedCallersOnly]
    static nint FindByMapIdHook(nint characterManager, uint mapId) =>
        CharacterOrNull(((delegate* unmanaged<nint, uint, nint>)findByMapId)(characterManager, mapId));

    [UnmanagedCallersOnly]
    static nint FindByHandleHook(nint characterManager, ulong* handle) =>
        CharacterOrNull(((delegate* unmanaged<nint, ulong*, nint>)findByHandle)(characterManager, handle));

    /// <summary>
    /// The pin sync gets the record + 4; false = "do not add this pin".
    /// </summary>
    [UnmanagedCallersOnly]
    static nint AddMapPinHook(nint viewModel, nint output, nint recordPlus4, nint extra) =>
        recordPlus4 >= 4 && IsRivalMarker(recordPlus4 - 4)
            ? 0
            : ((delegate* unmanaged<nint, nint, nint, nint, nint>)addMapPin)(viewModel, output, recordPlus4, extra);

    [UnmanagedCallersOnly]
    static nint AddWorldMarkerHook(nint markerList, nint record) =>
        IsRivalMarker(record) ? 0 : ((delegate* unmanaged<nint, nint, nint>)addWorldMarker)(markerList, record);

    [UnmanagedCallersOnly]
    static nint SyncMarkerBeamHook(nint context, uint index, nint record) =>
        IsRivalMarker(record) ? 0 : ((delegate* unmanaged<nint, uint, nint, nint>)syncMarkerBeam)(context, index, record);
}
