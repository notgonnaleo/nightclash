using Nightclash.Gfx.Models;
using SoulsFormats;

namespace Nightclash.Gfx.Reading;

/// <summary>
/// The pieces of a clip of the game. A clip is a list of frames, and each frame only says what is different from the one before.
/// </summary>
internal static class ClipReader
{
    /// <summary>
    /// Every piece the clip ever shows, the last one in front.
    /// </summary>
    public static List<ClipPart> GetParts(IReadOnlyList<GFX.Tag> tags)
    {
        int restFrame = GetRestFrame(tags);
        var parts = new List<ClipPart>();
        var onScreen = new Dictionary<ushort, (ClipPart Part, GFX.Matrix? Matrix, GFX.ColorTransform? Color)>();
        int frame = 0;
        foreach (GFX.Tag tag in tags)
        {
            if (tag is GFX.PlaceObject placement)
            {
                Place(placement);
            }
            else if (tag is GFX.RemoveObject2 removal)
            {
                onScreen.Remove(removal.Depth);
            }
            else if (tag.Code == GFX.TagCode.ShowFrame)
            {
                if (frame == restFrame)
                {
                    foreach ((ClipPart part, GFX.Matrix? matrix, GFX.ColorTransform? color) in onScreen.Values)
                    {
                        part.IsShown = true;
                        part.Matrix = matrix;
                        part.Color = color;
                    }
                }
                frame++;
            }
        }
        return [.. parts.OrderBy(part => part.Depth)];

        void Place(GFX.PlaceObject placement)
        {
            bool isThere = onScreen.TryGetValue(placement.Depth, out var before);
            if (!placement.Move)
            {
                before = default; // a new piece takes nothing from the one that was there
            }
            else if (!isThere)
            {
                return;
            }

            ushort? character = placement.CharacterId ?? before.Part?.Character;
            if (character == null)
            {
                return;
            }
            string? name = placement.Name ?? before.Part?.Name;
            GFX.Matrix? matrix = placement.Matrix ?? before.Matrix;
            GFX.ColorTransform? color = placement.ColorTransform ?? before.Color;
            ClipPart? part = parts.Find(other => other.Depth == placement.Depth && other.Character == character && other.Name == name);
            if (part == null)
            {
                part = new ClipPart
                {
                    Name = name,
                    Depth = placement.Depth,
                    Character = character.Value,
                    ClipDepth = placement.ClipDepth ?? before.Part?.ClipDepth,
                    Matrix = matrix,
                    Color = color,
                };
                parts.Add(part);
            }
            part.Placements.Add(placement);
            onScreen[placement.Depth] = (part, matrix, color);
        }
    }

    /// <summary>
    /// A piece by how our files write it: its name, or its depth in brackets. Null when there is none.
    /// </summary>
    public static ClipPart? GetPart(IReadOnlyList<ClipPart> parts, string piece)
    {
        if (piece.StartsWith('[') && piece.EndsWith(']') && ushort.TryParse(piece[1..^1], out ushort depth))
        {
            return parts.FirstOrDefault(part => part.Depth == depth);
        }
        return parts.FirstOrDefault(part => part.Name == piece);
    }

    /// <summary>
    /// How our files write a piece. Null when it cannot be told from another one.
    /// </summary>
    public static string? GetPiece(IReadOnlyList<ClipPart> parts, ClipPart part)
    {
        if (part.Name != null && GetPart(parts, part.Name) == part)
        {
            return part.Name;
        }
        string depth = $"[{part.Depth}]";
        return GetPart(parts, depth) == part ? depth : null;
    }

    /// <summary>
    /// The frame the clip stays in when nothing happens. The game fades most of them in first, so the first frame is empty.
    /// </summary>
    private static int GetRestFrame(IReadOnlyList<GFX.Tag> tags)
    {
        var labels = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        int frame = 0;
        foreach (GFX.Tag tag in tags)
        {
            if (tag is GFX.FrameLabel label)
            {
                labels.TryAdd(label.Name, frame);
            }
            else if (tag.Code == GFX.TagCode.ShowFrame)
            {
                frame++;
            }
        }
        foreach (string label in (string[])["Normal", "Loop"])
        {
            if (labels.TryGetValue(label, out int rest))
            {
                return rest;
            }
        }
        return 0;
    }
}
