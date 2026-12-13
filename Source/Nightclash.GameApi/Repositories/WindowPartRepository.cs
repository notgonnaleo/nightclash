using System.Text;
using Nightclash.GameApi.Game;

namespace Nightclash.GameApi.Repositories;

/// <summary>
/// Finds a named part of an open window and changes it, with the game's own functions (re/GFX_UI.md §10). Everything here must
/// run inside the window's own update: only then is the window sure to exist. A part the layout does not have is ignored by
/// the game itself.
/// </summary>
internal static unsafe class WindowPartRepository
{
    /// <summary>
    /// Every part we add sits in this clip of the layout (Nightclash.Tools ScreenLayoutPatch).
    /// </summary>
    const string BaseClip = "Base/";

    /// <summary>
    /// More than the game's part object (0x60 bytes).
    /// </summary>
    const int PartBuffer = 0x100;

    static readonly (int Function, byte[] FirstBytes)[] Signatures =
    [
        (Offsets.GameFunctions.FindWindowPart, [0xE9, 0x7E, 0x84, 0x41, 0x05]),
        (Offsets.GameFunctions.ReleaseWindowPart, [0xE9, 0x61, 0xB8, 0x0B, 0x00]),
        (Offsets.GameFunctions.SetPartText, [0x40, 0x53, 0x48, 0x83, 0xEC, 0x20, 0x48, 0x8B, 0x09, 0x48, 0x8B, 0xDA]),
        (Offsets.GameFunctions.SetPartVisible, [0xE9, 0xD0, 0x66, 0x0E, 0x00]),
        (Offsets.GameFunctions.SetPartIcon, [0x48, 0x89, 0x5C, 0x24, 0x20, 0x55, 0x56, 0x57, 0x41, 0x54, 0x41, 0x55, 0x41, 0x56]),
    ];

    /// <summary>
    /// Throws when the functions are not the ones of game 1.03.3.
    /// </summary>
    public static void EnsureGameFunctions() => MenuRepository.Ensure(Signatures);

    public static void SetText(nint window, string part, string text)
    {
        byte* found = stackalloc byte[PartBuffer];
        Find(window, part, found);
        fixed (char* line = text)
            ((delegate* unmanaged<byte*, char*, void>)(GameMemory.ExeBase + Offsets.GameFunctions.SetPartText))(found + Offsets.WindowPart.TextTarget, line);
        Release(found);
    }

    public static void SetVisible(nint window, string part, bool visible)
    {
        byte* found = stackalloc byte[PartBuffer];
        Find(window, part, found);
        ((delegate* unmanaged<byte*, byte, void>)(GameMemory.ExeBase + Offsets.GameFunctions.SetPartVisible))(found, visible ? (byte)1 : (byte)0);
        Release(found);
    }

    /// <summary>
    /// Paints one of the game's menu icons over a picture, which keeps its size, and shows it. A texture that is not in memory
    /// hides it.
    /// </summary>
    public static void SetIcon(nint window, string part, int number)
    {
        const byte MenuIconKind = 3;
        byte* icon = stackalloc byte[Offsets.MenuIcon.Size];
        new Span<byte>(icon, Offsets.MenuIcon.Size).Clear();
        *(float*)(icon + Offsets.MenuIcon.Scale) = 0.1f;
        icon[Offsets.MenuIcon.Kind] = MenuIconKind;
        *(int*)(icon + Offsets.MenuIcon.Number) = number;

        byte* found = stackalloc byte[PartBuffer];
        Find(window, part, found);
        ((delegate* unmanaged<byte*, byte*, byte, void>)(GameMemory.ExeBase + Offsets.GameFunctions.SetPartIcon))(found, icon, 1);
        Release(found);
    }

    static void Find(nint window, string part, byte* found)
    {
        new Span<byte>(found, PartBuffer).Clear();
        // The path is a format string for the game: part names are letters and digits only (checked when the layout is built).
        Span<byte> path = stackalloc byte[BaseClip.Length + part.Length + 1];
        Encoding.ASCII.GetBytes(BaseClip + part, path);
        path[^1] = 0;
        fixed (byte* name = path)
            ((delegate* unmanaged<nint, byte*, byte*, byte*>)(GameMemory.ExeBase + Offsets.GameFunctions.FindWindowPart))(window + Offsets.MenuWindow.Scene, found, name);
    }

    static void Release(byte* found) =>
        ((delegate* unmanaged<byte*, void>)(GameMemory.ExeBase + Offsets.GameFunctions.ReleaseWindowPart))(found + Offsets.WindowPart.Value);
}
