using System.Text;
using Nightclash.GameApi.Game;

namespace Nightclash.GameApi.Repositories;

/// <summary>
/// Finds a named part of an open window (a text, a picture, an icon) and changes it, with the game's own functions
/// (re/GFX_UI.md §10). Everything here must run inside the window's own update: only then is the window sure to exist. A part
/// the layout does not have is ignored by the game itself, so there is nothing to answer.
/// </summary>
internal static unsafe class WindowPartRepository
{
    /// <summary>
    /// Room for the game's part object (0x60 bytes) while we hold it (every function below and FindPart).
    /// </summary>
    private const int PartBuffer = 0x100;

    /// <summary>
    /// Every part we add to one of our own windows sits in this clip of the layout (Nightclash.Tools ScreenLayoutPatch).
    /// </summary>
    private const string BaseClip = "Base/";

    /// <summary>
    /// The game functions that change a window's parts are the ones of game 1.03.3. False (and the log says which one) when
    /// not: then no part may be changed.
    /// </summary>
    public static bool HasKnownGameFunctions()
    {
        (int Function, byte[] FirstBytes)[] signatures =
        [
            (Offsets.GameFunctions.FindWindowPart, [0xE9, 0x7E, 0x84, 0x41, 0x05]),
            (Offsets.GameFunctions.ReleaseWindowPart, [0xE9, 0x61, 0xB8, 0x0B, 0x00]),
            (Offsets.GameFunctions.SetPartText, [0x40, 0x53, 0x48, 0x83, 0xEC, 0x20, 0x48, 0x8B, 0x09, 0x48, 0x8B, 0xDA]),
            (Offsets.GameFunctions.SetPartVisible, [0xE9, 0xD0, 0x66, 0x0E, 0x00]),
            (Offsets.GameFunctions.SetPartIcon, [0x48, 0x89, 0x5C, 0x24, 0x20, 0x55, 0x56, 0x57, 0x41, 0x54, 0x41, 0x55, 0x41, 0x56]),
            (Offsets.GameFunctions.ShowPartFrame, [0x48, 0x89, 0x5C, 0x24, 0x08, 0x57, 0x48, 0x83, 0xEC, 0x20, 0x48, 0x8B, 0x09, 0x8B, 0xFA]),
            (Offsets.GameFunctions.SetPartPosition, [0x4C, 0x8B, 0xDC, 0x53, 0x48, 0x81, 0xEC, 0x30, 0x01, 0x00, 0x00, 0x41, 0x0F, 0x29, 0x73, 0xE8]),
        ];

        foreach ((int function, byte[] firstBytes) in signatures)
            for (int index = 0; index < firstBytes.Length; index++)
                if (GameMemory.Read<byte>(GameMemory.ExeBase + function + index) != firstBytes[index])
                {
                    Log.Error($"[SCREEN] exe+0x{function:X} does not match game 1.03.3: window parts stay as the layout has them");
                    return false;
                }
        return true;
    }

    /// <summary>
    /// Shows `text` in a text part of the window.
    /// </summary>
    public static void UpdatePartText(nint window, string part, string text)
    {
        UpdateScenePartText(window + Offsets.MenuWindow.Scene, BaseClip + part, text);
    }

    /// <summary>
    /// Shows `text` in a text part of a scene: a window's (its MenuWindow.Scene) or the HUD, which is a scene itself. `path` is
    /// the part's name, with the clips it sits in before it ("Base/Title").
    /// </summary>
    public static void UpdateScenePartText(nint scene, string path, string text)
    {
        byte* found = stackalloc byte[PartBuffer];
        FindPart(scene, path, found);
        fixed (char* line = text)
            ((delegate* unmanaged<byte*, char*, void>)(GameMemory.ExeBase + Offsets.GameFunctions.SetPartText))(found + Offsets.WindowPart.TextTarget, line);
        ReleasePart(found);
    }

    /// <summary>
    /// Shows or hides a part of the window.
    /// </summary>
    public static void UpdatePartVisible(nint window, string part, bool visible)
    {
        byte* found = stackalloc byte[PartBuffer];
        FindPart(window + Offsets.MenuWindow.Scene, BaseClip + part, found);
        ((delegate* unmanaged<byte*, byte, void>)(GameMemory.ExeBase + Offsets.GameFunctions.SetPartVisible))(found, visible ? (byte)1 : (byte)0);
        ReleasePart(found);
    }

    /// <summary>
    /// Paints one of the game's menu icons over a picture, which keeps its size, and shows it. A texture that is not in memory
    /// hides it.
    /// </summary>
    public static void UpdatePartIcon(nint window, string part, int iconNumber)
    {
        const byte MenuIconKind = 3;
        const float IconScale = 0.1f;

        byte* icon = stackalloc byte[Offsets.MenuIcon.Size];
        new Span<byte>(icon, Offsets.MenuIcon.Size).Clear();
        *(float*)(icon + Offsets.MenuIcon.Scale) = IconScale;
        icon[Offsets.MenuIcon.Kind] = MenuIconKind;
        *(int*)(icon + Offsets.MenuIcon.Number) = iconNumber;

        byte* found = stackalloc byte[PartBuffer];
        FindPart(window + Offsets.MenuWindow.Scene, BaseClip + part, found);
        ((delegate* unmanaged<byte*, byte*, byte, void>)(GameMemory.ExeBase + Offsets.GameFunctions.SetPartIcon))(found, icon, 1);
        ReleasePart(found);
    }

    /// <summary>
    /// Shows one frame of a part's animation, which stays there. The first frame is 0.
    /// </summary>
    public static void UpdatePartFrame(nint window, string part, int frame)
    {
        byte* found = stackalloc byte[PartBuffer];
        FindPart(window + Offsets.MenuWindow.Scene, BaseClip + part, found);
        ((delegate* unmanaged<byte*, int, void>)(GameMemory.ExeBase + Offsets.GameFunctions.ShowPartFrame))(found + Offsets.WindowPart.FrameTarget, frame + 1);
        ReleasePart(found);
    }

    /// <summary>
    /// Puts a part of the window somewhere else, in pixels of the layout.
    /// </summary>
    public static void UpdatePartPosition(nint window, string part, int x, int y)
    {
        byte* found = stackalloc byte[PartBuffer];
        FindPart(window + Offsets.MenuWindow.Scene, BaseClip + part, found);
        ((delegate* unmanaged<byte*, float, float, byte*>)(GameMemory.ExeBase + Offsets.GameFunctions.SetPartPosition))(found + Offsets.WindowPart.Value, x, y);
        ReleasePart(found);
    }

    /// <summary>
    /// Asks the game for the scene's part at `path`; the game fills `found`, which must be released afterwards.
    /// </summary>
    private static void FindPart(nint scene, string path, byte* found)
    {
        new Span<byte>(found, PartBuffer).Clear();
        // The path is a format string for the game: part names are letters and digits only (checked when the layout is built).
        Span<byte> name = stackalloc byte[path.Length + 1];
        Encoding.ASCII.GetBytes(path, name);
        name[^1] = 0;
        fixed (byte* start = name)
            ((delegate* unmanaged<nint, byte*, byte*, byte*>)(GameMemory.ExeBase + Offsets.GameFunctions.FindWindowPart))(scene, found, start);
    }

    /// <summary>
    /// Gives the part back to the game.
    /// </summary>
    private static void ReleasePart(byte* found) =>
        ((delegate* unmanaged<byte*, void>)(GameMemory.ExeBase + Offsets.GameFunctions.ReleaseWindowPart))(found + Offsets.WindowPart.Value);
}
