namespace Nightclash.Shared;

public static class LoadoutMenuText
{
    public const string SummaryField = "NightclashLoadoutSummary";
    public const int FirstSavedSlotId = 99101030;
    public const int MaxNameLength = 32;
    public const string EmptyName = "Create loadout";
    public const string DefaultName = "Saved loadout";
    public const string SelectedMark = " · Selected"; // the loadout an Arena or Free-for-All match gives
    public const int SavedLabelLength = 9 + MaxNameLength + 11;

    public static string SavedLabel(int slotNumber, string name, bool selected = false) =>
        $"{SlotPrefix(slotNumber)}{name}{(selected ? SelectedMark : "")}".PadRight(SavedLabelLength);

    public static string SlotPrefix(int slotNumber) => $"{slotNumber:D2}   ·   ";

    // The table's "Loadouts" row: the mod writes the current choice into it.
    public const int TableRowId = 99101111;
    public const string TableRowPrefix = "Loadouts: ";
    public const int TableRowLength = 10 + 4 + MaxNameLength; // the prefix, "10. ", the name

    public static string TableRowLabel(string choice)
    {
        string label = $"{TableRowPrefix}{choice}";
        return label.Length > TableRowLength ? label[..TableRowLength] : label.PadRight(TableRowLength);
    }

    // The row of the loadout menu for a match with no saved loadout.
    public const int StartingWeaponsRowId = 99101112;
    public const string StartingWeaponsName = "Starting weapons";
    public const int StartingWeaponsRowLength = 16 + 11; // the name, the mark

    public static string StartingWeaponsLabel(bool selected) =>
        $"{StartingWeaponsName}{(selected ? SelectedMark : "")}".PadRight(StartingWeaponsRowLength);

    public static bool IsValidName(string name) =>
        !string.IsNullOrWhiteSpace(name) && name.Length <= MaxNameLength &&
        !name.Any(character => char.IsControl(character) || character is '<' or '>');
}
