namespace Nightclash.GameApi.Models;

/// <summary>
/// What the dialogues' side menu shows at its top instead of the game's own texts. A struct: the side menu asks for it on the
/// game thread every time it writes its title, so nothing is allocated.
/// </summary>
public readonly struct SideMenuText
{
    /// <summary>
    /// The title, null = the game's own.
    /// </summary>
    public string? Title { get; init; }

    /// <summary>
    /// The line in our summary field under the title (UI/GameChanges/loadout-summary.json), null = left as it is.
    /// </summary>
    public string? Summary { get; init; }
}
