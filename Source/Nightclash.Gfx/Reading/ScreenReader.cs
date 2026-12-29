using System.Drawing;
using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;
using Nightclash.Gfx.Models;
using Nightclash.Gfx.Writing;
using SoulsFormats;

namespace Nightclash.Gfx.Reading;

/// <summary>
/// Turns a layout file of the game into pieces the editor can draw.
/// </summary>
public static partial class ScreenReader
{
    /// <summary>
    /// `name`: the file, without ".gfx".
    /// </summary>
    public static GameScreen GetScreen(string name, byte[] file)
    {
        GFX game = GFX.Read(file);
        var characters = new Dictionary<int, GFX.Tag>();
        foreach (GFX.Tag tag in game.Tags)
        {
            if (tag.DefinedCharacterId != null)
            {
                characters[tag.DefinedCharacterId.Value] = tag;
            }
        }
        Dictionary<int, string> textures = characters.Where(entry => entry.Value is GFX.DefineExternalImage2)
            .ToDictionary(entry => entry.Key, entry => ((GFX.DefineExternalImage2)entry.Value).ExportName);

        return new GameScreen
        {
            File = name,
            Original = GameFile.GetHash(file),
            Parts = GetParts(game.Tags),
            Clips = characters.Values.OfType<GFX.DefineSprite>().ToDictionary(clip => (int)clip.Id, clip => GetParts(clip.Tags)),
        };

        GamePart[] GetParts(List<GFX.Tag> tags)
        {
            List<ClipPart> parts = ClipReader.GetParts(tags);
            return [.. parts.Select(part => GetPart(parts, part, characters.GetValueOrDefault(part.Character), textures))];
        }
    }

    private static GamePart GetPart(List<ClipPart> parts, ClipPart part, GFX.Tag? character, Dictionary<int, string> textures)
    {
        GFX.Rect? bounds = character switch
        {
            GFX.DefineEditText text => text.Bounds,
            GFX.DefineShape shape => shape.Bounds,
            _ => null,
        };
        var image = character as GFX.DefineExternalImage2;
        var field = character as GFX.DefineEditText;
        return new GamePart
        {
            Piece = ClipReader.GetPiece(parts, part),
            Depth = part.Depth,
            Type = character switch
            {
                GFX.DefineSprite => GamePartType.Clip,
                GFX.DefineEditText => GamePartType.Text,
                GFX.DefineExternalImage2 => GamePartType.Texture,
                GFX.DefineShape => GamePartType.Shape,
                _ => GamePartType.Other,
            },
            Clip = character is GFX.DefineSprite ? part.Character : null,
            Matrix = GetMatrix(part.Matrix),
            Color = GetColorChange(part.Color),
            IsShown = part.IsShown,
            Moves = part.Placements.Where(placement => placement.Matrix != null).Select(placement => (placement.Matrix.TranslateX, placement.Matrix.TranslateY)).Distinct().Count() > 1,
            CutsTo = part.ClipDepth,
            Left = GetPixels(bounds?.XMin ?? 0),
            Top = GetPixels(bounds?.YMin ?? 0),
            Width = image?.TargetWidth ?? GetPixels((bounds?.XMax ?? 0) - (bounds?.XMin ?? 0)),
            Height = image?.TargetHeight ?? GetPixels((bounds?.YMax ?? 0) - (bounds?.YMin ?? 0)),
            Texture = image?.ExportName,
            Text = field != null ? GetText(field) : null,
            TextSize = field != null ? GetPixels(field.FontHeight) : null,
            TextColor = field != null ? GetTextColor(field) : null,
            TextAlign = field != null ? (field.Layout?.Align ?? GFX.TextAlign.Left).ToString().ToLowerInvariant() : null,
            TextWraps = field?.WordWrap,
            Outlines = character is GFX.DefineShape outlined ? ShapeReader.GetOutlines(outlined, textures) : null,
        };
    }

    private static double GetPixels(int units)
    {
        return (double)units / GameTags.PerPixel;
    }

    private static double[] GetMatrix(GFX.Matrix? matrix)
    {
        if (matrix == null)
        {
            return [1, 0, 0, 1, 0, 0];
        }
        (double scaleX, double skewY, double skewX, double scaleY) = GameTags.GetTurn(matrix);
        return [Round(scaleX), Round(skewY), Round(skewX), Round(scaleY), GetPixels(matrix.TranslateX), GetPixels(matrix.TranslateY)];
    }

    /// <summary>
    /// Null when it changes nothing.
    /// </summary>
    private static double[]? GetColorChange(GFX.ColorTransform? color)
    {
        const double AsItIs = 256;
        const double MostAdded = 255;

        if (color == null)
        {
            return null;
        }
        double[] multiplied = color.HasMult ? [color.RedMult / AsItIs, color.GreenMult / AsItIs, color.BlueMult / AsItIs, color.AlphaMult / AsItIs] : [1, 1, 1, 1];
        double[] added = color.HasAdd ? [color.RedAdd / MostAdded, color.GreenAdd / MostAdded, color.BlueAdd / MostAdded, color.AlphaAdd / MostAdded] : [0, 0, 0, 0];
        if (multiplied.All(value => value == 1) && added.All(value => value == 0))
        {
            return null;
        }
        return [.. multiplied.Concat(added).Select(Round)];
    }

    private static double Round(double value)
    {
        return Math.Round(value, 5);
    }

    /// <summary>
    /// Some of the game's texts are written as a bit of a page: only the letters count.
    /// </summary>
    private static string GetText(GFX.DefineEditText field)
    {
        string text = field.InitialText ?? "";
        return field.Html ? WebUtility.HtmlDecode(TagPattern().Replace(text, "")) : text;
    }

    private static string GetTextColor(GFX.DefineEditText field)
    {
        Match written = ColorPattern().Match(field.Html ? field.InitialText ?? "" : "");
        if (written.Success)
        {
            return $"#{written.Groups[1].Value.ToUpper(CultureInfo.InvariantCulture)}FF";
        }
        Color color = field.TextColor ?? Color.White;
        return $"#{color.R:X2}{color.G:X2}{color.B:X2}{color.A:X2}";
    }

    [GeneratedRegex("<[^>]*>")]
    private static partial Regex TagPattern();

    [GeneratedRegex("color=\"#([0-9a-fA-F]{6})\"")]
    private static partial Regex ColorPattern();
}
