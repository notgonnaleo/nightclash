using Nightclash.Tools.GameData;

namespace Nightclash.Tools.Params.Nightfarers;

/// <summary>
/// The Duchess's fixed values.
/// Her ultimate, Finale, hides her and the allies near her for 15 s, but in the normal game everyone still sees them at 35%.
/// Here a rival does not see them at all and cannot lock on to them. She and her allies keep the normal look (MEMORY_MAP §41).
/// </summary>
public static class DuchessParams
{
    public static readonly RegulationPatch Patch = new()
    {
        Params = new() { ["SpEffectParam"] = HideFromRivals },
    };

    /// <summary>
    /// Gives the ultimate's effect a second look, one of the game's own that only an enemy of the hidden character sees:
    /// nothing of the body, the weapons or the dust of the steps, and no lock-on. For an enemy it wins over the first look.
    /// </summary>
    private static void HideFromRivals(ParamTable table)
    {
        const int FinaleEffect = 703500;
        const int FirstLookField = 0x170; // vfxId
        const int SecondLookField = 0x18C; // vfxId1
        const int SeenByEveryone = 503500; // SpEffectVfxParam: 35% visible, lock-on allowed
        const int HiddenFromEnemies = 53805; // SpEffectVfxParam: 0% visible for enemies only, no lock-on
        const int None = -1;

        table.Expect(FinaleEffect, FirstLookField, SeenByEveryone);
        table.Expect(FinaleEffect, SecondLookField, None);
        table.WriteInt32(FinaleEffect, SecondLookField, HiddenFromEnemies);
    }
}
