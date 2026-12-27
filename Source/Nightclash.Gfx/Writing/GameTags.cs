using System.Drawing;
using System.Globalization;
using Nightclash.Shared.UI.Models;
using SoulsFormats;

namespace Nightclash.Gfx.Writing;

/// <summary>
/// The parts a layout file of the game is made of, one method for each kind. Sizes in the file are twentieths of a pixel.
/// </summary>
internal static class GameTags
{
    /// <summary>
    /// The file's units in a pixel.
    /// </summary>
    public const int PerPixel = 20;

    /// <summary>
    /// The size something was drawn with, as a matrix of the file has it.
    /// </summary>
    private const double FullScale = 65536;

    /// <summary>
    /// The end of a frame.
    /// </summary>
    public static GFX.Tag GetFrameEnd()
    {
        return new GFX.Tag { Code = GFX.TagCode.ShowFrame, Data = [] };
    }

    /// <summary>
    /// A clip: pieces of its own, in one frame or more. `tags` without the end mark.
    /// </summary>
    public static GFX.DefineSprite GetClip(ushort id, int frames, List<GFX.Tag> tags)
    {
        tags.Add(new GFX.Tag { Code = GFX.TagCode.End, Data = [] });
        return new GFX.DefineSprite { Code = GFX.TagCode.DefineSprite, LongHeader = true, Id = id, FrameCount = (ushort)frames, Tags = tags };
    }

    /// <summary>
    /// Puts something in a clip or on the screen.
    /// </summary>
    public static GFX.PlaceObject GetPlacement(ushort depth, ushort character, string? name, double x, double y, double scaleX = 1, double scaleY = 1,
        double opacity = 1, TextHalo? halo = null, ushort? clipDepth = null)
    {
        return new GFX.PlaceObject
        {
            Code = halo != null ? GFX.TagCode.PlaceObject3 : GFX.TagCode.PlaceObject2,
            Depth = depth,
            CharacterId = character,
            Name = name,
            Matrix = GetMatrix(x, y, scaleX, scaleY),
            ColorTransform = opacity != 1 ? GetOpacity(opacity) : null,
            ClipDepth = clipDepth,
            Filters = halo != null ? [GetHalo(halo)] : null,
        };
    }

    /// <summary>
    /// Changes the place and the color of what stands at `depth`.
    /// </summary>
    public static GFX.PlaceObject GetMove(ushort depth, GFX.Matrix matrix, GFX.ColorTransform color)
    {
        return new GFX.PlaceObject
        {
            Code = GFX.TagCode.PlaceObject2,
            Move = true,
            Depth = depth,
            Matrix = matrix,
            ColorTransform = color,
        };
    }

    /// <summary>
    /// A color change that makes a part see-through (1 = as it is) and shows it through a glass of a color. Black stays black, also a halo's.
    /// </summary>
    public static GFX.ColorTransform GetOpacity(double opacity, Color? glass = null)
    {
        Color color = glass ?? Color.White;
        return new GFX.ColorTransform
        {
            HasMult = true,
            RedMult = GetTimes(color.R / 255.0),
            GreenMult = GetTimes(color.G / 255.0),
            BlueMult = GetTimes(color.B / 255.0),
            AlphaMult = GetTimes(opacity),
        };

        int GetTimes(double times)
        {
            const int AsItIs = 256;

            return (int)Math.Round(times * AsItIs);
        }
    }

    /// <summary>
    /// A place with its size and how far it is turned to the right, in degrees.
    /// </summary>
    public static GFX.Matrix GetTurned(double x, double y, double scale, double rotation)
    {
        GFX.Matrix matrix = GetMatrix(x, y, scale, scale);
        if (rotation != 0)
        {
            (double sin, double cos) = Math.SinCos(double.DegreesToRadians(rotation));
            matrix.HasScale = true;
            matrix.ScaleX = matrix.ScaleY = GetScale(scale * cos);
            matrix.HasRotate = true;
            matrix.RotateSkew0 = GetScale(scale * sin);
            matrix.RotateSkew1 = GetScale(-scale * sin);
        }
        return matrix;
    }

