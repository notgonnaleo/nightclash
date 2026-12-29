namespace Nightclash.GameApi.UI;

/// <summary>
/// A row of a Menu. `Pressed` runs on the mod thread; unless the button StaysOpen the menu is closed by then, so it may open
/// another menu or the same one again.
/// </summary>
public sealed class Button(string text, Action? pressed = null)
{
    volatile string text = text;

    /// <summary>
    /// It can change at any time, also while the menu is open: the row shows it on the next frame. Any thread.
    /// </summary>
    public string Text
    {
        get => text;
        set => text = value ?? "";
    }

    /// <summary>
    /// Pressing it runs `Pressed` and leaves the menu open.
    /// </summary>
    public bool StaysOpen { get; init; }

    internal Action? Pressed { get; } = pressed;
}
