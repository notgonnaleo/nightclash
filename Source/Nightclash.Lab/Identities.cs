namespace Nightclash.Lab;

/// <summary>
/// The emulated Steam accounts, one per instance. The first four are the ids every lab run so far used (their characters already exist
/// in %APPDATA%\Nightreign on Leonardo's PC); five and six are for a Trio match (3 vs 3). A character belongs to one Steam id and
/// cannot be copied to another, so each new id needs the game's new-game start played once (doctor says which).
/// These ids exist only inside the emulator on this PC: they never reach Steam.
/// </summary>
public static class Identities
{
    public const int Max = 6;
    public const int AppId = 2622380;

    static readonly ulong[] SteamIds =
    [
        76561199023125438,
        76561199023125439,
        76561199023125440,
        76561199023125441,
        76561199023125442,
        76561199023125443,
    ];

    public static ulong SteamId(int n) =>
        n is >= 1 and <= Max ? SteamIds[n - 1] : throw new ArgumentOutOfRangeException(nameof(n), $"instances are 1 to {Max}");

    public static string AccountName(int n) => $"lab{n}";

    /// <summary>The emulator's own LAN port, one per instance.</summary>
    public static int ListenPort(int n) => 47583 + n;

    /// <summary>The folder the game keeps this id's saves in.</summary>
    public static string SaveDir(int n) =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Nightreign", SteamId(n).ToString());

    /// <summary>Seamless Co-op's save (its own extension, .co2), made by the new-game start.</summary>
    public static bool HasCharacter(int n) => File.Exists(Path.Combine(SaveDir(n), "NR0000.co2"));
}
