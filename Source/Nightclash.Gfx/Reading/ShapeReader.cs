using System.Globalization;
using System.Text;
using Nightclash.Gfx.Models;
using Nightclash.Gfx.Writing;
using SoulsFormats;

namespace Nightclash.Gfx.Reading;

/// <summary>
/// The outlines of a shape of the game. The file has them as one line that goes around everything, where each stretch says which color is on
/// its left and which on its right.
/// </summary>
internal sealed class ShapeReader
{
    private readonly BitReader reader;
    private readonly int version;
    private readonly IReadOnlyDictionary<int, string> textures;
    private readonly List<GameOutline> outlines = [];
    private readonly SortedDictionary<int, List<Edge>> fillEdges = [];
    private readonly SortedDictionary<int, List<Edge>> lineEdges = [];
    private List<Fill> fills = [];
    private List<Line> lines = [];

    private ShapeReader(GFX.DefineShape shape, IReadOnlyDictionary<int, string> textures)
    {
        reader = new BitReader(shape.Records);
        version = shape.Version;
        this.textures = textures;
    }

    /// <summary>
    /// `textures`: the names of the textures of the same file, by number.
    /// </summary>
    public static GameOutline[] GetOutlines(GFX.DefineShape shape, IReadOnlyDictionary<int, string> textures)
    {
        var reader = new ShapeReader(shape, textures);
        reader.ReadStyles();
        reader.ReadEdges();
        return [.. reader.outlines];
    }

    private void ReadEdges()
    {
        int fillBits = reader.GetNumber(4);
        int lineBits = reader.GetNumber(4);
        int left = 0, right = 0, line = 0; // the styles at each side of the pen, 0 = none
        (int X, int Y) pen = (0, 0);
        while (true)
        {
            if (reader.GetFlag())
            {
                Edge edge = GetEdge(pen);
                AddEdge(fillEdges, left, new Edge(edge.To, edge.Curve, edge.From)); // so that every outline goes around in the same direction
                AddEdge(fillEdges, right, edge);
                AddEdge(lineEdges, line, edge);
                pen = edge.To;
                continue;
            }

            bool hasNewStyles = reader.GetFlag();
            bool hasLine = reader.GetFlag();
            bool hasRight = reader.GetFlag();
            bool hasLeft = reader.GetFlag();
            bool hasMove = reader.GetFlag();
            if (!hasNewStyles && !hasLine && !hasRight && !hasLeft && !hasMove)
            {
                break;
            }
            if (hasMove)
            {
                int bits = reader.GetNumber(5);
                pen = (reader.GetSigned(bits), reader.GetSigned(bits));
            }
            left = hasLeft ? reader.GetNumber(fillBits) : left;
            right = hasRight ? reader.GetNumber(fillBits) : right;
            line = hasLine ? reader.GetNumber(lineBits) : line;
            if (hasNewStyles)
            {
                AddOutlines();
                ReadStyles();
                fillBits = reader.GetNumber(4);
                lineBits = reader.GetNumber(4);
            }
        }
        AddOutlines();
    }

    private Edge GetEdge((int X, int Y) from)
    {
        bool isStraight = reader.GetFlag();
        int bits = reader.GetNumber(4) + 2;
        if (!isStraight)
        {
            (int X, int Y) curve = (from.X + reader.GetSigned(bits), from.Y + reader.GetSigned(bits));
            return new Edge(from, curve, (curve.X + reader.GetSigned(bits), curve.Y + reader.GetSigned(bits)));
        }

        bool isSlanted = reader.GetFlag();
        bool isDown = !isSlanted && reader.GetFlag();
        int x = isSlanted || !isDown ? reader.GetSigned(bits) : 0;
        int y = isSlanted || isDown ? reader.GetSigned(bits) : 0;
        return new Edge(from, null, (from.X + x, from.Y + y));
    }

    private static void AddEdge(SortedDictionary<int, List<Edge>> edges, int style, Edge edge)
    {
        if (style == 0)
        {
            return;
        }
        if (!edges.TryGetValue(style, out List<Edge>? list))
        {
            list = [];
            edges.Add(style, list);
        }
        list.Add(edge);
    }

    /// <summary>
    /// Makes outlines of the edges read so far, which use the styles read so far.
    /// </summary>
    private void AddOutlines()
    {
        foreach ((int style, List<Edge> edges) in fillEdges)
        {
            Fill fill = fills[style - 1];
            outlines.Add(new GameOutline { Path = GetPath(edges, isClosed: true), Color = fill.Color, Texture = fill.Texture });
        }
        foreach ((int style, List<Edge> edges) in lineEdges)
        {
            Line line = lines[style - 1];
            outlines.Add(new GameOutline { Path = GetPath(edges, isClosed: false), Color = line.Color, Line = line.Width });
        }
        fillEdges.Clear();
        lineEdges.Clear();
    }

