using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using SkiaSharp;

namespace Nightclash.Tools.GameData;

internal static class MenuArtworkPatch
{
    private const int DefineBitsLossless2 = 36;
    private const int DefineExternalImage2 = 1009;

    public static void Apply(string repoRoot, string unpackedDir, string targetPath)
    {
        var resources = Path.Combine(repoRoot, "Source", "Nightclash.Tools", "Resources", "Nightclash");
        var menuOut = Directory.CreateDirectory(Path.Combine(targetPath, "menu")).FullName;
        // A screen that a UI file also changed (UiFiles) keeps those changes.
        string GetMenuIn(string movie) => File.Exists(Path.Combine(menuOut, movie)) ? menuOut : Path.Combine(unpackedDir, "menu");
        // The title movie places the bitmap at stage X=186 and half scale.
        // Align the artwork with the menu's stage center (960): (960 - 186) * 2.
        const string TitleMovie = "05_001_title_logo.gfx";
        ReplaceImages(GetMenuIn(TitleMovie), menuOut, TitleMovie, new Dictionary<string, string>
        {
            ["MENU_TitleScene"] = Path.Combine(resources, "Mainmenu", "mainmenu.png"),
        }, fitArtwork: true, centerX: 1548);

        // Load_00 is the background glow. The movie animates the four poses and two particles separately.
        var loadingFrames = new Dictionary<string, string>();
        for (int frame = 1; frame <= 6; frame++)
        {
            string name = $"MENU_In_Load_{frame:D2}";
            loadingFrames.Add(name, Path.Combine(resources, "Loading", name + ".png"));
        }

        const string LoadingMovie = "02_904_nowloading3.gfx";
        ReplaceImages(GetMenuIn(LoadingMovie), menuOut, LoadingMovie, loadingFrames, fitArtwork: false);
    }

    private static SKRectI FindArtworkBounds(SKBitmap artwork)
    {
        int left = artwork.Width, top = artwork.Height, right = 0, bottom = 0;
        for (int y = 0; y < artwork.Height; y++)
        {
            for (int x = 0; x < artwork.Width; x++)
            {
                if (artwork.GetPixel(x, y).Alpha == 0)
                    continue;

                left = Math.Min(left, x);
                top = Math.Min(top, y);
                right = Math.Max(right, x + 1);
                bottom = Math.Max(bottom, y + 1);
            }
        }

        if (left >= right || top >= bottom)
            throw new InvalidDataException("The menu artwork is fully transparent.");

        return new SKRectI(left, top, right, bottom);
    }

