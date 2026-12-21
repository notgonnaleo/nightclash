namespace Nightclash.Shared;

public static class LoadoutMenuText
{
    public const string SummaryField = "NightclashLoadoutSummary";
    public const int FirstSavedSlotId = 99101030;
    public const int MaxNameLength = 32;
    public const string EmptyName = "Create loadout";
    public const string DefaultName = "Saved loadout";
    public const int SavedLabelLength = 9 + MaxNameLength + 11;

    public static string SavedLabel(int slotNumber, string name, bool equipped = false) =>
        $"{SlotPrefix(slotNumber)}{name}{(equipped ? " · Equipped" : "")}".PadRight(SavedLabelLength);

    public static string SlotPrefix(int slotNumber) => $"{slotNumber:D2}   ·   ";

    // The table's "Arena loadout" row in an Arena or Free-for-All room: the mod writes the current choice into it.
    public const int ArenaRowId = 99101111;
    public const string ArenaRowPrefix = "Arena loadout: ";
    public const string StartingWeaponsName = "Starting weapons";
    public const int ArenaRowLength = 15 + 4 + MaxNameLength; // the prefix, "10. ", the name

    public static string ArenaRowLabel(string choice)
    {
        string label = $"{ArenaRowPrefix}{choice}";
        return label.Length > ArenaRowLength ? label[..ArenaRowLength] : label.PadRight(ArenaRowLength);
    }

    public static bool IsValidName(string name) =>
        !string.IsNullOrWhiteSpace(name) && name.Length <= MaxNameLength &&
        !name.Any(character => char.IsControl(character) || character is '<' or '>');
}
