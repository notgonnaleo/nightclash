using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using Nightclash.Shared;

namespace Nightclash.Tools.GameData;

/// <summary>
/// The Arena's own banners, in menu/01_002_fe_notice.gfx, the file with the game's banners (the big centre-screen texts). Each banner
/// is a clip named TextEffect_[style]: its first frame is empty, the game writes the banner's texts in the parts "Text_0" to "Text_2"
/// and plays from the label "Normal" to the last frame. Some clips are left over in the file (no banner plays them); two become ours:
/// - the countdown (ArenaCountdown): "ROUND 1" over 3, 2, 1, one second each, then "FIGHT!";
/// - the score between two rounds (ArenaScoreScreen): a name, the score and a name on black.
/// Same tag format as ScreenLayoutPatch.
/// </summary>
internal static class ArenaBannersPatch
{
    const string FileName = "01_002_fe_notice.gfx";
    const string OriginalSha256 = "DF2EA156AC5D114B8D37A5F8A9CBBB6CCEF7A36CC1308D7FA8FFFC2AA388DBC8";

    const int FrameLabel = 43, PlaceObject3 = 70;
    const ushort FirstFreeCharacter = 1000; // the original uses 1..218

    const int FramesPerSecond = 30;
    const int FirstFrame = 2; // "Normal"
    const int LastFrame = 125; // of both banners; at most 128: the script's byte (Banner.StopFrameOffset) is signed
    const int FightFrame = FirstFrame + ArenaCountdown.Seconds * FramesPerSecond;

    const int StageWidth = 1920, StageHeight = 1080;
    const int CenterX = StageWidth / 2;
    const uint White = 0xFFF4EEDD;
    const uint Gold = 0xFFD8BE82;
    const uint Black = 0xFF000000;

    /// <summary>
    /// A text of a banner: its part name (null when the game writes nothing in it), its size in pixels, where its middle is, the width
    /// it has, and its scale and opacity (0 to 1) in every frame.
    /// </summary>
    sealed record Part(string? Name, string Text, int Size, uint Color, int X, int Y, int Width, Func<int, (double Scale, double Opacity)> GetLook);

    /// <summary>
    /// A clip of the original file that becomes one of our banners. Its script stops it on the last frame: that frame, counted from 0,
    /// is one byte of the file at StopFrameOffset.
    /// </summary>
    sealed record BannerClip(ushort Character, int StopFrameOffset, byte OriginalStopFrame, Func<int, double>? GetBackgroundOpacity, List<Part> Parts);

    public static void Apply(string unpackedDir, string targetPath)
    {
        byte[] original = File.ReadAllBytes(Path.Combine(unpackedDir, "menu", FileName));
        string hash = Convert.ToHexString(SHA256.HashData(original));
        if (hash != OriginalSha256)
        {
            throw new InvalidDataException($"{FileName} is not the one of game 1.03.3 (SHA-256 {hash}).");
        }

        string menuOut = Directory.CreateDirectory(Path.Combine(targetPath, "menu")).FullName;
        File.WriteAllBytes(Path.Combine(menuOut, FileName), Build(original));
        Console.WriteLine($"menu/{FileName}: the Arena countdown in TextEffect_{ArenaCountdown.Style}, the score in TextEffect_{ArenaScoreScreen.Style}");
    }

