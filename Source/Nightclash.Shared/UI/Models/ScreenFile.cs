namespace Nightclash.Shared.UI.Models;

/// <summary>
/// A screen of ours (Nightclash.GameApi.UI.Screen): the game's side menu (title, rows and key guide on the left) plus our own pieces.
/// Its File is lower case and no name the game uses.
/// </summary>
public sealed class ScreenFile : UiFile
{
    /// <summary>
    /// Where the rows go, with their text in the middle. Then the side menu's title and background are not shown, and its rows and key guide
    /// are in front of our pieces. Null = the side menu as the game has it.
    /// </summary>
    public RowsPlace? Rows { get; init; }

    /// <summary>
    /// What is on the screen, the last one in front.
    /// </summary>
    public required Piece[] Pieces { get; init; }
}
