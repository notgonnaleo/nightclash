using System.Runtime.InteropServices;

namespace Nightclash.GameApi.Game;

/// <summary>Calls into Windows (kernel32) that .NET has no managed API for.</summary>
internal static unsafe partial class Native
{
    /// <summary>
    /// Mod DLL folder. Not <c>AppContext.BaseDirectory</c>: inside the game that can be the game's folder.
    /// </summary>
    public static string DllDirectory()
    {
        const uint FromAddress = 0x4, UnchangedRefCount = 0x2;

        // Any address inside our DLL works (this project is compiled into the mod's DLL).
        nint addressInOurDll = (nint)(delegate* unmanaged<void>)&InsideOurDll;

        // "Which DLL contains this address?"
        if (!GetModuleHandleExW(FromAddress | UnchangedRefCount, addressInOurDll, out nint module))
            throw new InvalidOperationException($"GetModuleHandleExW failed, error {Marshal.GetLastPInvokeError()}");

        // "What is the full path of that DLL?"
        char* buffer = stackalloc char[1024];
        uint length = GetModuleFileNameW(module, buffer, 1024);
        if (length == 0)
            throw new InvalidOperationException($"GetModuleFileNameW failed, error {Marshal.GetLastPInvokeError()}");

        string dllPath = new string(buffer, 0, (int)length);
        return Path.GetDirectoryName(dllPath)!;
    }

    [UnmanagedCallersOnly]
    static void InsideOurDll() { }

    /// <summary>
    /// Address where the game's exe (nightreign.exe) starts in memory. Changes on every launch (ASLR).
    /// </summary>
    public static nint ExeBaseAddress()
    {
        // GetModuleHandleW(null) = "the module of the process's own .exe".
        nint baseAddress = GetModuleHandleW(null);
        if (baseAddress == 0)
            throw new InvalidOperationException($"GetModuleHandleW failed, error {Marshal.GetLastPInvokeError()}");
        return baseAddress;
    }

    [LibraryImport("kernel32", SetLastError = true)]
    private static partial nint GetModuleHandleW(char* moduleName);

    [LibraryImport("kernel32", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetModuleHandleExW(uint flags, nint address, out nint module);

    [LibraryImport("kernel32", SetLastError = true)]
    private static partial uint GetModuleFileNameW(nint module, char* buffer, uint size);
}
