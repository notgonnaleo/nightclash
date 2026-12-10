using System.Runtime.InteropServices;
using Nightclash.Mod.Game;
using Nightclash.Mod.Repositories;
using Nightclash.Shared.ModFlags;

namespace Nightclash.Mod.Services;

internal static unsafe class RoundtableMenuTitleService
{
    // Nightreign 1.03.3. The side-menu dialog assigns the same title to two Scaleform fields.
    const int SetText = 0x792C70;
    const int MenuTitleCall = 0x973258;
    const int StatusTitleCall = 0x973295;
    static nint gameBase;

    internal static void Init(nint exeBase)
    {
        gameBase = exeBase;
        nint setText = exeBase + SetText;
        nint hook = (nint)(delegate* unmanaged<nint, char*, void>)&SetTitle;
        CallSitePatcher.Redirect(exeBase, exeBase + MenuTitleCall, setText, hook);
        CallSitePatcher.Redirect(exeBase, exeBase + StatusTitleCall, setText, hook);
    }

    [UnmanagedCallersOnly]
    static void SetTitle(nint textField, char* originalTitle)
    {
        var setText = (delegate* unmanaged<nint, char*, void>)(gameBase + SetText);
        bool custom;
        try
        {
            custom = EventFlagRepository.IsOn(gameBase, GameFlags.Loadout.CustomSideMenu);
        }
        catch (InvalidOperationException)
        {
            custom = false;
        }

        fixed (char* title = "NIGHTCLASH")
            setText(textField, custom ? title : originalTitle);
    }
}
