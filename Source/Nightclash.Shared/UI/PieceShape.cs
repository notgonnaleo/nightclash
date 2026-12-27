using Nightclash.Shared.UI.Models;

namespace Nightclash.Shared.UI;

/// <summary>
/// Where a piece is once it is turned or larger than its own size.
/// </summary>
public static class PieceShape
{
    /// <summary>
    /// The point a piece grows from and turns around, from its place: its middle, or for a text the middle of its first line.
    /// </summary>
    public static (double X, double Y) GetMiddle(Piece piece)
    {
        const double MiddleOfLetters = 0.55; // of the game's font, from the top of the field, in text sizes

        if (piece is TextPiece text)
        {
            return (text.Width / 2.0, Math.Round(text.Size * MiddleOfLetters));
        }
        if (piece is GroupPiece { Pieces.Length: > 0 } group)
        {
            int left = group.Pieces.Min(inside => inside.X + GetArea(inside).Left);
            int top = group.Pieces.Min(inside => inside.Y + GetArea(inside).Top);
            int right = group.Pieces.Max(inside => inside.X + GetArea(inside).Right);
            int bottom = group.Pieces.Max(inside => inside.Y + GetArea(inside).Bottom);
            return ((left + right) / 2.0, (top + bottom) / 2.0);
        }
        return (piece.Width / 2.0, piece.Height / 2.0);
    }

    /// <summary>
    /// Where its top left corner goes, from its place, when it is `scale` times as large and turned `rotation` degrees to the right.
    /// </summary>
    public static (double X, double Y) GetCorner(Piece piece, double scale, double rotation)
    {
        (double x, double y) = GetMiddle(piece);
        (double sin, double cos) = Math.SinCos(double.DegreesToRadians(rotation));
        return (x - scale * (cos * x - sin * y), y - scale * (sin * x + cos * y));
    }

    /// <summary>
    /// The sides of a piece from its place, with all that is in a group and its copies.
    /// </summary>
    private static (int Left, int Top, int Right, int Bottom) GetArea(Piece piece)
    {
        if (piece is not GroupPiece group)
        {
            return (0, 0, piece.Width, piece.Height);
        }
        if (group.Pieces.Length == 0)
        {
            return (0, 0, 0, 0);
        }
        int right = ((group.Repeat?.Count ?? 1) - 1) * (group.Repeat?.X ?? 0);
        int down = ((group.Repeat?.Count ?? 1) - 1) * (group.Repeat?.Y ?? 0);
        return (
            group.Pieces.Min(inside => inside.X + GetArea(inside).Left) + Math.Min(0, right),
            group.Pieces.Min(inside => inside.Y + GetArea(inside).Top) + Math.Min(0, down),
            group.Pieces.Max(inside => inside.X + GetArea(inside).Right) + Math.Max(0, right),
            group.Pieces.Max(inside => inside.Y + GetArea(inside).Bottom) + Math.Max(0, down));
    }
}
