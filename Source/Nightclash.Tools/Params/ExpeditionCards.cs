using Nightclash.Shared.ModFlags;
using Nightclash.Tools.GameData;
using Nightclash.Tools.Texts;

namespace Nightclash.Tools.Params;

/// <summary>
/// The expedition card list shows the three modes and the Experimental Arena card, all unlocked.
/// How the list is built (MEMORY_MAP §28): the rows at positions 0..9, then the Everdark rows of the current rotation, then
/// row 100; a row whose unlock flag is not 0 shows only while that flag is ON. Added row ids never show, so our cards
/// take over existing rows, and every other row points its unlock flag at a flag that is never ON.
/// The row id is still what the game starts: picking the Arena card starts row 8's expedition, and the mod takes it from there.
/// </summary>
public static class ExpeditionCards
{
    public const int ExperimentalArenaRow = GameFlags.ExpeditionCards.ExperimentalArenaRow; // regular expedition row, keeps the original default row hidden
    public const int ArenaRow = GameFlags.ExpeditionCards.ArenaRow; // vanilla: a Nightlord unlocked by flag 135
    public const int BattleRoyaleRow = 9; // vanilla: an empty placeholder (no name, flag 136), our Battle Royale card since UI-3
    public const int FreeForAllRow = 7; // vanilla: the final Nightlord, unlocked by flag 115

    /// <summary>
    /// The NightBossMenuParam row layout (68 bytes), field name -> offset. Names from the paramdef the old build used.
    /// </summary>
    static class Field
    {
        public const int Unknown0 = 0x00; // 1 on row 0 only (the card every save has): HYPOTHESIS "the default card"
        public const int ExpeditionNameId = 0x04;
        public const int BossIconId = 0x08;
        public const int UnlockEventFlag = 0x0C; // 0 = always shown
        public const int DefeatEventFlag = 0x10;
        public const int Unknown5 = 0x14;
        public const int BossNameId = 0x18;
        public const int DefeatedBossIconId = 0x1C;
        public const int SortId = 0x20; // display order, smallest first
        public const int DescriptionId = 0x24;
        public const int ExpeditionBackgroundId = 0x28;
        public const int EffectiveAffinity1 = 0x2C;
        public const int EffectiveAffinity2 = 0x30; // s16
        public const int Depth1ChanceWeight = 0x32; // s16, Depth2..5 follow every 2 bytes (The Deep of Night)
        public const int DepthChanceWeightCount = 5;
        public const int LargeBossIconId = 0x3C;
        public const int Unknown00 = 0x40;
    }

    // The Deep of Night card's look (row 100): no boss portrait, its own background. Our cards copy it.
    const int CardIcon = 41812;
    const int CardBackground = 40427;

    public static readonly RegulationPatch Patch = new()
    {
        Params = new() { ["NightBossMenuParam"] = Edit },
    };

    static void Edit(ParamTable table)
    {
        // The vanilla rows we take over must still be what we know (a game patch may move them).
        table.Expect(ExperimentalArenaRow, Field.ExpeditionNameId, 131056);
        table.Expect(FreeForAllRow, Field.ExpeditionNameId, 131057);
        table.Expect(ArenaRow, Field.ExpeditionNameId, 131058);
        table.Expect(BattleRoyaleRow, Field.ExpeditionNameId, 131059);

        foreach (int row in table.RowIds)
        {
            table.WriteInt32(row, Field.UnlockEventFlag, (int)GameFlags.ExpeditionCards.Hidden);
            table.WriteInt32(row, Field.Unknown0, 0);
        }

        WriteCard(table, ArenaRow, sortId: 1, CardTexts.ArenaName, CardTexts.ArenaDescription);
        WriteCard(table, BattleRoyaleRow, sortId: 2, CardTexts.BattleRoyaleName, CardTexts.BattleRoyaleDescription);
        WriteCard(table, FreeForAllRow, sortId: 3, CardTexts.FreeForAllName, CardTexts.FreeForAllDescription);

        WriteCard(table, ExperimentalArenaRow, sortId: 4, CardTexts.ExperimentalArenaName, CardTexts.ExperimentalArenaDescription);

        // Row 0 is hidden. Keep its default marker on the direct Arena card.
        table.WriteInt32(ArenaRow, Field.Unknown0, 1);
    }

    /// <summary>
    /// Writes every field, so the card never keeps anything of the Nightlord row it replaces.
    /// </summary>
    static void WriteCard(ParamTable table, int row, int sortId, int nameId, int descriptionId)
    {
        table.WriteInt32(row, Field.Unknown0, 0);
        table.WriteInt32(row, Field.ExpeditionNameId, nameId);
        table.WriteInt32(row, Field.BossIconId, CardIcon);
        table.WriteInt32(row, Field.UnlockEventFlag, 0);
        table.WriteInt32(row, Field.DefeatEventFlag, 0);
        table.WriteInt32(row, Field.Unknown5, -1);
        table.WriteInt32(row, Field.BossNameId, -1);
        table.WriteInt32(row, Field.DefeatedBossIconId, -1);
        table.WriteInt32(row, Field.SortId, sortId);
        table.WriteInt32(row, Field.DescriptionId, descriptionId);
        table.WriteInt32(row, Field.ExpeditionBackgroundId, CardBackground);
        table.WriteInt32(row, Field.EffectiveAffinity1, 0);
        table.WriteInt16(row, Field.EffectiveAffinity2, 0);
        for (int depth = 0; depth < Field.DepthChanceWeightCount; depth++)
            table.WriteInt16(row, Field.Depth1ChanceWeight + depth * 2, 0);
        table.WriteInt32(row, Field.LargeBossIconId, -1);
        table.WriteInt32(row, Field.Unknown00, 0);
    }
}
