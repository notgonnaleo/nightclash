using Nightclash.Shared;
using Nightclash.Tools.GameData;

namespace Nightclash.Tools.Texts;

/// <summary>
/// Placeholders for the mod's own menus: runs of '_' the mod writes a menu's title and rows over (see MenuTextIds).
/// The game looks the rows up in the talk texts and the title in the menu texts, so they are in two files.
/// </summary>
public static class MenuTexts
{
    static readonly string Placeholder = new('_', MenuTextIds.Units - 1);

    public static readonly TextFilePatch Rows = new()
    {
        FmgName = "EventTextForTalk_dlc01",
        Entries = Enumerable.Range(MenuTextIds.FirstRow, MenuTextIds.MaxRows).ToDictionary(id => id, _ => Placeholder),
    };

    public static readonly TextFilePatch Title = new()
    {
        FmgName = "CL_MenuText_dlc01",
        Entries = new() { [MenuTextIds.Title] = Placeholder },
    };
}
