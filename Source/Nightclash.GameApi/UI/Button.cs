namespace Nightclash.GameApi.UI;

/// <summary>
/// A row of a Menu. `Pressed` runs on the mod thread after the menu closed, so it may open another menu or the same one again.
/// </summary>
public sealed record Button(string Text, Action? Pressed = null);
