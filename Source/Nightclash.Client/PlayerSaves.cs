using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace Nightclash;

internal static class PlayerSaves
{
    private static readonly object SaveLock = new();

    public static ulong? ActiveAccount()
    {
        if (!OperatingSystem.IsWindows()) return null;
        using var key = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam\ActiveProcess");
        if (key?.GetValue("ActiveUser") is not int user || user == 0) return null;
        if (key.GetValue("pid") is int pid && pid > 0)
        {
            try
            {
                using var process = Process.GetProcessById(pid);
                if (process.ProcessName.Equals("steam", StringComparison.OrdinalIgnoreCase)) return 0x0110000100000000UL + (uint)user;
            }
            catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception) { }
        }
        return FindActiveSteamFromLog((uint)user) ? 0x0110000100000000UL + (uint)user : null;
    }

    private static bool FindActiveSteamFromLog(uint user)
    {
        if (!OperatingSystem.IsWindows()) return false;
        try
        {
            using var steamKey = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam");
            if (steamKey?.GetValue("SteamPath") is not string root || string.IsNullOrWhiteSpace(root)) return false;
            string expected = Path.GetFullPath(Path.Combine(root, "steam.exe"));
            string path = Path.Combine(root, "logs", "connection_log.txt");
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            stream.Seek(Math.Max(0, stream.Length - 65536), SeekOrigin.Begin);
            using var reader = new StreamReader(stream, Encoding.UTF8);
            string tail = reader.ReadToEnd();
            foreach (var process in Process.GetProcessesByName("steam"))
            {
                using (process)
                {
                    try
                    {
                        string? actual = process.MainModule?.FileName;
                        if (actual is not null && Path.GetFullPath(actual).Equals(expected, StringComparison.OrdinalIgnoreCase) &&
                            LogIdentifiesActiveUser(tail, process.StartTime, user)) return true;
                    }
                    catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception or ArgumentException) { }
                }
            }
            return false;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or System.Security.SecurityException) { return false; }
    }

    internal static bool LogIdentifiesActiveUser(string text, DateTime processStart, uint user)
    {
        var entries = Regex.Matches(text, @"(?m)^\[(?<time>\d{4}-\d{2}-\d{2} \d{2}:\d{2}:\d{2})\] \[(?<state>[^,\]]+),[^\]]*\] \[U:1:(?<user>\d+)\]", RegexOptions.CultureInvariant);
        if (entries.Count == 0) return false;
        var entry = entries[^1];
        if (!DateTime.TryParseExact(entry.Groups["time"].Value, "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out var time) || time < processStart.AddSeconds(-1)) return false;
        return entry.Groups["state"].Value.Equals("Logged On", StringComparison.OrdinalIgnoreCase) &&
            uint.TryParse(entry.Groups["user"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out uint loggedUser) && loggedUser == user;
    }

    private static void EnsureAccount(ulong id)
    {
        if (ActiveAccount() != id) throw new InvalidOperationException("Start Steam and sign in to the same account, then refresh player settings.");
        if (Process.GetProcessesByName("nightreign").Length > 0) throw new InvalidOperationException("Close the game before changing a save.");
    }

    public static string SavePath(string game, ulong id)
    {
        if (!NightreignSave.ValidAccount(id)) throw new ArgumentException("Invalid Steam account.");
        string ini = File.ReadAllText(Path.Combine(game, "SeamlessCoop", "nrsc_settings.ini"));
        string extension = "co2";
        foreach (string line in ini.Split('\n'))
        {
            int equals = line.IndexOf('=');
            if (equals < 0 || !line[..equals].Trim().Equals("save_file_extension", StringComparison.OrdinalIgnoreCase)) continue;
            extension = line[(equals + 1)..].Split(';')[0].Trim(); break;
        }
        if (extension.Length is < 1 or > 120 || extension.Equals("sl2", StringComparison.OrdinalIgnoreCase) || extension.Any(c => !char.IsAsciiLetterOrDigit(c)))
            throw new InvalidDataException("Set Seamless Co-op's save_file_extension to co2.");
        return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Nightreign", id.ToString(CultureInfo.InvariantCulture), "NR0000." + extension);
    }

    public static NightreignSave Read(string game, ulong id)
    {
        var save = NightreignSave.Parse(File.ReadAllBytes(SavePath(game, id)));
        if (save.Owner != id) throw new InvalidDataException("This save belongs to another Steam account.");
        return save;
    }

    public static void Setup(string game, ulong id, bool replace)
    {
        lock (SaveLock)
        {
            using var installLock = ReleaseInstaller.AcquireInstallLock(game);
            EnsureAccount(id);
            SetupAt(SavePath(game, id), id, replace, ReadStarter, () => EnsureAccount(id));
        }
    }

    private static byte[] ReadStarter()
    {
        using var stream = typeof(PlayerSaves).Assembly.GetManifestResourceStream("Nightclash.Client.starter.sl2") ?? throw new InvalidOperationException("Starter save is unavailable.");
        using var buffer = new MemoryStream(); stream.CopyTo(buffer);
        return buffer.ToArray();
    }

    internal static void SetupAt(string path, ulong id, bool replace, Func<byte[]> readStarter, Action validate)
    {
        validate();
        byte[]? old = File.Exists(path) ? File.ReadAllBytes(path) : null;
        if (old is not null && !replace)
        {
            if (NightreignSave.Parse(old).Owner != id) throw new InvalidDataException("This save belongs to another Steam account.");
            return;
        }
        var starter = NightreignSave.Parse(readStarter()); starter.Rebind(id);
        if (old is not null)
        {
            try
            {
                var previous = NightreignSave.Parse(old);
                if (previous.Owner == id && previous.Characters().FirstOrDefault() is { } character) starter.Rename(0, character.Name);
            }
            catch (InvalidDataException) { }
        }
        CommitChecked(path, starter.Encode(), old, validate);
    }

    public static void Rename(string game, ulong id, int slot, string name)
    {
        lock (SaveLock)
        {
            using var installLock = ReleaseInstaller.AcquireInstallLock(game);
            EnsureAccount(id);
            RenameAt(SavePath(game, id), id, slot, name, () => EnsureAccount(id));
        }
    }

    internal static void RenameAt(string path, ulong id, int slot, string name, Action validate)
    {
        validate();
        byte[] old = File.ReadAllBytes(path);
        var save = NightreignSave.Parse(old);
        if (save.Owner != id) throw new InvalidDataException("This save belongs to another Steam account.");
        save.Rename(slot, name);
        CommitChecked(path, save.Encode(), old, validate);
    }

    public static void ImportSteam(string game, ulong id)
    {
        lock (SaveLock)
        {
            using var installLock = ReleaseInstaller.AcquireInstallLock(game);
            EnsureAccount(id);
            string target = SavePath(game, id);
            string source = Path.Combine(Path.GetDirectoryName(target)!, "NR0000.sl2");
            ImportAt(target, source, id, () => EnsureAccount(id));
        }
    }

    internal static void ImportAt(string target, string source, ulong id, Action validate)
    {
        validate();
        byte[] bytes = File.ReadAllBytes(source);
        if (NightreignSave.Parse(bytes).Owner != id) throw new InvalidDataException("The Steam save belongs to another account.");
        byte[]? old = File.Exists(target) ? File.ReadAllBytes(target) : null;
        CommitChecked(target, bytes, old, validate);
    }

    internal static void CommitChecked(string path, byte[] bytes, byte[]? previous, Action validate)
    {
        string parent = Path.GetDirectoryName(path)!;
        Directory.CreateDirectory(parent);
        string temp = Path.Combine(parent, ".nightclash-" + Guid.NewGuid().ToString("N") + ".tmp");
        try
        {
            using (var file = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None)) { file.Write(bytes); file.Flush(true); }
            validate();
            if (previous is null) File.Move(temp, path, false);
            else
            {
                if (!File.ReadAllBytes(path).AsSpan().SequenceEqual(previous)) throw new IOException("The save changed while editing. Try again.");
                string backup = path + ".nightclash-" + DateTime.UtcNow.ToString("yyyyMMddHHmmssfffffff", CultureInfo.InvariantCulture) + ".bak";
                using (var file = new FileStream(backup, FileMode.CreateNew, FileAccess.Write, FileShare.None)) { file.Write(previous); file.Flush(true); }
                File.Move(temp, path, true);
            }
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }
}
