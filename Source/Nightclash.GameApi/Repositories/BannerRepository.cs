using Nightclash.GameApi.Game;

namespace Nightclash.GameApi.Repositories;

/// <summary>
/// The game's banners (the big centre-screen texts such as "YOU DIED"): the rows of FeTextEffectParam. A banner is turned off by
/// making its row like row 0 (no style, no text, no sound), and back on by writing its own values again.
/// </summary>
public static class BannerRepository
{
    private const int NoneEffect = 0;
    private const int NoneText = -1;
    private const int NoneSound = -1;

    private static int bannerTableIndex = -1; // -1 = not found yet

    private static readonly Dictionary<uint, (int Effect, int TextId, int SoundId, int SecondTextId, int ThirdTextId)> VanillaRows = [];

    /// <summary>
    /// Turns one of the game's banners off or back on. False when the banner table or the row is not there.
    /// </summary>
    public static bool UpdateBannerShown(uint bannerRow, bool shown)
    {
        nint row = GetBannerRowAddress(bannerRow);
        if (row == 0)
            return false;

        if (shown)
        {
            if (VanillaRows.TryGetValue(bannerRow, out var vanilla))
            {
                GameMemory.Write(row + Offsets.BannerRow.Effect, vanilla.Effect);
                GameMemory.Write(row + Offsets.BannerRow.TextId, vanilla.TextId);
                GameMemory.Write(row + Offsets.BannerRow.SoundId, vanilla.SoundId);
                GameMemory.Write(row + Offsets.BannerRow.SecondTextId, vanilla.SecondTextId);
                GameMemory.Write(row + Offsets.BannerRow.ThirdTextId, vanilla.ThirdTextId);
            }
            return true;
        }

        WriteBannerRow(bannerRow, row, NoneEffect, NoneSound, NoneText, NoneText, NoneText);
        return true;
    }

    /// <summary>
    /// Makes one of the game's banners play another animation with another menu sound and other texts (up to three, one per part of the
    /// animation), until UpdateBannerShown(shown: true) brings its own back. False when the banner table or the row is not there.
    /// </summary>
    public static bool UpdateBanner(uint bannerRow, int style, int soundId, int textId, int secondTextId = NoneText, int thirdTextId = NoneText)
    {
        nint row = GetBannerRowAddress(bannerRow);
        if (row == 0)
        {
            return false;
        }

        WriteBannerRow(bannerRow, row, style, soundId, textId, secondTextId, thirdTextId);
        return true;
    }

    private static void WriteBannerRow(uint bannerRow, nint row, int style, int soundId, int textId, int secondTextId, int thirdTextId)
    {
        if (!VanillaRows.ContainsKey(bannerRow))
        {
            VanillaRows[bannerRow] = (GameMemory.Read<int>(row + Offsets.BannerRow.Effect), GameMemory.Read<int>(row + Offsets.BannerRow.TextId),
                GameMemory.Read<int>(row + Offsets.BannerRow.SoundId), GameMemory.Read<int>(row + Offsets.BannerRow.SecondTextId),
                GameMemory.Read<int>(row + Offsets.BannerRow.ThirdTextId));
        }
        GameMemory.Write(row + Offsets.BannerRow.Effect, style);
        GameMemory.Write(row + Offsets.BannerRow.TextId, textId);
        GameMemory.Write(row + Offsets.BannerRow.SoundId, soundId);
        GameMemory.Write(row + Offsets.BannerRow.SecondTextId, secondTextId);
        GameMemory.Write(row + Offsets.BannerRow.ThirdTextId, thirdTextId);
    }

    /// <summary>
    /// Where a banner row is, 0 when the table is not loaded or has no such row. The table is the one whose "VICTORY" row (4000)
    /// plays banner 4000 with text 336400 (game 1.03.3).
    /// </summary>
    private static nint GetBannerRowAddress(uint bannerRow)
    {
        const uint KnownRow = 4000;
        const int KnownRowText = 336400;

        if (bannerTableIndex < 0)
        {
            bannerTableIndex = ParamRepository.FindParamIndex(KnownRow,
                row => GameMemory.Read<int>(row + Offsets.BannerRow.Effect) == (int)KnownRow && GameMemory.Read<int>(row + Offsets.BannerRow.TextId) == KnownRowText);
        }
        return bannerTableIndex < 0 ? 0 : ParamRepository.GetRowAddress(bannerTableIndex, bannerRow);
    }
}