    static byte[] Build(byte[] original)
    {
        BannerClip[] banners =
        [
            new(177, 0x2849F, 74, null, GetCountdownParts()), // placed as TextEffect_100
            new(202, 0x28D10, 79, GetScoreBackgroundOpacity, GetScoreParts()), // placed as TextEffect_6
        ];

        byte[] source = [.. original];
        foreach (BannerClip banner in banners)
        {
            if (source[banner.StopFrameOffset] != banner.OriginalStopFrame)
            {
                throw new InvalidDataException($"{FileName}: the stop frame of clip {banner.Character} is not at 0x{banner.StopFrameOffset:X}.");
            }
            source[banner.StopFrameOffset] = LastFrame - 1;
        }

        using var output = new MemoryStream();
        int cursor = 8 + (5 + 4 * (source[8] >> 3) + 7) / 8 + 4; // signature and length, stage rectangle, frame rate and count
        output.Write(source.AsSpan(0, cursor));
        ushort character = FirstFreeCharacter;
        int written = 0;
        while (cursor < source.Length)
        {
            int start = cursor;
            (int type, Range range) = StatusScoreboardPatch.ReadTag(source, ref cursor);
            BannerClip? banner = null;
            if (type == ScreenLayoutPatch.DefineSprite)
            {
                ushort sprite = BinaryPrimitives.ReadUInt16LittleEndian(source.AsSpan(range));
                banner = banners.FirstOrDefault(entry => entry.Character == sprite);
            }
            if (banner != null)
            {
                character = WriteBanner(output, banner, character);
                written++;
            }
            else
            {
                output.Write(source.AsSpan(start, cursor - start));
            }
        }
        if (written != banners.Length)
        {
            throw new InvalidDataException($"{FileName}: {written} of the {banners.Length} clips were found.");
        }

        byte[] movie = output.ToArray();
        BinaryPrimitives.WriteInt32LittleEndian(movie.AsSpan(4), movie.Length);
        return movie;
    }

    static List<Part> GetCountdownParts()
    {
        var parts = new List<Part> { new("Text_0", "", 84, Gold, CenterX, 215, StageWidth, GetRoundLook) };
        for (int number = ArenaCountdown.Seconds; number >= 1; number--)
        {
            int start = FirstFrame + (ArenaCountdown.Seconds - number) * FramesPerSecond;
            parts.Add(new(null, number.ToString(), 400, White, CenterX, 425, StageWidth, frame => GetPopLook(frame - start, FramesPerSecond, fadeFrames: 6)));
        }
        parts.Add(new(null, "FIGHT!", 250, White, CenterX, 425, StageWidth, frame => GetPopLook(frame - FightFrame, LastFrame - FightFrame, fadeFrames: 12)));
        return parts;
    }

    /// <summary>
    /// The local side on the left, the rivals on the right, as in the score itself.
    /// </summary>
    static List<Part> GetScoreParts()
    {
        const int TextsStart = FirstFrame + 6; // once the background is black
        const int TextsLength = 108; // gone just before the game's black screen comes (ArenaScoreScreen.ShownMs)
        const int NameWidth = 720; // the widest 14 letters fit

        return
        [
            new("Text_0", "", 56, Gold, 370, 540, NameWidth, frame => GetFadeLook(frame - TextsStart, TextsLength)),
            new("Text_1", "", 280, White, CenterX, 530, StageWidth, frame => GetPopLook(frame - TextsStart, TextsLength, fadeFrames: 8)),
            new("Text_2", "", 56, Gold, StageWidth - 370, 540, NameWidth, frame => GetFadeLook(frame - TextsStart, TextsLength)),
        ];
    }

    static double GetScoreBackgroundOpacity(int frame)
    {
        const double FadeFrames = 5;

        return frame < LastFrame ? Math.Clamp((frame - FirstFrame + 1) / FadeFrames, 0, 1) : 0;
    }

    static (double Scale, double Opacity) GetFadeLook(int frame, int length)
    {
        const double FadeFrames = 8;

        return (1, Math.Clamp(Math.Min((frame + 1) / FadeFrames, (length - frame) / FadeFrames), 0, 1));
    }

    /// <summary>
    /// "ROUND 1": there while the numbers run.
    /// </summary>
    static (double Scale, double Opacity) GetRoundLook(int frame)
    {
        return GetFadeLook(frame - FirstFrame, FightFrame - FirstFrame);
    }

