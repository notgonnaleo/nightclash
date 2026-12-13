using System.Diagnostics;

namespace Nightclash.Mod.Game;

/// <summary>
/// The game's exe (nightreign.exe) as loaded in memory: where it starts, how big it is, which build it is.
/// Every game address we use later is <c>Base + offset</c>, and the offsets only hold for one game build.
/// </summary>
public sealed record GameModule(string Path, nint Base, int Size, string? FileVersion)
{
    /// <summary>
    /// "MZ": the first two bytes of every Windows exe/DLL.
    /// </summary>
    const ushort MzSignature = 0x5A4D;
    /// <summary>
    /// "PE\0\0": the first four bytes of the PE header.
    /// </summary>
    const uint PeSignature = 0x00004550;
    /// <summary>
    /// Offset in the file start where the PE header's position is stored.
    /// </summary>
    const int PeHeaderPointerOffset = 0x3C;
    /// <summary>
    /// Offset of SizeOfImage from the start of the PE header (64-bit exe).
    /// </summary>
    const int SizeOfImageOffset = 0x50;

    public static unsafe GameModule Find()
    {
        string path = Environment.ProcessPath ?? "Unknown";
        nint baseAddress = Native.ExeBaseAddress();
        byte* start = (byte*)baseAddress;

        // Our first read of game memory: the exe must start with "MZ".
        ushort mz = *(ushort*)start;
        if (mz != MzSignature)
            throw new InvalidOperationException($"no MZ signature at 0x{baseAddress:X} (read 0x{mz:X4})");

        // At 0x3C is the position of the PE header; check its signature, then read the image size from it.
        int peHeaderPosition = *(int*)(start + PeHeaderPointerOffset);
        byte* peHeader = start + peHeaderPosition;
        if (*(uint*)peHeader != PeSignature)
            throw new InvalidOperationException($"no PE signature at 0x{(nint)peHeader:X}");
        int size = *(int*)(peHeader + SizeOfImageOffset);

        return new GameModule(path, baseAddress, size, ReadFileVersion(path));
    }

    /// <summary>The exe's FileVersion (Properties > Details in Explorer), or null if it cannot be read.</summary>
    static string? ReadFileVersion(string path)
    {
        try
        {
            return FileVersionInfo.GetVersionInfo(path).FileVersion;
        }
        catch
        {
            return null;
        }
    }
}
