using System.Text.Json;
using Nightclash.Launcher.Models;

namespace Nightclash.Launcher.Repositories;

/// <summary>
/// The launcher's settings on disk: %LOCALAPPDATA%\Nightclash\launcher.json.
/// </summary>
public static class LauncherSettingsRepository
{
    private static readonly string SettingsPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Nightclash", "launcher.json");

    /// <summary>
    /// The saved settings, or fresh ones when there is no file or it cannot be read.
    /// </summary>
    public static LauncherSettings GetSettings()
    {
        try
        {
            if (File.Exists(SettingsPath))
            {
                return JsonSerializer.Deserialize<LauncherSettings>(File.ReadAllText(SettingsPath)) ?? new LauncherSettings();
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
        {
            // A damaged file is the same as no file: the next save replaces it.
        }
        return new LauncherSettings();
    }

    /// <summary>
    /// Saves the settings.
    /// </summary>
    public static void UpdateSettings(LauncherSettings settings)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(SettingsPath)!);
        File.WriteAllText(SettingsPath, JsonSerializer.Serialize(settings));
    }
}
