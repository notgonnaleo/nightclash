using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace Nightclash.Mod.Services;

internal static unsafe partial class ConsoleTiming
{
    internal const int DefaultHz = 60;

    internal static int ReadRefreshRate(nint window)
    {
        if (window == 0)
            return DefaultHz;

        nint monitor = MonitorFromWindow(window, 2); // MONITOR_DEFAULTTONEAREST
        MonitorInfo info = new() { Size = (uint)sizeof(MonitorInfo) };
        DisplayMode mode = new() { Size = (ushort)sizeof(DisplayMode) };
        if (GetMonitorInfoW(monitor, &info) == 0 ||
            EnumDisplaySettingsW(info.Device, -1, &mode) == 0 ||
            (mode.Fields & 0x400000) == 0 || mode.Frequency <= 1)
            return DefaultHz;

        return (int)mode.Frequency;
    }

    // Keep the timer local to the mod thread so high-Hz displays can use short
    // waits without changing the Windows timer resolution for the whole game.
    internal static SafeWaitHandle CreateTimer() =>
        CreateWaitableTimerExW(0, 0, 2, 0x100002); // HIGH_RESOLUTION, SYNCHRONIZE | TIMER_MODIFY_STATE

    internal static void Wait(SafeWaitHandle timer, long remaining)
    {
        long dueTime = -Math.Max(1, remaining * TimeSpan.TicksPerSecond / Stopwatch.Frequency);
        if (!timer.IsInvalid && SetWaitableTimer(timer, in dueTime, 0, 0, 0, 0) != 0 &&
            WaitForSingleObject(timer, uint.MaxValue) == 0)
            return;

        Thread.Sleep((int)Math.Ceiling(remaining * 1000.0 / Stopwatch.Frequency));
    }

    // Win32 MONITORINFOEXW and DEVMODEW, with just the fields used by the query.
    [StructLayout(LayoutKind.Explicit, Size = 104)]
    struct MonitorInfo
    {
        [FieldOffset(0)] public uint Size;
        [FieldOffset(40)] public fixed char Device[32];
    }

    [StructLayout(LayoutKind.Explicit, Size = 220)]
    struct DisplayMode
    {
        [FieldOffset(68)] public ushort Size;
        [FieldOffset(72)] public uint Fields;
        [FieldOffset(184)] public uint Frequency;
    }

    [LibraryImport("user32")] private static partial nint MonitorFromWindow(nint window, uint flags);
    [LibraryImport("user32")] private static partial int GetMonitorInfoW(nint monitor, MonitorInfo* info);
    [LibraryImport("user32")] private static partial int EnumDisplaySettingsW(char* device, int mode, DisplayMode* settings);
    [LibraryImport("kernel32")] private static partial SafeWaitHandle CreateWaitableTimerExW(nint attributes, nint name, uint flags, uint access);
    [LibraryImport("kernel32")] private static partial int SetWaitableTimer(SafeWaitHandle timer, in long dueTime, int period, nint callback, nint argument, int resume);
    [LibraryImport("kernel32")] private static partial uint WaitForSingleObject(SafeWaitHandle timer, uint milliseconds);
}
