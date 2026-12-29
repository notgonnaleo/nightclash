using System.Diagnostics;
using Nightclash.GameApi.Game;

namespace Nightclash.GameApi;

/// <summary>
/// The game's exe (nightreign.exe) as loaded in memory: where it starts and which build it is.
/// Every game address we use later is <c>GameMemory.ExeBase + offset</c>, and the offsets only hold for one game build.
/// </summary>
public sealed class GameModule
{
    /// <summary>
    /// The only game version this project knows.
    /// </summary>
    public const string SupportedVersion = Offsets.GameVersion;

    readonly nint baseAddress;

    GameModule(nint baseAddress, string? fileVersion)
    {
        this.baseAddress = baseAddress;
        FileVersion = fileVersion;
    }

    public string? FileVersion { get; }

    /// <summary>
    /// False: every address would be wrong, nothing of this project may be used.
    /// </summary>
    public bool IsSupported => FileVersion == SupportedVersion;

    public override string ToString() => $"base=0x{baseAddress:X} version={FileVersion}";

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
    /// Finds the exe. Call it first: the rest of this project needs the address it stores.
    /// </summary>
    public static unsafe GameModule Find()
    {
        string path = Environment.ProcessPath ?? "Unknown";
        nint baseAddress = Native.ExeBaseAddress();
        byte* start = (byte*)baseAddress;

        // Our first read of game memory: the exe must start with "MZ".
        ushort mz = *(ushort*)start;
        if (mz != MzSignature)
            throw new InvalidOperationException($"no MZ signature at 0x{baseAddress:X} (read 0x{mz:X4})");

        // At 0x3C is the position of the PE header; check its signature, so we know it really is an exe.
        int peHeaderPosition = *(int*)(start + PeHeaderPointerOffset);
        byte* peHeader = start + peHeaderPosition;
        if (*(uint*)peHeader != PeSignature)
            throw new InvalidOperationException($"no PE signature at 0x{(nint)peHeader:X}");

        GameMemory.ExeBase = baseAddress;
        return new GameModule(baseAddress, ReadFileVersion(path));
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
