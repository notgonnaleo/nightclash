using System.Runtime.InteropServices;

namespace Nightclash.GameApi.Game;

/// <summary>
/// Mod driver interface to actually manage the game memory addresses
/// </summary>
internal static unsafe partial class GameMemory
{
    /// <summary>
    /// Where nightreign.exe starts in memory; every address in Offsets.Executable and Offsets.GameFunctions is added to it.
    /// Set once by GameModule.Find, before anything else runs.
    /// </summary>
    public static nint ExeBase { get; set; }

    /// <summary>
    /// Copy the process address bytes into an actual variable and uses MarshalAs to parses 
    /// it into boolen to confirm if the read succeeded or not 
    /// </summary>
    /// <param name="process"></param>
    /// <param name="address"></param>
    /// <param name="buffer"></param>
    /// <param name="size"></param>
    /// <param name="bytesRead"></param>
    /// <returns></returns>
    [LibraryImport("kernel32", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool ReadProcessMemory(nint process, nint address, void* buffer, nuint size, out nuint bytesRead);

    /// <summary>
    /// Copy our variable value into the process address bytes and uses MarshalAs to parses 
    /// it into boolen to confirm if the write succeeded or not 
    /// </summary>
    /// <param name="process"></param>
    /// <param name="address"></param>
    /// <param name="buffer"></param>
    /// <param name="size"></param>
    /// <param name="bytesRead"></param>
    /// <returns></returns>
    [LibraryImport("kernel32", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool WriteProcessMemory(nint process, nint address, void* buffer, nuint size, out nuint bytesWritten);

    /// <summary>
    /// Get the executable handle value, with this the OS allows our code to have permission to read and write into the game memory.
    /// </summary>
    /// <returns></returns>
    [LibraryImport("kernel32")]
    private static partial nint GetCurrentProcess();

    /// <summary>
    /// Get memory bytes by address
    /// </summary>
    /// <typeparam name="T"></typeparam>
    /// <param name="address"></param>
    /// <returns></returns>
    /// <exception cref="InvalidOperationException"></exception>
    public static T Read<T>(nint address) where T : unmanaged
    {
        T value = default;
        bool success = ReadProcessMemory(GetCurrentProcess(), address, &value, (nuint)sizeof(T), out nuint bytesRead);

        if (!success || bytesRead != (nuint)sizeof(T))
            throw new InvalidOperationException($"cannot read game memory at 0x{address:X}");

        return value;
    }

    /// <summary>Reads an entire memory range, returning false if it became unreadable.</summary>
    internal static bool TryReadBytes(nint address, Span<byte> destination)
    {
        fixed (byte* buffer = destination)
        {
            return ReadProcessMemory(GetCurrentProcess(), address, buffer, (nuint)destination.Length, out nuint bytesRead)
                && bytesRead == (nuint)destination.Length;
        }
    }

    /// <summary>Writes an entire memory range in one call, returning false if it was not all written.</summary>
    internal static bool TryWriteBytes(nint address, ReadOnlySpan<byte> source)
    {
        fixed (byte* buffer = source)
        {
            return WriteProcessMemory(GetCurrentProcess(), address, buffer, (nuint)source.Length, out nuint bytesWritten)
                && bytesWritten == (nuint)source.Length;
        }
    }

    /// <summary>
    /// Inserts value bytes into the specified address
    /// </summary>
    /// <typeparam name="T"></typeparam>
    /// <param name="address"></param>
    /// <param name="value"></param>
    /// <exception cref="InvalidOperationException"></exception>
    public static void Write<T>(nint address, T value) where T : unmanaged
    {
        bool success = WriteProcessMemory(GetCurrentProcess(), address, &value, (nuint)sizeof(T), out nuint bytesRead);

        if (!success || bytesRead != (nuint)sizeof(T))
            throw new InvalidOperationException($"cannot write game memory at 0x{address:X}");
    }
}