    /// <summary>
    /// A place in the file's units.
    /// </summary>
    public static int GetUnits(double pixels)
    {
        return (int)Math.Round(pixels * PerPixel);
    }

    /// <summary>
    /// A size as the file has it: 65536 = 1.
    /// </summary>
    public static int GetScale(double scale)
    {
        return (int)Math.Round(scale * FullScale);
    }

    /// <summary>
    /// The same place, to change without changing the other one. Null = the corner.
    /// </summary>
    public static GFX.Matrix GetCopy(GFX.Matrix? matrix)
    {
        if (matrix == null)
        {
            return new GFX.Matrix();
        }
        return new GFX.Matrix
        {
            HasScale = matrix.HasScale,
            ScaleX = matrix.ScaleX,
            ScaleY = matrix.ScaleY,
            HasRotate = matrix.HasRotate,
            RotateSkew0 = matrix.RotateSkew0,
            RotateSkew1 = matrix.RotateSkew1,
            TranslateX = matrix.TranslateX,
            TranslateY = matrix.TranslateY,
        };
    }

    /// <summary>
    /// Makes what a matrix shows so many times as wide and as high, along its own sides.
    /// </summary>
    public static void UpdateScale(GFX.Matrix matrix, double timesWidth, double timesHeight)
    {
        (double scaleX, double skewY, double skewX, double scaleY) = GetTurn(matrix);
        matrix.HasScale = true;
        matrix.ScaleX = GetScale(scaleX * timesWidth);
        matrix.ScaleY = GetScale(scaleY * timesHeight);
        matrix.RotateSkew0 = GetScale(skewY * timesWidth);
        matrix.RotateSkew1 = GetScale(skewX * timesHeight);
    }

    /// <summary>
    /// How a matrix stretches and turns, without the place: the first four numbers of matrix() in CSS. What the file leaves out is as usual.
    /// </summary>
    public static (double ScaleX, double SkewY, double SkewX, double ScaleY) GetTurn(GFX.Matrix matrix)
    {
        double scaleX = matrix.HasScale ? matrix.ScaleX / FullScale : 1;
        double scaleY = matrix.HasScale ? matrix.ScaleY / FullScale : 1;
        double skewY = matrix.HasRotate ? matrix.RotateSkew0 / FullScale : 0;
        double skewX = matrix.HasRotate ? matrix.RotateSkew1 / FullScale : 0;
        return (scaleX, skewY, skewX, scaleY);
    }

    /// <summary>
    /// A texture the game finds by its name, as in the game's own layouts.
    /// </summary>
    public static GFX.DefineExternalImage2 GetTexture(ushort id, string name, int width, int height)
    {
        const ushort Tga = 0x0D;

        return new GFX.DefineExternalImage2
        {
            Code = GFX.TagCode.GfxDefineExternalImage2,
            LongHeader = true,
            Id = id,
            BitmapFormat = Tga,
            TargetWidth = (ushort)width,
            TargetHeight = (ushort)height,
            ExportName = name,
            FileName = name + ".tga",
            Extra = [],
        };
    }

    /// <summary>
    /// A text field in the game's font. Without a text of its own it starts empty: the mod or the game writes it.
    /// </summary>
    public static GFX.DefineEditText GetText(ushort id, int width, int height, int size, Color color, TextAlign align, string text)
    {
        return new GFX.DefineEditText
        {
            Code = GFX.TagCode.DefineEditText,
            LongHeader = true,
            Id = id,
            Bounds = GetBounds(width, height),
            WordWrap = true,
            Multiline = true,
            ReadOnly = true,
            NoSelect = true,
            UseOutlines = true,
            FontClass = "MenuFont_01",
            FontHeight = (ushort)(size * PerPixel),
            TextColor = color,
            Layout = new GFX.EditTextLayout { Align = (GFX.TextAlign)align },
            VariableName = "",
            InitialText = text,
        };
    }

