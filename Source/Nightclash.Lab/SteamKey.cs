using System.Diagnostics;
using Microsoft.Win32;

namespace Nightclash.Lab;

/// <summary>
/// Steam's registry key HKCU\Software\Valve\Steam\ActiveProcess is where the game's steam_api64.dll looks for the running Steam:
/// SteamClientDll64 (the DLL to load) and pid (a process that must be alive). While an instance starts, the lab points them at that
/// instance's emulator; once the game has loaded the DLL, the real values go back. The key is one for the whole PC, so instances
/// start one after another. This is what Nucleus Co-op's steamclient_loader_x64.bat does.
/// </summary>
public static class SteamKey
{
    const string KeyPath = @"Software\Valve\Steam\ActiveProcess";

    public sealed record Saved(string? SteamClientDll64, int? Pid);

    public static Saved Read()
    {
        using RegistryKey? key = Registry.CurrentUser.OpenSubKey(KeyPath);
        return new Saved(key?.GetValue("SteamClientDll64") as string, key?.GetValue("pid") as int?);
    }

    /// <summary>
    /// Points the key at `emulatorDll`. The pid is the desktop shell's (explorer.exe): it stays alive for as long as the games run, so
    /// this command may exit. [HYPOTHESIS: steam_api only checks that the pid is alive; Launch2Instances.ps1 used its own pid and stayed open.]
    /// </summary>
    public static void PointAt(string emulatorDll)
    {
        int pid = Process.GetProcessesByName("explorer").OrderBy(p => p.StartTime).Select(p => p.Id).FirstOrDefault();
        if (pid == 0)
            pid = Environment.ProcessId;
        using RegistryKey key = Registry.CurrentUser.CreateSubKey(KeyPath);
        key.SetValue("SteamClientDll64", emulatorDll, RegistryValueKind.String);
        key.SetValue("pid", pid, RegistryValueKind.DWord);
    }

    public static void Restore(Saved saved)
    {
        using RegistryKey key = Registry.CurrentUser.CreateSubKey(KeyPath);
        if (saved.SteamClientDll64 is null)
            key.DeleteValue("SteamClientDll64", throwOnMissingValue: false);
        else
            key.SetValue("SteamClientDll64", saved.SteamClientDll64, RegistryValueKind.String);
        if (saved.Pid is null)
            key.DeleteValue("pid", throwOnMissingValue: false);
        else
            key.SetValue("pid", saved.Pid.Value, RegistryValueKind.DWord);
    }
}
