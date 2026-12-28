namespace Nightclash.Gfx.Models;

/// <summary>
/// What a piece of a game screen is.
/// </summary>
public enum GamePartType
{
    /// <summary>
    /// Pieces of its own.
    /// </summary>
    Clip,

    /// <summary>
    /// A text.
    /// </summary>
    Text,

    /// <summary>
    /// A texture.
    /// </summary>
    Texture,

    /// <summary>
    /// Plain colors with an outline of any form.
    /// </summary>
    Shape,

    /// <summary>
    /// Something the editor cannot draw.
    /// </summary>
    Other,
}
