using System.Runtime.InteropServices;

namespace Nightclash.Mod.Services;

/// <summary>
/// Reads the keyboard through Windows, for dev keys. Only counts keys pressed for the focused window,
/// so with two instances open a key acts on one game only. (Mostly a Leo problem tbh)
/// </summary>
public static partial class KeyboardService
{
    public const int F9 = 0x78; // Windows virtual-key code for F9

    [LibraryImport("user32")]
    private static partial short GetAsyncKeyState(int virtualKey);

    [LibraryImport("user32")]
    private static partial nint GetForegroundWindow();

    [LibraryImport("user32")]
    private static partial uint GetWindowThreadProcessId(nint window, out uint processId);

    public static bool IsDown(int virtualKey)
    {
        GetWindowThreadProcessId(GetForegroundWindow(), out uint processId);
        if (processId != (uint)Environment.ProcessId)
            return false;

        return (GetAsyncKeyState(virtualKey) & 0x8000) != 0;
    }
}
