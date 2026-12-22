using System.Runtime.InteropServices;

namespace Nightclash.Mod.Services;

/// <summary>
/// Reads the keyboard through Windows, for dev keys. Only counts keys pressed for the focused window,
/// so with two instances open a key acts on one game only. (Mostly a Leo problem tbh)
/// </summary>
public static partial class KeyboardService
{
    public const int F8 = 0x77; // Windows virtual-key codes
    public const int F10 = 0x79;
    public const int MouseLeft = 0x01;
    public const int MouseRight = 0x02;

    [LibraryImport("user32")]
    private static partial short GetAsyncKeyState(int virtualKey);

    [LibraryImport("user32")]
    private static partial nint GetForegroundWindow();

    [LibraryImport("user32")]
    private static partial uint GetWindowThreadProcessId(nint window, out uint processId);

    internal static nint FocusedWindow()
    {
        nint window = GetForegroundWindow();
        return window != 0 && GetWindowThreadProcessId(window, out uint processId) != 0 &&
            processId == (uint)Environment.ProcessId ? window : 0;
    }

    internal static bool IsPhysicallyDown(int virtualKey) => (GetAsyncKeyState(virtualKey) & 0x8000) != 0;
}
