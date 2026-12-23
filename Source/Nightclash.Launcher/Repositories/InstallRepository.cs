using System.IO.Compression;

namespace Nightclash.Launcher.Repositories;

/// <summary>
/// Puts Seamless Co-op and Nightclash into the game's folder, from their zips, and takes Nightclash out. A failure throws and says why.
/// </summary>
public static class InstallRepository
{
    /// <summary>
    /// Replaces Nightclash with the zip's. The zip is unpacked and checked next to the mod first, so a bad zip changes nothing.
    /// The player's own files in the mod's folder (logs, settings) are kept.
    /// </summary>
    public static void InstallMod(string gameDirectory, string zipPath)
    {
        string unpacked = UnpackZip(gameDirectory, zipPath);
        try
        {
            List<string> missingFiles = GameFilesRepository.GetMissingModFiles(unpacked);
            if (missingFiles.Count > 0)
            {
                throw new InvalidDataException($"This release is not complete ({missingFiles[0]} is missing). Nothing was changed.");
            }

            // The folder keeps the name it has in the zip.
            string newModDirectory = GameFilesRepository.GetModDirectory(unpacked);
            string modDirectory = Path.Combine(gameDirectory, Path.GetFileName(newModDirectory));
            string previousModDirectory = GameFilesRepository.GetModDirectory(gameDirectory);
            ReplaceMod(newModDirectory, modDirectory);

            // Back from a beta to v0.4.x: the launcher plays the newer folder, so it cannot stay.
            if (GameFilesRepository.IsOldModDirectory(modDirectory) && !GameFilesRepository.IsOldModDirectory(previousModDirectory))
            {
                DeleteDirectory(previousModDirectory);
            }
        }
        finally
        {
            DeleteDirectory(unpacked);
        }
    }

    private static void ReplaceMod(string newModDirectory, string modDirectory)
    {
        string oldModDirectory = GetOldModDirectory(modDirectory);
        RestoreInterruptedInstall(modDirectory, oldModDirectory);
        if (!Directory.Exists(modDirectory))
        {
            Directory.Move(newModDirectory, modDirectory);
            return;
        }

        CopyPlayerFiles(modDirectory, newModDirectory);
        MoveModAway(modDirectory, oldModDirectory);

        try
        {
            Directory.Move(newModDirectory, modDirectory);
        }
        catch
        {
            Directory.Move(oldModDirectory, modDirectory);
            throw;
        }
        DeleteDirectory(oldModDirectory);
    }

    /// <summary>
    /// Deletes Nightclash's folder, with its logs. Everything else in the game's folder stays, Seamless Co-op too.
    /// </summary>
    public static void RemoveMod(string gameDirectory)
    {
        string modDirectory = GameFilesRepository.GetModDirectory(gameDirectory);
        string oldModDirectory = GetOldModDirectory(modDirectory);
        DeleteDirectory(oldModDirectory);
        if (Directory.Exists(modDirectory))
        {
            // Moved first: a file in use stops it here, with the mod still complete.
            MoveModAway(modDirectory, oldModDirectory);
            DeleteDirectory(oldModDirectory);
        }
    }

