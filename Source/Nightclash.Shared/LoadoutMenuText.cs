namespace Nightclash.Shared;

public static class LoadoutMenuText
{
    public const int FirstSavedSlotId = 99101030;
    public const int MaxNameLength = 32;
    public const int SavedLabelLength = 9 + MaxNameLength; // "Slot 10: " plus the name

    public static string SavedLabel(int slotNumber, string name) =>
        $"Slot {slotNumber}: {name}".PadRight(SavedLabelLength);
}
