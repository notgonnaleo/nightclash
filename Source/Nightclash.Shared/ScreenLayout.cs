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
    /// The game's own menu textures, in front of the boxes and behind the pictures and texts, the last one in front.
    /// </summary>
    public TextureShape[] Textures { get; init; } = [];

    /// <summary>
    /// The texts with an animation, in front of everything else.
    /// </summary>
    public AnimatedText[] Animations { get; init; } = [];

    /// <summary>
    /// Where the rows go, with their text in the middle. Then the side menu's title and background are not shown, and its rows and key
    /// guide are in front of our parts. Null = the side menu as the game has it.
    /// </summary>
    public RowsPlace? Rows { get; init; }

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
/// The side menu's background scaled to fit behind the pictures and text.
/// </summary>
public sealed record BoxShape(string Name, int X, int Y, int Width, int Height);

/// <summary>
/// One of the game's menu textures, stretched to this size. Opacity goes from 0 to 1, on top of the texture's own.
/// </summary>
public sealed record TextureShape(string Name, int X, int Y, int Width, int Height, MenuTexture Texture, double Opacity = 1);

/// <summary>
/// A menu texture of the game, with the size the game's own layouts give it. Only the ones of the common menu textures (01_common) are
/// always in memory.
/// </summary>
public sealed record MenuTexture(string Name, int Width, int Height);

/// <summary>
/// The top left corner of the first row; the others go under it, 54 pixels apart. A row is RowWidth x RowHeight.
/// </summary>
public sealed record RowsPlace(int X, int Y)
{
    public const int RowWidth = 490;
    public const int RowHeight = 52;
}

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
