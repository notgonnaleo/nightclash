namespace Nightclash.GameApi.Models;

/// <summary>
/// The expedition menu the game is asking about (the Commence button was pressed, or asks for its text). Read and change it
/// through ExpeditionMenuRepository. A struct: the game asks on the game thread while the menu is open, so nothing is allocated.
/// </summary>
public readonly record struct ExpeditionMenu
{
    /// <summary>
    /// Where the menu is in the game's memory.
    /// </summary>
    internal nint Address { get; init; }
}
