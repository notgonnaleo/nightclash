using Nightclash.Tools.GameData;

namespace Nightclash.Tools.Texts;

/// <summary>
/// Placeholders for the mod's own toasts (the messages at the bottom right): the mod writes a line over one of these texts in
/// the game's memory, then shows the toast. Long runs of '_' so any line fits; one per toast that can be on screen at once.
/// The ids must match ToastRepository in Nightclash.GameApi.
/// </summary>
public static class ToastTexts
{
    public const int FirstId = 99100110;
    public const int Count = 8;

    /// <summary>
    /// UTF-16 units of a placeholder, the terminator included.
    /// </summary>
    public const int Units = 120;

    public static readonly TextFilePatch Patch = new()
    {
        FmgName = "CL_MenuText_dlc01",
        Entries = Enumerable.Range(FirstId, Count).ToDictionary(id => id, _ => new string('_', Units - 1)),
    };
}
