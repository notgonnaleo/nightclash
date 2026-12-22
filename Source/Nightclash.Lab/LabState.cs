using System.Text.Json;

namespace Nightclash.Lab;

/// <summary>
/// What the lab changed on this PC and has not put back yet, in &lt;Root&gt;\state.json. Written before each change, so a crash or a
/// closed terminal is undone by the next command (Program calls RecoverRegistry first).
/// </summary>
public sealed class LabState
{
    /// <summary>Steam's ActiveProcess values from before the lab pointed them at an instance (null = nothing to restore).</summary>
    public SteamKey.Saved? SteamKeyBackup { get; set; }

    /// <summary>The window and quality settings are the lab's (Graphics.Restore puts the player's back).</summary>
    public bool GraphicsChanged { get; set; }

    static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    public static LabState Load(LabConfig config)
    {
        if (!File.Exists(config.StatePath))
            return new LabState();
        return JsonSerializer.Deserialize<LabState>(File.ReadAllText(config.StatePath)) ?? new LabState();
    }

    public void Save(LabConfig config)
    {
        Directory.CreateDirectory(config.Root);
        File.WriteAllText(config.StatePath, JsonSerializer.Serialize(this, JsonOptions));
    }
}
