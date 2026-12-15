using System.Text;

namespace Nightclash.Lab;

/// <summary>
/// %APPDATA%\Nightreign\GraphicsConfig.xml is shared by every instance and by the real game. For a lab run it is saved once and set to
/// a 960x540 window with every quality LOW (what four games on 32 GB of RAM needed, 2026-11-24); Restore puts the saved copy back.
/// The game writes the file as UTF-16 LE with no byte-order mark: it is read and written as bytes.
/// </summary>
public static class Graphics
{
    static readonly string ConfigPath =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Nightreign", "GraphicsConfig.xml");
    static readonly string BackupPath = ConfigPath + ".before-lab";
    // The backup scripts\four-instances.ps1 made: taken over when present, it holds the settings from before the first lab run.
    static readonly string OldBackupPath = ConfigPath + ".before-4inst";

    static readonly string[] Qualities =
    [
        "TextureQuality", "Antialiasing", "SSAO", "DepthOfField", "MotionBlur", "ShadowQuality", "LightingQuality", "EffectsQuality",
        "ReflectionQuality", "WaterSurfaceQuality", "ShadeQuality", "VolumetricEffectQuality", "GIDataQuality", "GrassQuality",
    ];

    public static void Prepare()
    {
        if (!File.Exists(ConfigPath))
        {
            Console.WriteLine($"No {ConfigPath} yet (the game writes it on its first start): window settings left alone.");
            return;
        }
        if (!File.Exists(BackupPath))
        {
            if (File.Exists(OldBackupPath))
                File.Move(OldBackupPath, BackupPath);
            else
                File.Copy(ConfigPath, BackupPath);
        }
        string xml = Encoding.Unicode.GetString(File.ReadAllBytes(BackupPath));
        xml = Set(xml, "ScreenMode", "WINDOW");
        xml = Set(xml, "Resolution-WindowScreenWidth", "960");
        xml = Set(xml, "Resolution-WindowScreenHeight", "540");
        foreach (string quality in Qualities)
            xml = Set(xml, quality, "LOW");
        if (!xml.Contains("<ScreenMode>WINDOW<") || !xml.Contains("<TextureQuality>LOW<"))
            throw new InvalidOperationException("GraphicsConfig.xml did not take the lab settings (did its format change?)");
        byte[] bytes = Encoding.Unicode.GetBytes(xml);
        if (File.Exists(ConfigPath) && File.ReadAllBytes(ConfigPath).AsSpan().SequenceEqual(bytes))
            return;
        File.WriteAllBytes(ConfigPath, bytes);
        Console.WriteLine("Graphics: 960x540 window, every quality LOW (nclab stop all / restore puts yours back).");
    }

    public static void Restore()
    {
        if (!File.Exists(BackupPath))
            return;
        File.Copy(BackupPath, ConfigPath, overwrite: true);
        File.Delete(BackupPath);
        Console.WriteLine("Graphics settings put back.");
    }

    static string Set(string xml, string element, string value) =>
        System.Text.RegularExpressions.Regex.Replace(xml, $"<{element}>[^<]*<", $"<{element}>{value}<");
}
