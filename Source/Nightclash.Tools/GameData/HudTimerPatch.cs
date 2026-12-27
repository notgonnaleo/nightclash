using System.Buffers.Binary;
using System.Security.Cryptography;
using Nightclash.Shared;

namespace Nightclash.Tools.GameData;

/// <summary>
/// The match clock on the combat screen, in menu/01_000_fe.gfx (the game's HUD): the fields of HudTimerLayout, added to the screen
/// itself (not to one of its clips) in front of everything else. They start empty: the mod writes them in a match. Each has a black
/// halo around its letters, as the names over the players' heads have, so it reads over a bright scene too.
/// Same tag format as ScreenLayoutPatch.
/// </summary>
internal static class HudTimerPatch
{
    const string OriginalSha256 = "CF7A7FBEE0A3E966BC707CBE23EA44089D08CB570FB2F4DD461676AE5BD7EE76";

    const int PlaceObject3 = 70;
    const ushort FirstFreeCharacter = 800; // the original uses 1..712
    const ushort FirstFreeDepth = 900; // the screen uses depths up to 859

    public static void Apply(string unpackedDir, string targetPath)
    {
        string file = HudTimerLayout.FileName + ".gfx";
        byte[] original = File.ReadAllBytes(Path.Combine(unpackedDir, "menu", file));
        string hash = Convert.ToHexString(SHA256.HashData(original));
        if (hash != OriginalSha256)
        {
            throw new InvalidDataException($"{file} is not the one of game 1.03.3 (SHA-256 {hash}).");
        }

        string menuOut = Directory.CreateDirectory(Path.Combine(targetPath, "menu")).FullName;
        File.WriteAllBytes(Path.Combine(menuOut, file), Build(original));
        Console.WriteLine($"menu/{file}: {HudTimerLayout.Fields.Length} match clock fields");
    }

    static byte[] Build(byte[] original)
    {
        using var output = new MemoryStream();
        int cursor = 8 + (5 + 4 * (original[8] >> 3) + 7) / 8 + 4; // signature and length, stage rectangle, frame rate and count
        output.Write(original.AsSpan(0, cursor));
        bool added = false;
        while (cursor < original.Length)
        {
            int start = cursor;
            (int type, _) = StatusScoreboardPatch.ReadTag(original, ref cursor);
            if (type == ScreenLayoutPatch.ShowFrame && !added)
            {
                // The screen has one frame: what is placed before it shows is there from the start.
                AddFields(output);
                added = true;
            }
            output.Write(original.AsSpan(start, cursor - start));
        }
        if (!added)
        {
            throw new InvalidDataException($"{HudTimerLayout.FileName}.gfx has no frame.");
        }

        byte[] movie = output.ToArray();
        BinaryPrimitives.WriteInt32LittleEndian(movie.AsSpan(4), movie.Length);
        return movie;
    }

    static void AddFields(MemoryStream output)
    {
        ushort character = FirstFreeCharacter;
        ushort depth = FirstFreeDepth;
        foreach (TextShape text in HudTimerLayout.Fields)
        {
            ScreenLayoutPatch.WriteTag(output, ScreenLayoutPatch.DefineEditText, ScreenLayoutPatch.TextField(character, text));
            ScreenLayoutPatch.WriteTag(output, PlaceObject3, PlacementWithHalo(character, depth, text));
            character++;
            depth++;
        }
    }

    /// <summary>
    /// The field's placement with the halo: PlaceObject3 is PlaceObject2 with a second byte of flags, and the effects at its end.
    /// </summary>
    static byte[] PlacementWithHalo(ushort character, ushort depth, TextShape text)
    {
        const byte HasEffects = 0x01;

        byte[] placement = ScreenLayoutPatch.Placement(character, depth, text.Name, text.X, text.Y);
        return [placement[0], HasEffects, .. placement[1..], .. Halo()];
    }

    /// <summary>
    /// A drop shadow that falls nowhere: black, spread evenly around the letters.
    /// </summary>
    static byte[] Halo()
    {
        const int Blur = 6; // pixels
        const int Strength = 4; // the names over the heads have 3, on smaller letters

        var effect = new byte[25];
        effect[0] = 1; // one effect
        effect[1] = 0; // a drop shadow
        effect[5] = 255; // its colour: black, opaque
        BinaryPrimitives.WriteInt32LittleEndian(effect.AsSpan(6), Blur << 16);
        BinaryPrimitives.WriteInt32LittleEndian(effect.AsSpan(10), Blur << 16);
        // 14: the angle, 18: the distance, both 0
        BinaryPrimitives.WriteInt16LittleEndian(effect.AsSpan(22), Strength << 8);
        effect[24] = 0x21; // drawn behind the text, one pass
        return effect;
    }
}
