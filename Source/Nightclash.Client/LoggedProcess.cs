using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace Nightclash;

internal static class LoggedProcess
{
    private const uint GenericRead = 0x80000000, GenericWrite = 0x40000000;
    private const uint ShareRead = 1, ShareWrite = 2, CreateAlways = 2, OpenExisting = 3;
    private const uint StartfUseStdHandles = 0x100, CreateNoWindow = 0x08000000;
    private const uint WaitObject = 0, WaitTimeout = 0x102;

    [StructLayout(LayoutKind.Sequential)]
    private struct SecurityAttributes { public uint Length; public IntPtr SecurityDescriptor; [MarshalAs(UnmanagedType.Bool)] public bool InheritHandle; }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct StartupInfo
    {
        public uint Size; public string? Reserved, Desktop, Title;
        public uint X, Y, XSize, YSize, XCountChars, YCountChars, FillAttribute, Flags;
        public ushort ShowWindow, Reserved2Size; public IntPtr Reserved2, StandardInput, StandardOutput, StandardError;
    }
    [StructLayout(LayoutKind.Sequential)]
    private struct ProcessInformation { public IntPtr Process, Thread; public uint ProcessId, ThreadId; }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeFileHandle CreateFileW(string name, uint access, uint share, ref SecurityAttributes security, uint disposition, uint flags, IntPtr template);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CreateProcessW(string application, StringBuilder commandLine, IntPtr processAttributes, IntPtr threadAttributes, [MarshalAs(UnmanagedType.Bool)] bool inheritHandles, uint flags, IntPtr environment, string directory, ref StartupInfo startup, out ProcessInformation process);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern uint WaitForSingleObject(IntPtr handle, uint milliseconds);
    [DllImport("kernel32.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool GetExitCodeProcess(IntPtr handle, out uint exitCode);
    [DllImport("kernel32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool CloseHandle(IntPtr handle);

    internal static string Quote(string value)
    {
        var result = new StringBuilder("\"");
        int slashes = 0;
        foreach (char c in value)
        {
            if (c == '\\') { slashes++; continue; }
            if (c == '"') { result.Append('\\', slashes * 2 + 1); result.Append('"'); }
            else { result.Append('\\', slashes); result.Append(c); }
            slashes = 0;
        }
        result.Append('\\', slashes * 2); result.Append('"');
        return result.ToString();
    }

    public static async Task StartAsync(string executable, IReadOnlyList<string> arguments, string workingDirectory, string logPath, TimeSpan observationWindow)
    {
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException("This launcher currently starts the Windows game on Windows.");
        var security = new SecurityAttributes { Length = (uint)Marshal.SizeOf<SecurityAttributes>(), InheritHandle = true };
        using var log = CreateFileW(logPath, GenericWrite, ShareRead | ShareWrite, ref security, CreateAlways, 0, IntPtr.Zero);
        if (log.IsInvalid) throw new Win32Exception(Marshal.GetLastWin32Error(), "Could not open the launcher log.");
        using var input = CreateFileW("NUL", GenericRead, ShareRead | ShareWrite, ref security, OpenExisting, 0, IntPtr.Zero);
        if (input.IsInvalid) throw new Win32Exception(Marshal.GetLastWin32Error(), "Could not open the loader input.");
        var startup = new StartupInfo { Size = (uint)Marshal.SizeOf<StartupInfo>(), Flags = StartfUseStdHandles, StandardInput = input.DangerousGetHandle(), StandardOutput = log.DangerousGetHandle(), StandardError = log.DangerousGetHandle() };
        var command = new StringBuilder(Quote(executable));
        foreach (string argument in arguments) command.Append(' ').Append(Quote(argument));
        if (!CreateProcessW(executable, command, IntPtr.Zero, IntPtr.Zero, true, CreateNoWindow, IntPtr.Zero, workingDirectory, ref startup, out var process))
            throw new Win32Exception(Marshal.GetLastWin32Error(), "Could not start the mod loader.");
        CloseHandle(process.Thread);
        try
        {
            uint result = await Task.Run(() => WaitForSingleObject(process.Process, (uint)observationWindow.TotalMilliseconds));
            if (result == WaitTimeout) return;
            if (result != WaitObject || !GetExitCodeProcess(process.Process, out uint exitCode)) throw new Win32Exception(Marshal.GetLastWin32Error());
            if (exitCode != 0) throw new InvalidOperationException($"The mod loader exited with code {exitCode}. See {logPath}.");
        }
        finally { CloseHandle(process.Process); }
    }
}