    /// <summary>
    /// Puts the edges one after the other, each where the last one ended.
    /// </summary>
    private static string GetPath(List<Edge> edges, bool isClosed)
    {
        var path = new StringBuilder();
        var rest = new List<Edge>(edges);
        while (rest.Count > 0)
        {
            Edge edge = rest[0];
            rest.RemoveAt(0);
            (int X, int Y) start = edge.From;
            path.Append($"M{GetPoint(start)}");
            while (true)
            {
                path.Append(edge.Curve != null ? $"Q{GetPoint(edge.Curve.Value)} {GetPoint(edge.To)}" : $"L{GetPoint(edge.To)}");
                int next = edge.To == start ? -1 : rest.FindIndex(other => other.From == edge.To);
                if (next < 0)
                {
                    break;
                }
                edge = rest[next];
                rest.RemoveAt(next);
            }
            if (isClosed)
            {
                path.Append('Z');
            }
        }
        return path.ToString();
    }

    private static string GetPoint((int X, int Y) point)
    {
        return string.Create(CultureInfo.InvariantCulture, $"{(double)point.X / GameTags.PerPixel} {(double)point.Y / GameTags.PerPixel}");
    }

    private void ReadStyles()
    {
        fills = [];
        int fillCount = GetCount();
        for (int index = 0; index < fillCount; index++)
        {
            fills.Add(GetFill());
        }
        lines = [];
        int lineCount = GetCount();
        for (int index = 0; index < lineCount; index++)
        {
            lines.Add(GetLine());
        }
        reader.SkipToByte();
    }

    private int GetCount()
    {
        const int GoesOn = 255;

        int count = reader.GetByte();
        return count == GoesOn ? reader.GetShort() : count;
    }

    private Fill GetFill()
    {
        const int Solid = 0x00, FirstGradient = 0x10, FocalGradient = 0x13, FirstTexture = 0x40, LastTexture = 0x43;

        int type = reader.GetByte();
        if (type == Solid)
        {
            return new Fill(GetColor(), null);
        }
        if (type is >= FirstGradient and <= FocalGradient)
        {
            SkipMatrix();
            int count = reader.GetByte() & 0x0F;
            var colors = new List<string>();
            for (int index = 0; index < count; index++)
            {
                reader.GetByte(); // where in the gradient the color is
                colors.Add(GetColor());
            }
            if (type == FocalGradient)
            {
                reader.GetShort();
            }
            return new Fill(GetMiddle(colors), null);
        }
        if (type is >= FirstTexture and <= LastTexture)
        {
            int texture = reader.GetShort();
            SkipMatrix();
            return new Fill("#808080FF", textures.GetValueOrDefault(texture));
        }
        throw new InvalidDataException($"unknown fill 0x{type:X2} in a shape");
    }

    private Line GetLine()
    {
        const int Miter = 2;

        double width = (double)reader.GetShort() / GameTags.PerPixel;
        if (version < 4)
        {
            return new Line(width, GetColor());
        }
        reader.GetNumber(2); // how it starts
        int join = reader.GetNumber(2);
        bool hasFill = reader.GetFlag();
        reader.GetNumber(11); // how it grows and how it ends
        if (join == Miter)
        {
            reader.GetShort();
        }
        return new Line(width, hasFill ? GetFill().Color : GetColor());
    }

    private string GetColor()
    {
        int red = reader.GetByte();
        int green = reader.GetByte();
        int blue = reader.GetByte();
        int opacity = version >= 3 ? reader.GetByte() : 255; // the older ones cannot be seen through
        return $"#{red:X2}{green:X2}{blue:X2}{opacity:X2}";
    }

    private static string GetMiddle(List<string> colors)
    {
        var middle = new StringBuilder("#");
        for (int part = 1; part < 9; part += 2)
        {
            middle.Append($"{(int)colors.Average(color => Convert.ToInt32(color.Substring(part, 2), 16)):X2}");
        }
        return middle.ToString();
    }

    private void SkipMatrix()
    {
        reader.SkipToByte();
        for (int part = 0; part < 2; part++) // its size, then its turn: both can be missing
        {
            if (reader.GetFlag())
            {
                reader.GetNumber(2 * reader.GetNumber(5));
            }
        }
        reader.GetNumber(2 * reader.GetNumber(5));
        reader.SkipToByte();
    }

    /// <summary>
    /// A stretch of the line. `Curve` is the point it bends to, null for a straight one.
    /// </summary>
    private sealed record Edge((int X, int Y) From, (int X, int Y)? Curve, (int X, int Y) To);

    private sealed record Fill(string Color, string? Texture);

    private sealed record Line(double Width, string Color);
}
