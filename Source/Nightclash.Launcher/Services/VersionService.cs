using Nightclash.Launcher.Models;
using Nightclash.Shared.Models;

namespace Nightclash.Launcher.Services;

/// <summary>
/// The versions of the mod this player can play.
/// </summary>
public static class VersionService
{
    /// <summary>
    /// The newest stable version. Empty when it cannot be reached.
    /// </summary>
    public static async Task<List<ModVersion>> GetVersions()
    {
        ModRelease? stable = await ReleaseService.GetLatestRelease();
        if (stable == null)
        {
            return [];
        }
        return [new ModVersion { Channel = stable.Channel, Number = stable.Version }];
    }
}