    /// <summary>
    /// Copies Seamless Co-op from its zip into the game's folder. The player's nrsc_settings.ini is kept.
    /// </summary>
    public static void InstallSeamlessCoop(string gameDirectory, string zipPath)
    {
        string unpacked = UnpackZip(gameDirectory, zipPath);
        try
        {
            string? dll = Directory.EnumerateFiles(unpacked, "nrsc.dll", SearchOption.AllDirectories)
                .FirstOrDefault(file => IsSeamlessCoopDll(Path.GetRelativePath(unpacked, file)));
            if (dll == null)
            {
                throw new InvalidDataException("This zip is not Seamless Co-op for ELDEN RING NIGHTREIGN.");
            }

            // The zip can hold everything inside one more folder: what matters is the folder that holds SeamlessCoop.
            string source = Path.GetDirectoryName(Path.GetDirectoryName(dll))!;
            string settings = Path.Combine("SeamlessCoop", "nrsc_settings.ini");

            // nrsc.dll goes last: it is what marks Seamless Co-op as installed.
            foreach (string file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories).OrderBy(file => file == dll))
            {
                string relativePath = Path.GetRelativePath(source, file);
                string target = Path.Combine(gameDirectory, relativePath);
                if (relativePath.Equals(settings, StringComparison.OrdinalIgnoreCase) && File.Exists(target))
                {
                    continue;
                }
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                File.Copy(file, target, overwrite: true);
            }
        }
        finally
        {
            DeleteDirectory(unpacked);
        }
    }

    /// <summary>
    /// The newest Seamless Co-op zip in the player's Downloads, whatever its name. Null when there is none.
    /// </summary>
    public static string? GetSeamlessCoopZip()
    {
        const int NewestZips = 40;

        string downloads = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
        if (!Directory.Exists(downloads))
        {
            return null;
        }
        return new DirectoryInfo(downloads).EnumerateFiles("*.zip")
            .OrderByDescending(file => file.LastWriteTimeUtc)
            .Take(NewestZips)
            .FirstOrDefault(file => IsSeamlessCoopZip(file.FullName))?.FullName;
    }

    /// <summary>
    /// Where the mod's folder waits while it is replaced or deleted, next to it.
    /// </summary>
    private static string GetOldModDirectory(string modDirectory)
    {
        return Path.Combine(Path.GetDirectoryName(modDirectory)!, $".{Path.GetFileName(modDirectory)}-old");
    }

    private static void MoveModAway(string modDirectory, string oldModDirectory)
    {
        try
        {
            Directory.Move(modDirectory, oldModDirectory);
        }
        catch (IOException error)
        {
            throw new IOException("A Nightclash file is in use. Close the game and anything open on its folder, then try again.", error);
        }
    }

    private static bool IsSeamlessCoopZip(string zipPath)
    {
        try
        {
            using ZipArchive zip = ZipFile.OpenRead(zipPath);
            return zip.Entries.Any(entry => IsSeamlessCoopDll(entry.FullName));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            return false; // still downloading, or not a real zip
        }
    }

    private static bool IsSeamlessCoopDll(string path)
    {
        return ("/" + path.Replace('\\', '/')).EndsWith("/SeamlessCoop/nrsc.dll", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Unpacks into a folder inside the game's, so that putting the files in place is a rename on the same drive.
    /// </summary>
    private static string UnpackZip(string gameDirectory, string zipPath)
    {
        string unpacked = Path.Combine(gameDirectory, ".nightclash-install");
        DeleteDirectory(unpacked);
        try
        {
            // Refuses by itself a zip whose files would land outside the folder.
            ZipFile.ExtractToDirectory(zipPath, unpacked);
        }
        catch (InvalidDataException)
        {
            DeleteDirectory(unpacked);
            throw new InvalidDataException("The zip is damaged or did not finish downloading. Download it again.");
        }
        catch
        {
            DeleteDirectory(unpacked);
            throw;
        }
        return unpacked;
    }

    /// <summary>
    /// The launcher closed in the middle of the last install: puts the old mod back when the new one never arrived.
    /// </summary>
    private static void RestoreInterruptedInstall(string modDirectory, string oldModDirectory)
    {
        if (Directory.Exists(oldModDirectory) && !Directory.Exists(modDirectory))
        {
            Directory.Move(oldModDirectory, modDirectory);
        }
        DeleteDirectory(oldModDirectory);
    }

    /// <summary>
    /// Copies what the release does not bring, except from the folders it replaces as a whole.
    /// </summary>
    private static void CopyPlayerFiles(string modDirectory, string newModDirectory)
    {
        string[] replacedDirectories = ["gamedata", "me3"];

        foreach (string file in Directory.EnumerateFiles(modDirectory, "*", SearchOption.AllDirectories))
        {
            string relativePath = Path.GetRelativePath(modDirectory, file);
            string target = Path.Combine(newModDirectory, relativePath);
            string firstDirectory = relativePath.Split(Path.DirectorySeparatorChar)[0];
            if (replacedDirectories.Contains(firstDirectory, StringComparer.OrdinalIgnoreCase) || File.Exists(target))
            {
                continue;
            }
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(file, target);
        }
    }

    private static void DeleteDirectory(string directory)
    {
        if (Directory.Exists(directory))
        {
            Directory.Delete(directory, recursive: true);
        }
    }
}
