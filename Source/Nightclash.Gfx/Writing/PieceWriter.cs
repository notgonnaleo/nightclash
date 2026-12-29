using System.Drawing;
using Nightclash.Gfx.Models;
using Nightclash.Shared.UI;
using Nightclash.Shared.UI.Models;
using SoulsFormats;

namespace Nightclash.Gfx.Writing;

/// <summary>
/// Turns our pieces into parts of one of the game's layout files. Every piece becomes a clip or a text field of its own (only those have a
/// name the game finds), with its top left corner at 0, 0.
/// </summary>
internal sealed class PieceWriter
{
    /// <summary>
    /// The game writes a banner's text in a field of this name inside the clip of the same name, whatever the clip's own is.
    /// </summary>
    private const string InnerText = "Text_0";

    private readonly IReadOnlyDictionary<string, TextureSize> textureSizes;
    private readonly ushort? boxBackground;
    private readonly Dictionary<string, ushort> textures = [];
    private List<GFX.Tag> definitions = [];
    private ushort nextCharacter;
    private ushort? box;

    /// <param name="game">The file the pieces go in.</param>
    /// <param name="textureSizes">The game's common menu textures.</param>
    /// <param name="boxBackground">The clip with the side menu's background, for the boxes. Null = a file without it: no boxes.</param>
    public PieceWriter(GFX game, IReadOnlyDictionary<string, TextureSize> textureSizes, ushort? boxBackground = null)
    {
        this.textureSizes = textureSizes;
        this.boxBackground = boxBackground;
        nextCharacter = (ushort)(game.AllTags().Max(tag => tag.DefinedCharacterId ?? 0) + 1);
    }

    /// <summary>
    /// What the pieces written since the last call are made of. It goes in the file before the clip that shows them.
    /// </summary>
    public List<GFX.Tag> TakeDefinitions()
    {
        List<GFX.Tag> taken = definitions;
        definitions = [];
        textures.Clear(); // the next pieces may go before these in the file
        box = null;
        return taken;
    }

    /// <summary>
    /// What puts the pieces on the screen, one for each, from `depth` on: the last one in front.
    /// </summary>
    public List<GFX.Tag> GetPlacements(IEnumerable<Piece> pieces, ushort depth)
    {
        return GetPlacements(pieces, depth, []);
    }

    /// <summary>
    /// The same for a banner: its pieces move in its own frames. A list for each frame, from `firstFrame` on.
    /// </summary>
    public List<GFX.Tag>[] GetPlacementsByFrame(IEnumerable<Piece> pieces, ushort depth, int firstFrame, int frames)
    {
        var tags = new List<GFX.Tag>[frames];
        for (int index = 0; index < frames; index++)
        {
            tags[index] = [];
        }
        foreach (Piece piece in pieces)
        {
            if (piece.Animate != null)
            {
                AddFrames(tags, piece, piece.Animate, WriteStill(piece), piece.Name, depth, piece.X, piece.Y, firstFrame);
            }
            else
            {
                tags[0].AddRange(GetPlacements([piece], depth));
            }
            depth++;
        }
        return tags;
    }

    private List<GFX.Tag> GetPlacements(IEnumerable<Piece> pieces, ushort depth, CopyException[] exceptions)
    {
        var placements = new List<GFX.Tag>();
        foreach (Piece piece in pieces)
        {
            if (piece is GroupPiece { Repeat: not null } group)
            {
                for (int copy = 0; copy < group.Repeat.Count; copy++)
                {
                    ushort character = WriteGroup(group, copy);
                    placements.Add(GameTags.GetPlacement(depth++, character, $"{group.Name}{copy}", group.X + copy * group.Repeat.X, group.Y + copy * group.Repeat.Y));
                }
            }
            else if (piece.Animate != null)
            {
                placements.Add(GameTags.GetPlacement(depth++, WriteAnimation(piece, piece.Animate), piece.Name, piece.X, piece.Y));
            }
            else if (piece is TextPiece text)
            {
                string color = exceptions.FirstOrDefault(exception => exception.Piece == text.Name)?.Color ?? text.Color;
                placements.Add(GetTurned(GameTags.GetPlacement(depth++, WriteText(text, color), text.Name, text.X, text.Y, halo: text.Halo), text));
            }
            else
            {
                placements.Add(GetTurned(GameTags.GetPlacement(depth++, WriteStill(piece), piece.Name, piece.X, piece.Y), piece));
            }
        }
        return placements;
    }

