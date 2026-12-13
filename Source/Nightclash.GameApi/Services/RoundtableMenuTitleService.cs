using System.Runtime.InteropServices;
using Nightclash.GameApi.Game;
using Nightclash.GameApi.Repositories;
using Nightclash.Shared.ModFlags;

namespace Nightclash.GameApi.Services;

/// <summary>
/// The side menu our own dialogues open is titled NIGHTCLASH (while the flag Loadout.CustomSideMenu is ON).
/// </summary>
public static unsafe class RoundtableMenuTitleService
{
    // Nightreign 1.03.3. The side-menu dialog assigns the same title to two Scaleform fields.
    const int SetText = 0x792C70;
    const int MenuTitleCall = 0x973258;
    const int StatusTitleCall = 0x973295;

    public static void Init()
    {
        nint setText = GameMemory.ExeBase + SetText;
        nint hook = (nint)(delegate* unmanaged<nint, char*, void>)&SetTitle;
        CallSitePatcher.Redirect(GameMemory.ExeBase + MenuTitleCall, setText, hook);
        CallSitePatcher.Redirect(GameMemory.ExeBase + StatusTitleCall, setText, hook);
    }

    [UnmanagedCallersOnly]
    static void SetTitle(nint textField, char* originalTitle)
    {
        var setText = (delegate* unmanaged<nint, char*, void>)(GameMemory.ExeBase + SetText);
        bool custom;
        try
        {
            custom = EventFlagRepository.IsOn(GameFlags.Loadout.CustomSideMenu);
        }
        catch (InvalidOperationException)
        {
            custom = false;
        }

        fixed (char* title = "NIGHTCLASH")
            setText(textField, custom ? title : originalTitle);
    }
}
