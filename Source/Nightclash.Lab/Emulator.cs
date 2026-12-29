using System.Security.Cryptography;

namespace Nightclash.Lab;

/// <summary>
/// The Steam emulator: gbe_fork's "experimental" steamclient64.dll (open source, LGPL-3.0), kept in the repository at
/// Source/Nightclash.Lab/gbe_fork/ (its README says which release), plus the steam_settings\ text files this class writes for each instance. The game
/// loads that DLL instead of the real Steam's (SteamKey points Steam's registry key at it while the game starts), so each instance is
/// its own fake account; the instances find each other on this PC's network only (LAN mode), and lobbies, invites and peer-to-peer
/// messages all go through it. A file whose hash is not KnownGoodHash is refused.
/// </summary>
public static class Emulator
{
    /// <summary>gbe_fork release-2025_11_27, steamclient_experimental (the same file Nucleus Co-op's Nightreign handler ships).</summary>
    const string KnownGoodHash = "A3D78CDA6C25D831304AC05040DDBB46D60F6CEB939BC621685F4C4BC407524E";

    public static string RepoDll(string repoRoot) => Path.Combine(Discovery.ProjectDir(repoRoot), "gbe_fork", "steamclient64.dll");

    public static string Sha256(string path)
    {
        using FileStream stream = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(stream));
    }

    public static bool IsKnownGood(string path) => File.Exists(path) && Sha256(path) == KnownGoodHash;

    /// <summary>Throws when the repository's copy is missing or changed (a partial checkout, or Git LFS / line-ending damage).</summary>
    public static void Check(string repoRoot)
    {
        string dll = RepoDll(repoRoot);
        if (!IsKnownGood(dll))
            throw new InvalidOperationException($"{dll} is missing or is not the known gbe_fork build: get it back from git");
    }

    /// <summary>Writes instance n's emulator files into its game folder: the DLL and steam_settings\.</summary>
    public static void Stage(LabConfig config, string repoRoot, int n)
    {
        string game = config.InstanceGameDir(n);
        CopyIfChanged(RepoDll(repoRoot), Path.Combine(game, "steamclient64.dll"));
        string settings = Path.Combine(game, "steam_settings");
        Directory.CreateDirectory(settings);
        File.WriteAllText(Path.Combine(settings, "configs.user.ini"), UserIni(n));
        File.WriteAllText(Path.Combine(settings, "configs.main.ini"), MainIni(n));
        File.WriteAllText(Path.Combine(settings, "configs.app.ini"), AppIni);
        File.WriteAllText(Path.Combine(settings, "steam_interfaces.txt"), Interfaces);
        // Invites are sent and accepted with no window: an instance cannot click a Steam overlay.
        File.WriteAllText(Path.Combine(settings, "auto_accept_invite.txt"), "");
        File.WriteAllText(Path.Combine(settings, "auto_send_invite.txt"), "");
        File.WriteAllText(Path.Combine(settings, "steam_appid.txt"), Identities.AppId.ToString());
        File.WriteAllText(Path.Combine(game, "steam_appid.txt"), Identities.AppId.ToString());
    }

    static void CopyIfChanged(string from, string to)
    {
        if (File.Exists(to) && new FileInfo(to).Length == new FileInfo(from).Length && Sha256(to) == Sha256(from))
            return;
        File.Copy(from, to, overwrite: true);
    }

    static string UserIni(int n) =>
        $"[user::general]\naccount_name={Identities.AccountName(n)}\naccount_steamid={Identities.SteamId(n)}\nlanguage=english\nip_country=US\n";

    // LAN only (disable_lan_only=0): the emulator talks to this PC's network and nothing else. One listen port per instance.
    static string MainIni(int n) =>
        "[main::general]\nnew_app_ticket=1\ngc_token=1\n" +
        $"[main::connectivity]\ndisable_lan_only=0\nlisten_port={Identities.ListenPort(n)}\noffline=0\n";

    // The DLCs the game asks about (the same list as Nucleus' handler); unlock_all=0 reports only these.
    const string AppIni =
        "[app::general]\nis_beta_branch=0\nbranch_name=public\n" +
        "[app::dlcs]\nunlock_all=0\n" +
        "3637850=ELDEN RING NIGHTREIGN CE Content (Retail)\n" +
        "3531720=ELDEN RING NIGHTREIGN The Forsaken Hollows\n" +
        "3515610=ELDEN RING NIGHTREIGN - Deluxe Upgrade Pack\n" +
        "3515600=ELDEN RING NIGHTREIGN Digital Artbook & Mini Soundtrack\n" +
        "3319490=ELDEN RING NIGHTREIGN Bonus Gesture\n";

    // The Steam interface versions the game's steam_api64.dll asks for (gbe_fork's generate_interfaces output for this game).
    const string Interfaces =
        "STEAMAPPLIST_INTERFACE_VERSION001\nSTEAMAPPS_INTERFACE_VERSION008\nSteamClient017\nSteamClient020\nSteamController008\n" +
        "SteamFriends017\nSteamGameServerStats001\nSteamGameServer014\nSTEAMHTMLSURFACE_INTERFACE_VERSION_005\n" +
        "STEAMHTTP_INTERFACE_VERSION003\nSteamInput006\nSTEAMINVENTORY_INTERFACE_V003\nSteamMatchGameSearch001\n" +
        "SteamMatchMakingServers002\nSteamMatchMaking009\nSTEAMMUSIC_INTERFACE_VERSION001\nSTEAMMUSICREMOTE_INTERFACE_VERSION001\n" +
        "SteamNetworkingMessages002\nSteamNetworkingSockets012\nSteamNetworkingUtils004\nSteamNetworking006\n" +
        "STEAMPARENTALSETTINGS_INTERFACE_VERSION001\nSteamParties002\nSTEAMREMOTEPLAY_INTERFACE_VERSION001\n" +
        "STEAMREMOTESTORAGE_INTERFACE_VERSION016\nSTEAMSCREENSHOTS_INTERFACE_VERSION003\nSTEAMUGC_INTERFACE_VERSION016\n" +
        "STEAMUSERSTATS_INTERFACE_VERSION012\nSteamUser021\nSteamUtils010\nSTEAMVIDEO_INTERFACE_V002\n";
}