    private static void ReplaceImages(string menuIn, string menuOut, string movieName,
        IReadOnlyDictionary<string, string> replacements, bool fitArtwork, float? centerX = null)
    {
        byte[] movie = File.ReadAllBytes(Path.Combine(menuIn, movieName));
        if (movie.Length < 13 || !movie.AsSpan(0, 3).SequenceEqual("GFX"u8)
            || BinaryPrimitives.ReadUInt32LittleEndian(movie.AsSpan(4)) != movie.Length)
            throw new InvalidDataException($"Expected an uncompressed GFx movie: {movieName}.");

        // The bit-packed stage rectangle is followed by the frame rate and frame count.
        int cursor = 8 + (5 + 4 * (movie[8] >> 3) + 7) / 8 + 4;
        using var output = new MemoryStream();
        using var writer = new BinaryWriter(output);
        writer.Write(movie.AsSpan(0, cursor));
        var replaced = new HashSet<string>(StringComparer.Ordinal);
        while (cursor < movie.Length)
        {
            int start = cursor;
            ushort header = BinaryPrimitives.ReadUInt16LittleEndian(movie.AsSpan(cursor));
            cursor += 2;
            int length = header & 63;
            if (length == 63)
            {
                length = BinaryPrimitives.ReadInt32LittleEndian(movie.AsSpan(cursor));
                cursor += 4;
            }

            var body = movie.AsSpan(cursor, length);
            cursor += length;
            if ((header >> 6) != DefineExternalImage2 || body.Length < 11 || body[10] > body.Length - 11)
            {
                writer.Write(movie.AsSpan(start, cursor - start));
                continue;
            }

            string imageName = Encoding.ASCII.GetString(body.Slice(11, body[10]));
            if (!replacements.TryGetValue(imageName, out string? path))
            {
                writer.Write(movie.AsSpan(start, cursor - start));
                continue;
            }

            if (!replaced.Add(imageName) || BinaryPrimitives.ReadUInt32LittleEndian(body) > ushort.MaxValue)
                throw new InvalidDataException($"Unexpected image definition for {imageName} in {movieName}.");

            // Keep the character ID and bitmap dimensions so existing placements and animation still apply.
            ushort id = BinaryPrimitives.ReadUInt16LittleEndian(body);
            ushort width = BinaryPrimitives.ReadUInt16LittleEndian(body[6..]);
            ushort height = BinaryPrimitives.ReadUInt16LittleEndian(body[8..]);
            using var artwork = SKBitmap.Decode(path)
                ?? throw new InvalidDataException($"Cannot decode menu artwork: {path}.");
            if (!fitArtwork && (artwork.Width != width || artwork.Height != height))
                throw new InvalidDataException($"{imageName} must be {width} × {height} to align with the loading animation.");

            var source = fitArtwork ? FindArtworkBounds(artwork) : SKRectI.Create(width, height);
            WriteBitmap(writer, id, width, height, artwork, source, centerX ?? width / 2f);
        }

        if (replaced.Count != replacements.Count)
            throw new InvalidDataException($"Missing images in {movieName}: {string.Join(", ", replacements.Keys.Except(replaced))}.");

        output.Position = 4;
        writer.Write((uint)output.Length);
        File.WriteAllBytes(Path.Combine(menuOut, movieName), output.ToArray());
    }

    private static void WriteBitmap(BinaryWriter writer, ushort id, ushort width, ushort height,
        SKBitmap artwork, SKRectI source, float centerX)
    {
        using var bitmap = new SKBitmap(width, height, SKColorType.Bgra8888, SKAlphaType.Premul);
        using (var canvas = new SKCanvas(bitmap))
        using (var image = SKImage.FromBitmap(artwork))
        {
            canvas.Clear(SKColors.Transparent);
            float availableWidth = 2 * Math.Min(centerX, width - centerX);
            float scale = Math.Min(availableWidth / source.Width, (float)height / source.Height);
            float x = centerX - source.Width * scale / 2;
            float y = (height - source.Height * scale) / 2;
            var destination = SKRect.Create(x, y, source.Width * scale, source.Height * scale);
            var sampling = scale == 1 ? new SKSamplingOptions(SKFilterMode.Nearest)
                : new SKSamplingOptions(SKCubicResampler.Mitchell);
            canvas.DrawImage(image, source, destination, sampling);
        }

        using var compressed = new MemoryStream();
        using (var zlib = new ZLibStream(compressed, CompressionLevel.Optimal, leaveOpen: true))
        {
            var pixels = bitmap.GetPixelSpan();
            var row = new byte[width * 4];
            for (int y = 0; y < height; y++)
            {
                var bgra = pixels.Slice(y * bitmap.RowBytes, row.Length);
                for (int i = 0; i < row.Length; i += 4)
                {
                    row[i] = bgra[i + 3];
                    row[i + 1] = bgra[i + 2];
                    row[i + 2] = bgra[i + 1];
                    row[i + 3] = bgra[i];
                }
                zlib.Write(row);
            }
        }

        writer.Write((ushort)((DefineBitsLossless2 << 6) | 63));
        writer.Write(7 + (int)compressed.Length);
        writer.Write(id);
        writer.Write((byte)5); // 32-bit premultiplied ARGB.
        writer.Write(width);
        writer.Write(height);
        writer.Write(compressed.GetBuffer().AsSpan(0, (int)compressed.Length));
    }
}
