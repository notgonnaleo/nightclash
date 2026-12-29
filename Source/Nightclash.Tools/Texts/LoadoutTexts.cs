using Nightclash.Shared;
using Nightclash.Shared.ModFlags;
using Nightclash.Tools.GameData;

namespace Nightclash.Tools.Texts;

public static class LoadoutTexts
{
    public const int ChangeEquipment = 99101000;
    public const int Equip = 99101002;
    public const int Rename = 99101003;
    public const int EditEquipment = 99101004;
    public const int Delete = 99101005;
    public const int ConfirmReplace = 99101006;
    public const int ConfirmDelete = 99101007;
    public const int NewLoadout = 99101008;
    public const int DiscardEdits = 99101010;
    public const int ContinueEditing = 99101011;
    public const int KeepLoadout = 99101012;
    public const int RequestFailed = 99101009;

    public static readonly TextFilePatch Patch = new()
    {
        FmgName = "EventTextForTalk_dlc01",
        Entries = BuildEntries(),
    };

    static Dictionary<int, string> BuildEntries()
    {
        var texts = new Dictionary<int, string>
        {
            [ChangeEquipment] = "Edit current equipment",
            [Equip] = "Equip loadout",
            [Rename] = "Rename loadout",
            [EditEquipment] = "Edit equipment",
            [Delete] = "Delete loadout",
            [ConfirmReplace] = "Save changes",
            [ConfirmDelete] = "Delete permanently",
            [NewLoadout] = "Save as new loadout",
            [DiscardEdits] = "Discard changes",
            [ContinueEditing] = "Keep editing",
            [KeepLoadout] = "Keep loadout",
            [LoadoutMenuText.StartingWeaponsRowId] = LoadoutMenuText.StartingWeaponsLabel(selected: true),
            [RequestFailed] = "Could not complete the loadout request.",
        };

        for (int slot = 1; slot <= GameFlags.Loadout.SlotCount; slot++)
        {
            texts[LoadoutMenuText.FirstSavedSlotId + slot - 1] = LoadoutMenuText.SavedLabel(slot, LoadoutMenuText.EmptyName);
        }

        return texts;
    }
}
