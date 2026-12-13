namespace Nightclash.Shared;

/// <summary>
/// How a screen of the mod (Nightclash.GameApi.UI.Screen) looks: the game's side menu (title, rows and key guide on the left)
/// plus our own boxes and texts. The game data builds one layout file per entry of ScreenLayouts.All, so a change here needs
/// the game data built again. Positions are pixels of a 1920x1080 stage, whatever the player's resolution.
/// </summary>
/// <param name="FileName">The file in the game data's menu folder, without ".gfx". Lower case, and no name the game uses.</param>
public sealed record ScreenLayout(string FileName, BoxShape[] Boxes, TextShape[] Texts);

/// <summary>
/// A filled rectangle, drawn behind every text. Color is 0xAARRGGBB.
/// </summary>
public sealed record BoxShape(string Name, int X, int Y, int Width, int Height, uint Color);

/// <summary>
/// A text in the game's font. It wraps at Width; what does not fit in Height is cut. Color is 0xAARRGGBB.
/// </summary>
public sealed record TextShape(string Name, int X, int Y, int Width, int Height, int Size, uint Color = 0xFFC4C9CE, TextAlign Align = TextAlign.Left);

public enum TextAlign : byte
{
    Left = 0,
    Right = 1,
    Center = 2,
}
