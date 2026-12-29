using System.Text.Json;

namespace Nightclash.Lab;

/// <summary>
/// This PC's lab settings, in Source/Nightclash.Lab/lab.local.json (gitignored: every developer has their own paths).
/// `nclab setup` writes it; every other command reads it.
/// </summary>
public sealed class LabConfig
{
    /// <summary>The game's folder (the one that holds nightreign.exe and SeamlessCoop\).</summary>
    public string GameDir { get; set; } = "";

    /// <summary>me3.exe.</summary>
    public string Me3Exe { get; set; } = "";

    /// <summary>Where the instance folders live. Must be on the game's drive: the instance files are hard links to the game's.</summary>
    public string Root { get; set; } = "";

    public const string FileName = "lab.local.json";

    static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    public static string PathIn(string repoRoot) => Path.Combine(Discovery.ProjectDir(repoRoot), FileName);

    public static LabConfig? Load(string repoRoot)
    {
        string path = PathIn(repoRoot);
        if (!File.Exists(path))
            return null;
        return JsonSerializer.Deserialize<LabConfig>(File.ReadAllText(path));
    }

    public void Save(string repoRoot) => File.WriteAllText(PathIn(repoRoot), JsonSerializer.Serialize(this, JsonOptions));

    public string InstanceDir(int n) => Path.Combine(Root, $"i{n}");

    public string InstanceGameDir(int n) => Path.Combine(InstanceDir(n), "game");

    public string InstanceExe(int n) => Path.Combine(InstanceGameDir(n), "nightreign.exe");

    public string InstanceProfile(int n) => Path.Combine(InstanceDir(n), "nightclash.me3.toml");

    public string StatePath => Path.Combine(Root, "state.json");
}