    /// <summary>
    /// The placement of a piece without an animation, turned as the piece is. The piece keeps its own name, so the mod finds it as any other.
    /// </summary>
    private static GFX.PlaceObject GetTurned(GFX.PlaceObject placement, Piece piece)
    {
        if (piece.Rotation != 0)
        {
            (double x, double y) = PieceShape.GetCorner(piece, 1, piece.Rotation);
            placement.Matrix = GameTags.GetTurned(piece.X + x, piece.Y + y, 1, piece.Rotation);
        }
        return placement;
    }

    /// <summary>
    /// The piece as it is without its animation. Returns its number. One with an animated color is white: the color is a glass over it.
    /// </summary>
    private ushort WriteStill(Piece piece)
    {
        const string White = "#FFFFFF";

        bool hasColors = piece.Animate?.Color.Length > 0;
        return piece switch
        {
            TexturePiece texture => WriteTexture(texture),
            PicturePiece => WriteRectangle(piece.Width, piece.Height, Color.FromArgb(0x33, 0x33, 0x33)), // never seen: a picture without an icon is hidden
            FillPiece fill => WriteFill(fill, hasColors ? White : fill.Color),
            BoxPiece => WriteBox(piece),
            GroupPiece group => WriteGroup(group, 0),
            TextPiece text => WriteClip(GameTags.GetPlacement(1, WriteText(text, hasColors ? White : text.Color), InnerText, 0, 0, halo: text.Halo)),
            _ => throw new InvalidDataException($"\"{piece.Name}\": unknown type of piece"),
        };
    }

    private ushort WriteGroup(GroupPiece group, int copy)
    {
        CopyException[] exceptions = [.. group.Exceptions.Where(exception => exception.Copy == copy)];
        return WriteClip([.. GetPlacements(group.Pieces, 1, exceptions)]);
    }

    private ushort WriteText(TextPiece text, string color)
    {
        ushort character = nextCharacter++;
        definitions.Add(GameTags.GetText(character, text.Width, text.Height, text.Size, GameTags.GetColor(color), text.Align, text.Text ?? ""));
        return character;
    }

    private ushort WriteTexture(TexturePiece piece)
    {
        TextureSize size = textureSizes[piece.Texture];
        if (!textures.TryGetValue(piece.Texture, out ushort texture))
        {
            texture = nextCharacter++;
            textures.Add(piece.Texture, texture);
            definitions.Add(GameTags.GetTexture(texture, piece.Texture, size.Width, size.Height));
        }
        return WriteClip(GameTags.GetPlacement(1, texture, null, 0, 0, (double)piece.Width / size.Width, (double)piece.Height / size.Height, piece.Opacity));
    }

    /// <summary>
    /// The game paints an icon over the shape inside a clip, so a picture is a clip with a rectangle in it.
    /// </summary>
    private ushort WriteRectangle(int width, int height, Color color)
    {
        ushort shape = nextCharacter++;
        definitions.Add(GameTags.GetRectangle(shape, width, height, color));
        return WriteClip(GameTags.GetPlacement(1, shape, null, 0, 0));
    }

    /// <summary>
    /// A shape cannot be drawn larger than about one and a half screens, so a small one is made larger.
    /// </summary>
    private ushort WriteFill(FillPiece piece, string color)
    {
        const int Side = 100;

        ushort shape = nextCharacter++;
        definitions.Add(GameTags.GetRectangle(shape, Side, Side, GameTags.GetColor(color)));
        return WriteClip(GameTags.GetPlacement(1, shape, null, 0, 0, (double)piece.Width / Side, (double)piece.Height / Side, piece.Opacity));
    }

