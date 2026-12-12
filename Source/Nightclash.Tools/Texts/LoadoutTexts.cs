using Nightclash.Shared;
using Nightclash.Shared.ModFlags;
using Nightclash.Tools.GameData;

namespace Nightclash.Tools.Texts;

/// <summary>
/// The texts of the saved-loadout menu at the Sparring Equipment. The dialogue shows them by id (its first text is
/// 99101000), so these ids must match the ones the dialogue uses.
/// Our text ids live in 99100000..99199999, a range the game does not use.
/// </summary>
public static class LoadoutTexts
{
    // The ids the dialogue (Dialogues/LoadoutDialogue.cs) shows.
    public const int ChangeEquipment = 99101000;
    public const int SaveLoadout = 99101001;
    public const int LoadLoadout = 99101002;
    public const int Overwrite = 99101004;
    public const int SlotEmpty = 99101007;
    public const int RequestFailed = 99101009;
    public const int NoSavedLoadouts = 99101011;
    public const int FirstEmptySlotText = 99101020; // "Slot 1: Empty" .. "Slot 10: Empty"

    public static readonly TextFilePatch Patch = new()
    {
        FmgName = "EventTextForTalk_dlc01",
        Entries = BuildEntries(),
    };

    static Dictionary<int, string> BuildEntries()
    {
        var texts = new Dictionary<int, string>
        {
            [ChangeEquipment] = "Change current equipment",
            [SaveLoadout] = "Save loadout",
            [LoadLoadout] = "Load loadout",
            [Overwrite] = "Overwrite this saved loadout",
            [SlotEmpty] = "This loadout slot is empty.",
            // 99101008 does not exist so we skip it.
            [RequestFailed] = "Could not complete the loadout request. Try again when matchmaking is idle.",
            [NoSavedLoadouts] = "There are no saved loadouts.",
        };

        for (int slot = 1; slot <= GameFlags.Loadout.SlotCount; slot++)
        {
            texts[FirstEmptySlotText + slot - 1] = $"Slot {slot}: Empty";
            texts[LoadoutMenuText.FirstSavedSlotId + slot - 1] = LoadoutMenuText.SavedLabel(slot, "Saved");
        }

        return texts;
    }
}
