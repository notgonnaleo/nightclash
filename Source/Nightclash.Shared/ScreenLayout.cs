namespace Nightclash.Shared;

/// <summary>
/// How a screen of the mod (Nightclash.GameApi.UI.Screen) looks: the game's side menu (title, rows and key guide on the left)
/// plus our own boxes, pictures and texts. The game data builds one layout file per entry of ScreenLayouts.All, so a change here needs
/// the game data built again. Positions are pixels of a 1920x1080 stage, whatever the player's resolution.
/// </summary>
/// <param name="FileName">The file in the game data's menu folder, without ".gfx". Lower case, and no name the game uses.</param>
public sealed record ScreenLayout(string FileName, BoxShape[] Boxes, PictureShape[] Pictures, TextShape[] Texts)
{
    /// <summary>
    /// The top left corner of a part. Throws when the layout has no part with that name.
    /// </summary>
    public (int X, int Y) PositionOf(string name) =>
        Boxes.Select(box => (box.Name, box.X, box.Y))
            .Concat(Pictures.Select(picture => (picture.Name, picture.X, picture.Y)))
            .Concat(Texts.Select(text => (text.Name, text.X, text.Y)))
            .Where(part => part.Name == name)
            .Select(part => (part.X, part.Y))
            .First();
}

/// <summary>
/// A filled rectangle, drawn behind every picture and text. Color is 0xAARRGGBB.
/// </summary>
public sealed record BoxShape(string Name, int X, int Y, int Width, int Height, uint Color);

/// <summary>
/// A place for one of the game's icons, stretched to this size. Which icon is up to the mod (Nightclash.GameApi.UI.Picture).
/// </summary>
public sealed record PictureShape(string Name, int X, int Y, int Width, int Height);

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
