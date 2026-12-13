using System.Runtime.InteropServices;
using Nightclash.GameApi.Game;

namespace Nightclash.GameApi.Repositories;

/// <summary>
/// The layout files (menu/*.gfx) the game has in memory. A window only finds a layout that was loaded before; the game asks for
/// its own at startup, so ours has to be asked for the same way (re/GFX_UI.md §11).
/// </summary>
internal static unsafe class LayoutRepository
{
    /// <summary>
    /// What the game puts in front of the name each time it asks for a layout.
    /// </summary>
    const int MenuLayout = 0x0B;

    static readonly (int Function, byte[] FirstBytes)[] Signatures =
    [
        (Offsets.GameFunctions.LoadLayout, [0x48, 0x8B, 0x49, 0x08, 0x48, 0x85, 0xC9, 0x0F, 0x85]),
        (Offsets.GameFunctions.IsLayoutLoaded, [0xE9, 0x12, 0x40, 0x20, 0xFF]),
    ];

    [StructLayout(LayoutKind.Sequential)]
    readonly record struct Request(int Kind, int Flag, nint FileName);

    /// <summary>
    /// Throws when the functions are not the ones of game 1.03.3.
    /// </summary>
    public static void EnsureGameFunctions() => MenuRepository.Ensure(Signatures);

    /// <summary>
    /// GAME THREAD. Starts loading menu/(name).gfx in the background; nothing happens when it was asked for before. The game
    /// keeps `fileName` (utf-16), so it must never be freed.
    /// </summary>
    public static void Load(nint fileName)
    {
        Request request = new(MenuLayout, 0, fileName);
        ((delegate* unmanaged<nint, Request*, void>)(GameMemory.ExeBase + Offsets.GameFunctions.LoadLayout))(Manager(), &request);
    }

    /// <summary>
    /// GAME THREAD. False while it loads, and for a file that does not exist.
    /// </summary>
    public static bool IsLoaded(nint fileName)
    {
        Request request = new(MenuLayout, 0, fileName);
        return ((delegate* unmanaged<nint, Request*, byte>)(GameMemory.ExeBase + Offsets.GameFunctions.IsLayoutLoaded))(Manager(), &request) != 0;
    }

    static nint Manager()
    {
        nint manager = GameMemory.Read<nint>(GameMemory.ExeBase + Offsets.Executable.ScaleformManager);
        return manager != 0 ? manager : throw new InvalidOperationException("the game's menu system is not there yet");
    }
}
