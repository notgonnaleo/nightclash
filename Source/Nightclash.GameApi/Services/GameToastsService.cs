using Nightclash.GameApi.Game;
using Nightclash.GameApi.Repositories;

namespace Nightclash.GameApi.Services;

/// <summary>
/// Turns off toasts of the game that make no sense after a match of ours. A toast is a UserDispLogParam row whose first field is
/// its text id; a negative one makes the game skip the toast (as RivalHudService does for "Ally is showing location").
/// </summary>
public static class GameToastsService
{
    // Row 6100 (known text) tells the param apart from the others; row 12200 is "Memory fragment found" (CL_MenuText 337970), game 1.03.3.
    const uint KnownRow = 6100;
    const int KnownRowText = 337740;
    const uint MemoryFragmentRow = 12200;
    const int MemoryFragmentText = 337970;
    const int NoText = -1;

    static int paramIndex = -2; // -2 = not looked for yet, -1 = not found
    static bool? fragmentOff;

    /// <summary>
    /// Main loop. "Memory fragment found": an expedition of ours ends like a won or lost one, and the game hands out its reward.
    /// </summary>
    public static void SetMemoryFragmentToast(bool off)
    {
        if (fragmentOff == off)
            return;
        if (paramIndex == -2)
            paramIndex = ParamRepository.FindParamIndex(KnownRow, KnownRowText);
        nint row = paramIndex < 0 ? 0 : ParamRepository.GetRow(paramIndex, MemoryFragmentRow);
        if (row == 0)
        {
            if (fragmentOff is null)
                Log.Error("[TOAST] \"Memory fragment found\" row not found: that toast stays");
            fragmentOff = off;
            return;
        }

        int text = GameMemory.Read<int>(row + Offsets.ToastRow.TextId);
        if (text == MemoryFragmentText || text == NoText)
            GameMemory.Write(row + Offsets.ToastRow.TextId, off ? NoText : MemoryFragmentText);
        fragmentOff = off;
        Log.Info($"[TOAST] \"Memory fragment found\" {(off ? "off" : "on")}");
    }
}