    /// <summary>
    /// A number, "FIGHT!" or the score, `frame` frames after its start: comes in large and settles, then fades before its `length` frames are over.
    /// </summary>
    static (double Scale, double Opacity) GetPopLook(int frame, int length, double fadeFrames)
    {
        const double PopFrames = 6;
        const double PopScale = 1.5;

        if (frame < 0 || frame >= length)
        {
            return (1, 0);
        }
        double left = 1 - Math.Min(1, (frame + 1) / PopFrames);
        double scale = 1 + (PopScale - 1) * left * left;
        double opacity = Math.Min((frame + 1) / PopFrames, (length - frame) / fadeFrames);
        return (scale, Math.Clamp(opacity, 0, 1));
    }

    /// <summary>
    /// Writes the banner's clip after the shapes and texts it needs, whose character ids start at `character`. Returns the next free id.
    /// </summary>
    static ushort WriteBanner(Stream output, BannerClip banner, ushort character)
    {
        var layers = new List<(string? Name, ushort Character, int X, int Y, Func<int, (double Scale, double Opacity)> GetLook)>();
        if (banner.GetBackgroundOpacity != null)
        {
            // Wider than the stage: a wide screen may show what is beside it. A shape cannot be drawn that wide, so it is scaled up.
            const int TimesTheStage = 3;

            ushort shape = character++;
            ScreenLayoutPatch.WriteTag(output, ScreenLayoutPatch.DefineShape3, ScreenLayoutPatch.Rectangle(shape, StageWidth, StageHeight, Black));
            layers.Add((null, shape, StageWidth * (1 - TimesTheStage) / 2, StageHeight * (1 - TimesTheStage) / 2, frame => (TimesTheStage, banner.GetBackgroundOpacity(frame))));
        }
        foreach (Part part in banner.Parts)
        {
            ushort field = character++, clip = character++;
            var text = new TextShape("Text", 0, 0, part.Width, part.Size * 3 / 2, part.Size, part.Color, TextAlign.Center);
            ScreenLayoutPatch.WriteTag(output, ScreenLayoutPatch.DefineEditText, ScreenLayoutPatch.TextField(field, text, part.Text));
            ScreenLayoutPatch.WriteTag(output, ScreenLayoutPatch.DefineSprite, TextClip(clip, field, part));
            layers.Add((part.Name, clip, part.X, part.Y, part.GetLook));
        }

        using var body = new MemoryStream();
        Write16(body, banner.Character);
        Write16(body, LastFrame);
        var shown = new (double Scale, double Opacity)[layers.Count];
        for (int frame = 1; frame <= LastFrame; frame++)
        {
            if (frame == FirstFrame)
            {
                ScreenLayoutPatch.WriteTag(body, FrameLabel, "Normal\0"u8.ToArray());
            }
            for (int index = 0; index < layers.Count; index++)
            {
                var layer = layers[index];
                (double Scale, double Opacity) look = layer.GetLook(frame);
                ushort depth = (ushort)(index * 2 + 1);
                if (frame == 1)
                {
                    ScreenLayoutPatch.WriteTag(body, ScreenLayoutPatch.PlaceObject2, Placement(depth, layer.Character, layer.Name, layer.X, layer.Y, look.Scale, look.Opacity));
                }
                else if (look != shown[index])
                {
                    ScreenLayoutPatch.WriteTag(body, ScreenLayoutPatch.PlaceObject2, Placement(depth, null, null, layer.X, layer.Y, look.Scale, look.Opacity));
                }
                shown[index] = look;
            }
            ScreenLayoutPatch.WriteTag(body, ScreenLayoutPatch.ShowFrame, []);
        }
        Write16(body, 0); // end
        ScreenLayoutPatch.WriteTag(output, ScreenLayoutPatch.DefineSprite, body.ToArray());
        return character;
    }

