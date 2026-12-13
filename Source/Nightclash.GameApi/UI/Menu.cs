using System.Collections;
using Nightclash.GameApi.Services;
using Nightclash.Shared;

namespace Nightclash.GameApi.UI;

/// <summary>
/// A list in one of the game's own windows: cursor, pad, mouse and sounds are the game's. One menu is open at a time,
/// choosing a row closes it, and the player stands still while it is open.
/// <code>
/// new Menu("Custom match")
/// {
///     new Button("Create room", CreateRoom),
///     new Button("Join room", JoinRoom),
/// }.Open();
/// </code>
/// </summary>
public class Menu(string title) : IEnumerable<Button>
{
    public const int MaxRows = MenuTextIds.MaxRows;

    readonly List<Button> rows = [];

    public string Title { get; } = title;

    /// <summary>
    /// Runs on the mod thread when the menu goes away without a choice: the player backed out, the game closed it
    /// (a loading screen), or it could not be opened. Not after Close().
    /// </summary>
    public Action? Cancelled { get; init; }

    /// <summary>
    /// Open, or waiting to be opened.
    /// </summary>
    public bool IsOpen => MenuService.IsOpen(this);

    public void Add(Button button)
    {
        if (rows.Count == MaxRows)
            throw new InvalidOperationException($"a menu has at most {MaxRows} rows");
        rows.Add(button);
    }

    /// <summary>
    /// Mod thread. Asks for the menu: it opens as soon as no other window of the game is open. Another menu of the mod is
    /// closed first. If the game stays busy for a few seconds it gives up and Cancelled runs.
    /// </summary>
    public void Open() => MenuService.Open(this, [.. rows]);

    /// <summary>
    /// Mod thread. Closes it, or stops waiting for it. Neither a row nor Cancelled runs. Nothing happens when it is not open.
    /// </summary>
    public void Close() => MenuService.Close(this);

    public IEnumerator<Button> GetEnumerator() => rows.GetEnumerator();
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}