    /// <summary>
    /// A rectangle of one color.
    /// </summary>
    public static GFX.DefineShape GetRectangle(ushort id, int width, int height, Color color)
    {
        const int LongestSize = 17; // the length of an edge is written in 4 bits, less 2: at most 3276 pixels

        int right = width * PerPixel;
        int down = height * PerPixel;
        int size = Math.Max(GetSignedSize(right), GetSignedSize(down));
        if (size > LongestSize)
        {
            throw new InvalidDataException($"a rectangle of {width} x {height} pixels is too large for the file format");
        }

        var bits = new List<bool>();
        AddBits(1, 4); // bits of a fill style number
        AddBits(0, 4); // bits of a line style number
        AddBits(0b000010, 6); // style change: fill style 0, no move (the pen starts at 0, 0)
        AddBits(1, 1);
        AddEdge(isDown: false, right);
        AddEdge(isDown: true, down);
        AddEdge(isDown: false, -right);
        AddEdge(isDown: true, -down);
        AddBits(0, 6); // end

        byte[] edges = new byte[(bits.Count + 7) / 8];
        for (int index = 0; index < bits.Count; index++)
        {
            if (bits[index])
            {
                edges[index / 8] |= (byte)(0x80 >> index % 8);
            }
        }
        return new GFX.DefineShape
        {
            Code = GFX.TagCode.DefineShape3,
            LongHeader = true,
            Id = id,
            Bounds = GetBounds(width, height),
            // One fill style, solid, its color; no line style.
            Records = [1, 0, color.R, color.G, color.B, color.A, 0, .. edges],
        };

        void AddBits(int value, int count)
        {
            for (int bit = count - 1; bit >= 0; bit--)
            {
                bits.Add((value >> bit & 1) != 0);
            }
        }

        void AddEdge(bool isDown, int length)
        {
            AddBits(0b11, 2); // a straight edge
            AddBits(size - 2, 4);
            AddBits(0, 1); // along one side
            AddBits(isDown ? 1 : 0, 1);
            AddBits(length, size);
        }
    }

    /// <summary>
    /// The color of "#RRGGBB".
    /// </summary>
    public static Color GetColor(string color)
    {
        if (color.Length != 7 || color[0] != '#' || !int.TryParse(color.AsSpan(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int rgb))
        {
            throw new InvalidDataException($"\"{color}\" is not a color like \"#E6C874\"");
        }
        return Color.FromArgb(255, Color.FromArgb(rgb));
    }

    private static GFX.Matrix GetMatrix(double x, double y, double scaleX, double scaleY)
    {
        return new GFX.Matrix
        {
            HasScale = scaleX != 1 || scaleY != 1,
            ScaleX = GetScale(scaleX),
            ScaleY = GetScale(scaleY),
            TranslateX = GetUnits(x),
            TranslateY = GetUnits(y),
        };
    }

    private static GFX.Rect GetBounds(int width, int height)
    {
        return new GFX.Rect { XMin = 0, XMax = width * PerPixel, YMin = 0, YMax = height * PerPixel };
    }

    /// <summary>
    /// A drop shadow that falls nowhere: black, spread evenly around the letters.
    /// </summary>
    private static GFX.Filter GetHalo(TextHalo halo)
    {
        const int BlurX = 4, BlurY = 8, StrengthAt = 20; // after the color; then the angle and the distance, both 0

        byte[] data = new byte[23];
        data[3] = 255; // black, opaque
        BitConverter.TryWriteBytes(data.AsSpan(BlurX), halo.Blur << 16);
        BitConverter.TryWriteBytes(data.AsSpan(BlurY), halo.Blur << 16);
        BitConverter.TryWriteBytes(data.AsSpan(StrengthAt), (short)(halo.Strength << 8));
        data[22] = 0x21; // drawn behind the text, one pass
        return new GFX.Filter { Type = GFX.FilterType.DropShadow, Data = data };
    }

    /// <summary>
    /// How many bits a number with a sign takes.
    /// </summary>
    private static int GetSignedSize(int value)
    {
        return 33 - System.Numerics.BitOperations.LeadingZeroCount((uint)(value < 0 ? ~value : value));
    }
}