    /// <summary>
    /// A clip with one text, its middle at 0, 0 (it grows from there), with a dark shadow round it so it reads on any background. The
    /// field in it is called "Text_0" in the game's banners, whatever the clip is called.
    /// </summary>
    static byte[] TextClip(ushort character, ushort field, Part part)
    {
        const double MiddleOfLetters = 0.55; // of the game's font, from the top of the field, in text sizes

        using var place = new MemoryStream();
        place.WriteByte(0x26); // has a name, a position and a character
        place.WriteByte(0x01); // has filters
        Write16(place, 1); // depth
        Write16(place, field);
        place.Write(Matrix(-part.Width / 2, -(int)Math.Round(part.Size * MiddleOfLetters), scale: 1));
        place.Write("Text_0\0"u8);
        place.WriteByte(1); // one filter
        place.WriteByte(0); // a drop shadow
        place.Write([0, 0, 0, 0xFF]); // black
        WriteFixed(place, 10); // blur, x
        WriteFixed(place, 10); // blur, y
        WriteFixed(place, 0); // angle
        WriteFixed(place, 0); // distance: all round
        Write16(place, 0x0200); // strength 2.0
        place.WriteByte(0x21); // drawn under the text, one pass

        using var body = new MemoryStream();
        Write16(body, character);
        Write16(body, 1); // frames
        ScreenLayoutPatch.WriteTag(body, PlaceObject3, place.ToArray());
        ScreenLayoutPatch.WriteTag(body, ScreenLayoutPatch.ShowFrame, []);
        Write16(body, 0); // end
        return body.ToArray();
    }

    /// <summary>
    /// Puts a character in the banner's first frame, or changes its size and opacity in a later one (`character` null).
    /// </summary>
    static byte[] Placement(ushort depth, ushort? character, string? name, int x, int y, double scale, double opacity)
    {
        using var body = new MemoryStream();
        int flags = 0x04 | 0x08 | (character != null ? 0x02 : 0x01) | (name != null ? 0x20 : 0); // position, colour, new or moved, name
        body.WriteByte((byte)flags);
        Write16(body, depth);
        if (character != null)
        {
            Write16(body, character.Value);
        }
        body.Write(Matrix(x, y, scale));

        var color = new ScreenLayoutPatch.BitWriter();
        color.Unsigned(0b01, 2); // factors only: red, green, blue, opacity, 256 = as it is
        color.Unsigned(10, 4);
        color.Signed(256, 10);
        color.Signed(256, 10);
        color.Signed(256, 10);
        color.Signed((int)Math.Round(opacity * 256), 10);
        body.Write(color.ToArray());

        if (name != null)
        {
            body.Write(Encoding.ASCII.GetBytes(name + "\0"));
        }
        return body.ToArray();
    }

    static byte[] Matrix(int x, int y, double scale)
    {
        int factor = (int)Math.Round(scale * 65536);
        int factorBits = ScreenLayoutPatch.BitWriter.SignedSize(factor);
        int moveBits = Math.Max(ScreenLayoutPatch.BitWriter.SignedSize(x * 20), ScreenLayoutPatch.BitWriter.SignedSize(y * 20));

        var bits = new ScreenLayoutPatch.BitWriter();
        bits.Unsigned(1, 1); // has a scale
        bits.Unsigned((uint)factorBits, 5);
        bits.Signed(factor, factorBits);
        bits.Signed(factor, factorBits);
        bits.Unsigned(0, 1); // no rotation
        bits.Unsigned((uint)moveBits, 5);
        bits.Signed(x * 20, moveBits);
        bits.Signed(y * 20, moveBits);
        return bits.ToArray();
    }

    /// <summary>
    /// A 16.16 number.
    /// </summary>
    static void WriteFixed(Stream output, int value)
    {
        Write16(output, 0);
        Write16(output, (ushort)value);
    }

    static void Write16(Stream output, ushort value)
    {
        output.WriteByte((byte)value);
        output.WriteByte((byte)(value >> 8));
    }
}
