using System.Reflection;
using Nightclash.Shared.UI;
using Nightclash.Shared.UI.Models;

namespace Nightclash.GameApi.Repositories;

/// <summary>
/// What is on our own screens: the JSON files of Nightclash.Shared/UI/Screens, which are inside the mod.
/// </summary>
public static class ScreenFileRepository
{
    /// <summary>
    /// The screen of UI/Screens/[name].json. Throws when there is none.
    /// </summary>
    public static ScreenFile GetScreenFile(string name)
    {
        using Stream json = Assembly.GetExecutingAssembly().GetManifestResourceStream($"Screens/{name}.json")
            ?? throw new ArgumentException($"there is no screen \"{name}\"");
        return (ScreenFile)UiJson.GetFile(json);
    }
}
