using Nightclash.Launcher.Models;
using Nightclash.Shared.Models;

namespace Nightclash.Launcher.Services;

/// <summary>
/// The versions of the mod this player can play.
/// </summary>
public static class VersionService
{
    /// <summary>
    /// The stable version first, then the beta when the player's profile allows it.
    /// </summary>
    public static List<ModVersion> GetVersions()
    {
        // MOCK: made-up versions and access, until the player's profile in the database says who has the beta.
        const bool HasBetaAccess = true;

        List<ModVersion> versions = [new ModVersion { Channel = ReleaseChannel.Stable, Number = "0.4.0" }];
        if (HasBetaAccess)
        {
            versions.Add(new ModVersion { Channel = ReleaseChannel.Beta, Number = "0.5.0-beta.1" });
        }
        return versions;
    }
}
