using System.Reflection;
using Nightclash.Shared.UI;
using Nightclash.Shared.UI.Models;

namespace Nightclash.GameApi.Repositories;

/// <summary>
/// What is on our own screens: the JSON files of Nightclash.Shared/UI/Screens, which are inside the mod.
/// </summary>
public static class ScreenFileRepository
{
    private const string Folder = "Screens/";
    private const string Extension = ".json";

    /// <summary>
    /// The names of all our screens.
    /// </summary>
    public static string[] GetScreenNames()
    {
        return [.. Assembly.GetExecutingAssembly().GetManifestResourceNames()
            .Where(name => name.StartsWith(Folder, StringComparison.Ordinal))
            .Select(name => name[Folder.Length..^Extension.Length])
            .Order(StringComparer.Ordinal)];
    }

    /// <summary>
    /// The screen of UI/Screens/[name].json. Throws when there is none.
    /// </summary>
    public static ScreenFile GetScreenFile(string name)
    {
        using Stream json = Assembly.GetExecutingAssembly().GetManifestResourceStream(Folder + name + Extension)
            ?? throw new ArgumentException($"there is no screen \"{name}\"");
        return (ScreenFile)UiJson.GetFile(json);
    }
}
