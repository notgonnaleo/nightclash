using System.Runtime.InteropServices;
using System.Text;
using Nightclash.GameApi.Game;
using Nightclash.GameApi.Models;
using Nightclash.Shared.UI.Names;

namespace Nightclash.GameApi.Repositories;

/// <summary>
/// The title and the summary line at the top of the dialogues' side menu (the menu a talk at the Roundtable opens). The side
/// menu writes its two title fields through GameFunctions.SetPartText and looks the title up through
/// GameFunctions.FindWindowPart; those three calls are pointed at hooks here, which ask the Mod what to show (InstallSideMenuHooks)
/// and otherwise leave the game's own texts. The hooks run on the game thread while the side menu is drawn.
/// </summary>
public static unsafe class SideMenuRepository
{
    private static Func<SideMenuText> getText = static () => default;

    /// <summary>
    /// The name of our summary field (OnTitleLookedUp). Made once: the hook runs while the menu is drawn and must not allocate.
    /// The game takes the name as a format string, so it is ASCII and ends with a zero.
    /// </summary>
    private static readonly byte[] SummaryPartName = Encoding.UTF8.GetBytes(LoadoutSummaryNames.NightclashLoadoutSummary + '\0');

    /// <summary>
    /// Startup, once: points the side menu's title calls at the hooks. `whatToShow` is asked on the game thread every time the
    /// side menu writes its title, so it must be quick and must not throw. Throws when a call cannot be patched.
    /// </summary>
    public static void InstallSideMenuHooks(Func<SideMenuText> whatToShow)
    {
        getText = whatToShow;
        nint exeBase = GameMemory.ExeBase;
        nint setText = exeBase + Offsets.GameFunctions.SetPartText;
        nint titleHook = (nint)(delegate* unmanaged<nint, char*, void>)&OnTitleWritten;
        nint lookupHook = (nint)(delegate* unmanaged<nint, nint, byte*, nint>)&OnTitleLookedUp;
        CallSitePatcher.Redirect(exeBase + Offsets.CallSites.SideMenuTitle, setText, titleHook);
        CallSitePatcher.Redirect(exeBase + Offsets.CallSites.SideMenuStatusTitle, setText, titleHook);
        CallSitePatcher.Redirect(exeBase + Offsets.CallSites.SideMenuTitleLookup, exeBase + Offsets.GameFunctions.FindWindowPart, lookupHook);
    }

    /// <summary>
    /// GAME THREAD: the side menu writes a title field; ours goes in when the Mod gives one.
    /// </summary>
    [UnmanagedCallersOnly]
    private static void OnTitleWritten(nint textField, char* gameTitle)
    {
        var setText = (delegate* unmanaged<nint, char*, void>)(GameMemory.ExeBase + Offsets.GameFunctions.SetPartText);
        fixed (char* title = GetSideMenuText().Title)
            setText(textField, title == null ? gameTitle : title);
    }

    /// <summary>
    /// GAME THREAD: the side menu looks its title up. When the Mod gives a summary line, it is written into our summary field
    /// (under the same clip) first; then the game's own lookup runs.
    /// </summary>
    [UnmanagedCallersOnly]
    private static nint OnTitleLookedUp(nint parent, nint storage, byte* partName)
    {
        const int PartSize = 0x60; // the game's part object

        var find = (delegate* unmanaged<nint, nint, byte*, nint>)(GameMemory.ExeBase + Offsets.GameFunctions.FindWindowPart);
        string? summary = GetSideMenuText().Summary;
        if (summary is not null)
        {
            byte* part = stackalloc byte[PartSize];
            // The lookup gives a temporary game value that holds a reference to the field.
            fixed (byte* name = SummaryPartName)
                find(parent, (nint)part, name);

            var setText = (delegate* unmanaged<nint, char*, void>)(GameMemory.ExeBase + Offsets.GameFunctions.SetPartText);
            if (*(nint*)(part + Offsets.WindowPart.TextTarget) != 0)
            {
                fixed (char* text = summary)
                    setText((nint)part + Offsets.WindowPart.TextTarget, text);
            }

            *(nint*)part = GameMemory.ExeBase + Offsets.Executable.PlainWindowPartVtable;
            ((delegate* unmanaged<nint, void>)(GameMemory.ExeBase + Offsets.GameFunctions.ReleaseWindowPart))((nint)part + Offsets.WindowPart.Value);
        }
        return find(parent, storage, partName);
    }

    /// <summary>
    /// GAME THREAD: what the Mod wants to show now, or nothing (the game's own texts) when the Mod fails to answer.
    /// </summary>
    private static SideMenuText GetSideMenuText()
    {
        try
        {
            return getText();
        }
        catch (Exception)
        {
            return default; // never into the game's code
        }
    }
}
