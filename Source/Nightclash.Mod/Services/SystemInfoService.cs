using System.Diagnostics;
using Microsoft.Win32;

#pragma warning disable CA1416 // the registry is Windows only, and so is the mod

namespace Nightclash.Mod.Services;

/// <summary>
/// The mod, the game and the player's PC in one line: the first line of every log file.
/// </summary>
public static class SystemInfoService
{
    /// <summary>
    /// The line. What cannot be read says "unknown": it never throws.
    /// </summary>
    public static string GetSystemInfo()
    {
        DateTimeOffset now = DateTimeOffset.Now;
        long memoryGb = (long)Math.Round(GC.GetGCMemoryInfo().TotalAvailableMemoryBytes / (1024.0 * 1024 * 1024));

        return $"[SYSTEM] mod={ApiBuild.ModVersion} game={GetGameVersion()} date={now:yyyy-MM-dd HH:mm:ss zzz} " +
            $"windows={Environment.OSVersion.Version} cpu=\"{GetProcessorName()}\" threads={Environment.ProcessorCount} " +
            $"ram={memoryGb}GB gpu=\"{GetGraphicsCards()}\"";
    }

    private static string GetGameVersion()
    {
        try
        {
            return FileVersionInfo.GetVersionInfo(Environment.ProcessPath ?? "").FileVersion ?? "unknown";
        }
        catch
        {
            return "unknown";
        }
    }

    private static string GetProcessorName()
    {
        const string ProcessorKey = @"HARDWARE\DESCRIPTION\System\CentralProcessor\0";

        try
        {
            using RegistryKey? key = Registry.LocalMachine.OpenSubKey(ProcessorKey);
            string? name = key?.GetValue("ProcessorNameString") as string;
            return name != null ? name.Trim() : "unknown";
        }
        catch
        {
            return "unknown";
        }
    }

    /// <summary>
    /// Every graphics card Windows has a driver for, with the driver's version: "name (driver), name (driver)".
    /// </summary>
    private static string GetGraphicsCards()
    {
        // Windows' own class of display adapters: one numbered key ("0000", "0001"...) per card.
        const string DisplayAdaptersKey = @"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}";

        try
        {
            using RegistryKey? adapters = Registry.LocalMachine.OpenSubKey(DisplayAdaptersKey);
            if (adapters == null)
            {
                return "unknown";
            }

            var cards = new List<string>();
            foreach (string number in adapters.GetSubKeyNames())
            {
                if (!int.TryParse(number, out _))
                {
                    continue; // "Properties" and the like: no card, and not readable
                }
                using RegistryKey? card = adapters.OpenSubKey(number);
                string? name = card?.GetValue("DriverDesc") as string;
                if (name != null)
                {
                    cards.Add($"{name} ({card?.GetValue("DriverVersion") as string ?? "unknown"})");
                }
            }
            return cards.Count != 0 ? string.Join(", ", cards) : "unknown";
        }
        catch
        {
            return "unknown";
        }
    }
}
