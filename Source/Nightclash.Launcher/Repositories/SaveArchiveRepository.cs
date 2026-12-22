using System.ComponentModel;
using System.Diagnostics;
using System.Text;

namespace Nightclash.Launcher.Repositories;

/// <summary>
/// Reads a save the player downloaded, from the save file itself or from inside a .rar, .zip or .7z.
/// Nothing is unpacked to the disk.
/// </summary>
public static class SaveArchiveRepository
{
    /// <summary>
    /// The save in this file. A file that is not a save still comes back: SaveFileRepository says what is wrong with it.
    /// </summary>
    public static byte[] GetSave(string path)
    {
        string[] archiveExtensions = [".rar", ".zip", ".7z"];

        if (archiveExtensions.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase))
        {
            return GetSaveFromArchive(path);
        }
        return File.ReadAllBytes(path);
    }

    private static byte[] GetSaveFromArchive(string path)
    {
        string[] files = Encoding.UTF8.GetString(RunTar("-tf", path)).Split('\n', StringSplitOptions.TrimEntries);

        // A name that starts with "-" would be read as an option of tar.
        string? save = files.FirstOrDefault(file => IsSave(file) && !file.StartsWith('-'));
        if (save == null)
        {
            throw new InvalidDataException("There is no Nightreign save in this file.");
        }
        return RunTar("-xOf", path, save);
    }

    private static bool IsSave(string file)
    {
        return file.EndsWith(".sl2", StringComparison.OrdinalIgnoreCase) || file.EndsWith(".co2", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Runs the tar that comes with Windows, which also opens .rar and .7z, and returns what it writes.
    /// </summary>
    private static byte[] RunTar(params string[] arguments)
    {
        const string CannotOpen = "Could not open this file. Extract it yourself, then choose the NR0000.sl2 from inside it.";

        ProcessStartInfo start = new(Path.Combine(Environment.SystemDirectory, "tar.exe"), arguments)
        {
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        try
        {
            using Process tar = Process.Start(start)!;
            tar.ErrorDataReceived += (_, _) => { };
            tar.BeginErrorReadLine();
            using MemoryStream output = new();
            tar.StandardOutput.BaseStream.CopyTo(output);
            tar.WaitForExit();
            if (tar.ExitCode != 0)
            {
                throw new InvalidDataException(CannotOpen);
            }
            return output.ToArray();
        }
        catch (Win32Exception error)
        {
            throw new InvalidDataException(CannotOpen, error);
        }
    }
}
