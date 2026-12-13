namespace Nightclash.Mod.Models;

/// <summary>
/// The whole loadouts.json: a format version and the saved slots by slot number (1 to 10). Empty slots are left out.
/// </summary>
public sealed record LoadoutFile(int Version, Dictionary<int, SavedEquipment> Slots)
{
    /// <summary>
    /// 2 = weapons keep their spells. Version 1 files have no spell fields.
    /// </summary>
    public const int CurrentVersion = 2;
}
