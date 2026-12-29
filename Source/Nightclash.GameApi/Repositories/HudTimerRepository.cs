using System.Runtime.InteropServices;
using Nightclash.GameApi.Game;
using Nightclash.GameApi.Models;
using Nightclash.Shared.UI.Names;

namespace Nightclash.GameApi.Repositories;

/// <summary>
/// The match clock on the combat screen: writes the text fields our game data adds to the HUD (UI/GameChanges/match-clock.json). The HUD exists only
/// inside its own update, so the game's one call of that update (Offsets.CallSites.HudUpdate) is pointed at OnHudUpdate, which runs
/// the update and then writes the clock (MEMORY_MAP §20).
/// </summary>
public static unsafe class HudTimerRepository
{
    /// <summary>
    /// The clock's texts: in the middle for the Arena, in the corner for Battle Royale. Each has a second one in red at the same place, for the
    /// overtime and the deathmatch: only one of the two holds a text.
    /// </summary>
    private static readonly string[] Fields =
    [
        MatchClockNames.NcTimerCenterTitle, MatchClockNames.NcTimerCenterTime, MatchClockNames.NcTimerCenterTitleRed, MatchClockNames.NcTimerCenterTimeRed,
        MatchClockNames.NcTimerCornerTitle, MatchClockNames.NcTimerCornerTime, MatchClockNames.NcTimerCornerTitleRed, MatchClockNames.NcTimerCornerTimeRed,
    ];

    // Written by the mod thread, read by the game thread: replaced whole, never changed in place.
    private static volatile HudTimer? wanted;

    private static delegate* unmanaged<nint, float, void> originalHudUpdate;
    private static bool hooked;

    // Game thread only: what the HUD shows, and which HUD that was (a new one starts empty).
    private static HudTimer? shown;
    private static nint shownHud;
    private static bool failed;

    /// <summary>
    /// Startup: hooks the HUD's update. Throws when the game does not match (no clock on the HUD).
    /// </summary>
    public static void InstallHudTimerHook()
    {
        if (hooked)
        {
            return;
        }
        if (!WindowPartRepository.HasKnownGameFunctions())
        {
            throw new InvalidOperationException("the window part functions do not match game 1.03.3");
        }

        nint callee = GameMemory.ExeBase + Offsets.GameFunctions.HudUpdate;
        originalHudUpdate = (delegate* unmanaged<nint, float, void>)callee;
        CallSitePatcher.Redirect(GameMemory.ExeBase + Offsets.CallSites.HudUpdate, callee, (nint)(delegate* unmanaged<nint, float, void>)&OnHudUpdate);
        hooked = true;
        Log.Info($"[HUD] hooked the HUD's update at exe+0x{Offsets.CallSites.HudUpdate:X}: the match clock is written from it");
    }

    /// <summary>
    /// The clock to show from now on, null for none.
    /// </summary>
    public static void UpdateHudTimer(HudTimer? timer)
    {
        wanted = timer;
    }

    /// <summary>
    /// GAME THREAD, once a frame while the HUD exists: the game's update, then the clock when it changed. Never throws into the
    /// game's code: a clock that cannot be written is logged once and stays off.
    /// </summary>
    [UnmanagedCallersOnly]
    private static void OnHudUpdate(nint hud, float deltaTime)
    {
        originalHudUpdate(hud, deltaTime);
        if (failed)
        {
            return;
        }

        try
        {
            HudTimer? timer = wanted;
            if (hud != shownHud)
            {
                shownHud = hud;
                shown = null;
                Log.Info($"[HUD] the HUD is at 0x{hud:X}");
            }
            if (timer != shown)
            {
                UpdateFields(hud, timer);
                shown = timer;
            }
        }
        catch (Exception error)
        {
            failed = true;
            Log.Error($"[HUD] the match clock stays off: {error.Message}");
        }
    }

    /// <summary>
    /// Writes the clock in its two fields and empties the others.
    /// </summary>
    private static void UpdateFields(nint hud, HudTimer? timer)
    {
        string titlePart = "";
        string timePart = "";
        if (timer != null && timer.IsCentered)
        {
            titlePart = timer.IsRed ? MatchClockNames.NcTimerCenterTitleRed : MatchClockNames.NcTimerCenterTitle;
            timePart = timer.IsRed ? MatchClockNames.NcTimerCenterTimeRed : MatchClockNames.NcTimerCenterTime;
        }
        else if (timer != null)
        {
            titlePart = timer.IsRed ? MatchClockNames.NcTimerCornerTitleRed : MatchClockNames.NcTimerCornerTitle;
            timePart = timer.IsRed ? MatchClockNames.NcTimerCornerTimeRed : MatchClockNames.NcTimerCornerTime;
        }

        foreach (string field in Fields)
        {
            string text = "";
            if (timer != null && field == titlePart)
            {
                text = timer.Title;
            }
            else if (timer != null && field == timePart)
            {
                text = timer.Time;
            }
            WindowPartRepository.UpdateScenePartText(hud, field, text);
        }
    }
}
