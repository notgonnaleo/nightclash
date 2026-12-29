using Nightclash.Gfx.Models;
using Nightclash.Gfx.Writing;
using Nightclash.Shared.UI.Models;

namespace Nightclash.Gfx.Checks;

/// <summary>
/// What stops the build: mistakes in a UI file that would only be seen in the game.
/// </summary>
public static class ScreenChecks
{
    /// <summary>
    /// Throws at the first mistake, with the piece's name.
    /// </summary>
    public static void CheckPieces(IReadOnlyList<Piece> pieces, IReadOnlyDictionary<string, TextureSize> textures)
    {
        var names = new HashSet<string>();
        foreach (Piece piece in pieces)
        {
            string shown = piece.Name ?? $"a {piece.GetType().Name} at {piece.X}, {piece.Y}";
            CheckName(piece, shown);
            if (piece.Name != null && !names.Add(piece.Name))
            {
                throw new InvalidDataException($"two pieces are called \"{piece.Name}\"");
            }
            if (piece is TexturePiece texture && !textures.ContainsKey(texture.Texture))
            {
                throw new InvalidDataException($"\"{shown}\": the game has no common menu texture \"{texture.Texture}\"");
            }
            if (piece is not GroupPiece && (piece.Width <= 0 || piece.Height <= 0))
            {
                throw new InvalidDataException($"\"{shown}\" has no size");
            }
            if (piece is TextPiece text)
            {
                CheckText(text, shown);
            }
            if (piece.Animate != null)
            {
                CheckAnimation(piece.Animate, shown);
            }
            if (piece is GroupPiece group)
            {
                CheckGroup(group, shown);
                CheckPieces(group.Pieces, textures);
            }
        }
    }

    /// <summary>
    /// The game finds a piece by a path that is also a format string, and the mod by a C# constant.
    /// </summary>
    private static void CheckName(Piece piece, string shown)
    {
        if (piece.Name != null && (piece.Name == "" || !char.IsAsciiLetterUpper(piece.Name[0]) || !piece.Name.All(letter => char.IsAsciiLetterOrDigit(letter) || letter == '_')))
        {
            throw new InvalidDataException($"\"{shown}\" is not a name: a capital letter, then letters, digits and \"_\" only");
        }
        if (piece.Name == null && piece is GroupPiece)
        {
            throw new InvalidDataException("a group has no name");
        }
    }

    private static void CheckText(TextPiece text, string shown)
    {
        const double LineHeight = 1.14; // of the game's letters, in text sizes
        const int Border = 4; // the empty pixels the game leaves above and below, together

        double lowest = text.Size * LineHeight + Border;
        if (text.Size <= 0 || text.Height < lowest)
        {
            throw new InvalidDataException($"\"{shown}\": the letters of size {text.Size} are cut, the height must be {Math.Ceiling(lowest)} or more");
        }
    }

    private static void CheckGroup(GroupPiece group, string shown)
    {
        if (group.Repeat != null && (group.Repeat.Count < 1 || group.Animate != null || group.Rotation != 0))
        {
            throw new InvalidDataException($"\"{shown}\": a repeated group has one copy or more, no animation and no rotation");
        }
        if (group.Repeat != null && group.Pieces.Any(piece => piece is GroupPiece { Repeat: not null }))
        {
            throw new InvalidDataException($"\"{shown}\": a repeated group cannot have another one in it");
        }
        foreach (CopyException exception in group.Exceptions)
        {
            if (exception.Copy < 0 || exception.Copy >= (group.Repeat?.Count ?? 1) || !group.Pieces.Any(piece => piece is TextPiece { Animate: null } && piece.Name == exception.Piece))
            {
                throw new InvalidDataException($"\"{shown}\": copy {exception.Copy} has no text \"{exception.Piece}\"");
            }
        }
    }

    private static void CheckAnimation(PieceAnimation animation, string shown)
    {
        AnimationMark[][] values = [animation.X, animation.Y, animation.Scale, animation.Rotation, animation.Opacity];
        int[][] frames = [.. values.Select(marks => marks.Select(mark => mark.Frame).ToArray()), [.. animation.Color.Select(mark => mark.Frame)]];
        if (frames.All(marks => marks.Length == 0))
        {
            throw new InvalidDataException($"\"{shown}\" has an animation without marks");
        }
        if (animation.FrameCount < 1)
        {
            throw new InvalidDataException($"\"{shown}\" has an animation that ends before its first frame");
        }
        foreach (ColorMark mark in animation.Color)
        {
            GameTags.GetColor(mark.Value); // throws when it is not one
        }
        foreach (int[] marks in frames)
        {
            for (int index = 1; index < marks.Length; index++)
            {
                if (marks[index] <= marks[index - 1])
                {
                    throw new InvalidDataException($"\"{shown}\": the mark at frame {marks[index]} is not after the one before it");
                }
            }
        }
    }
}
