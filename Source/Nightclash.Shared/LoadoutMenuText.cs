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

    public static bool IsValidName(string name) =>
        !string.IsNullOrWhiteSpace(name) && name.Length <= MaxNameLength &&
        !name.Any(character => char.IsControl(character) || character is '<' or '>');
}
