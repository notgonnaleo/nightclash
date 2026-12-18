using System.Runtime.InteropServices;
using Nightclash.GameApi.Game;

namespace Nightclash.GameApi.Repositories;

/// <summary>
/// The game's screen layout files (menu/*.gfx) in memory. A window only opens with a layout that was loaded before; the game
/// asks for its own at startup, so ours have to be asked for the same way (re/GFX_UI.md §11).
/// </summary>
internal static unsafe class LayoutRepository
{
    /// <summary>
    /// What the game puts in front of the file name each time it asks for a layout (both functions below take it).
    /// </summary>
    private const int MenuLayout = 0x0B;

    [StructLayout(LayoutKind.Sequential)]
    private readonly record struct Request(int Kind, int Flag, nint FileName);

    /// <summary>
    /// The game functions that load layouts are the ones of game 1.03.3. False (and the log says which one) when not: then no
    /// layout of ours may be loaded.
    /// </summary>
    public static bool HasKnownGameFunctions()
    {
        (int Function, byte[] FirstBytes)[] signatures =
        [
            (Offsets.GameFunctions.LoadLayout, [0x48, 0x8B, 0x49, 0x08, 0x48, 0x85, 0xC9, 0x0F, 0x85]),
            (Offsets.GameFunctions.IsLayoutLoaded, [0xE9, 0x12, 0x40, 0x20, 0xFF]),
        ];

        foreach ((int function, byte[] firstBytes) in signatures)
            for (int index = 0; index < firstBytes.Length; index++)
                if (GameMemory.Read<byte>(GameMemory.ExeBase + function + index) != firstBytes[index])
                {
                    Log.Error($"[SCREEN] exe+0x{function:X} does not match game 1.03.3: no layout of ours loads");
                    return false;
                }
        return true;
    }

    /// <summary>
    /// GAME THREAD. Starts loading menu/(name).gfx in the background; nothing happens when it was asked for before. The game
    /// keeps `fileName` (utf-16), so it must never be freed. False when the game's menu system is not there yet.
    /// </summary>
    public static bool StartLoadingLayout(nint fileName)
    {
        if (GetMenuSystem() is not { } menuSystem)
            return false;

        Request request = new(MenuLayout, 0, fileName);
        ((delegate* unmanaged<nint, Request*, void>)(GameMemory.ExeBase + Offsets.GameFunctions.LoadLayout))(menuSystem, &request);
        return true;
    }

    /// <summary>
    /// GAME THREAD. Whether the layout is in memory. False while it loads, for a file that does not exist, and while the
    /// game's menu system is not there yet (ask again the next frame).
    /// </summary>
    public static bool IsLayoutLoaded(nint fileName)
    {
        if (GetMenuSystem() is not { } menuSystem)
            return false;

        Request request = new(MenuLayout, 0, fileName);
        return ((delegate* unmanaged<nint, Request*, byte>)(GameMemory.ExeBase + Offsets.GameFunctions.IsLayoutLoaded))(menuSystem, &request) != 0;
    }

    /// <summary>
    /// The game's menu system (Scaleform), or null before the game made it.
    /// </summary>
    private static nint? GetMenuSystem()
    {
        nint manager = GameMemory.Read<nint>(GameMemory.ExeBase + Offsets.Executable.ScaleformManager);
        return manager != 0 ? manager : null;
    }
}