    private ushort WriteBox(Piece piece)
    {
        const int BackgroundSize = 794; // the side menu's background, a square

        if (boxBackground == null)
        {
            throw new InvalidDataException($"\"{piece.Name}\": only a screen of ours can have a box");
        }
        if (box == null)
        {
            // The game's texture has a hard top edge. Show its lower half twice, one of them upside down. A mask only cuts the next depth.
            const int Half = BackgroundSize / 2;

            ushort mask = nextCharacter++;
            definitions.Add(GameTags.GetRectangle(mask, BackgroundSize, Half, Color.White));
            box = WriteClip(
                GameTags.GetPlacement(1, mask, null, 0, 0, clipDepth: 2),
                GameTags.GetPlacement(2, boxBackground.Value, null, 0, BackgroundSize, scaleY: -1),
                GameTags.GetPlacement(3, mask, null, 0, Half, clipDepth: 4),
                GameTags.GetPlacement(4, boxBackground.Value, null, 0, 0));
        }
        return WriteClip(GameTags.GetPlacement(1, box.Value, null, 0, 0, (double)piece.Width / BackgroundSize, (double)piece.Height / BackgroundSize));
    }

    /// <summary>
    /// A clip with a frame for each one of the animation. Without a script of its own the game plays it over and over; the mod stops the ones it
    /// plays itself (Nightclash.GameApi.UI.Animation).
    /// </summary>
    private ushort WriteAnimation(Piece piece, PieceAnimation animation)
    {
        var frames = new List<GFX.Tag>[animation.FrameCount];
        for (int index = 0; index < frames.Length; index++)
        {
            frames[index] = [];
        }
        AddFrames(frames, piece, animation, WriteStill(piece), null, 1, 0, 0, firstFrame: 0);

        ushort character = nextCharacter++;
        definitions.Add(GameTags.GetClip(character, frames.Length, [.. frames.SelectMany(frame => frame.Append(GameTags.GetFrameEnd()))]));
        return character;
    }

    /// <summary>
    /// Adds the piece to the first frame, and to each later one where it looks different.
    /// </summary>
    private static void AddFrames(List<GFX.Tag>[] frames, Piece piece, PieceAnimation animation, ushort still, string? name, ushort depth, int x, int y, int firstFrame)
    {
        (double X, double Y, double Scale, double Rotation, double Opacity, Color? Color) shown = default;
        for (int index = 0; index < frames.Length; index++)
        {
            int frame = firstFrame + index;
            double scale = AnimationFrames.GetValue(animation.Scale, frame, 1);
            double rotation = piece.Rotation + AnimationFrames.GetValue(animation.Rotation, frame, 0);
            double opacity = AnimationFrames.GetValue(animation.Opacity, frame, 1);
            Color? color = AnimationFrames.GetColor(animation.Color, frame);
            (double cornerX, double cornerY) = PieceShape.GetCorner(piece, scale, rotation);
            double left = x + AnimationFrames.GetValue(animation.X, frame, 0) + cornerX;
            double top = y + AnimationFrames.GetValue(animation.Y, frame, 0) + cornerY;
            if (index == 0)
            {
                GFX.PlaceObject first = GameTags.GetPlacement(depth, still, name, left, top, opacity: opacity);
                first.Matrix = GameTags.GetTurned(left, top, scale, rotation);
                if (color != null)
                {
                    first.ColorTransform = GameTags.GetOpacity(opacity, color);
                }
                frames[index].Add(first);
            }
            else if (shown != (left, top, scale, rotation, opacity, color))
            {
                frames[index].Add(GameTags.GetMove(depth, GameTags.GetTurned(left, top, scale, rotation), GameTags.GetOpacity(opacity, color)));
            }
            shown = (left, top, scale, rotation, opacity, color);
        }
    }

    /// <summary>
    /// A clip of one frame.
    /// </summary>
    private ushort WriteClip(params GFX.Tag[] placements)
    {
        ushort character = nextCharacter++;
        definitions.Add(GameTags.GetClip(character, 1, [.. placements, GameTags.GetFrameEnd()]));
        return character;
    }
}
