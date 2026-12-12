using Nightclash.Shared;
using Nightclash.Tools.GameData;
using Nightclash.Tools.Texts;
using Flags = Nightclash.Shared.ModFlags.GameFlags.Loadout;

namespace Nightclash.Tools.Dialogues;

/// <summary>
/// Adds "Save loadout" / "Load loadout" with ten slots to the Sparring Equipment interaction in the Roundtable's Sparring Grounds
/// (talk script t607001000). The stock "Change sparring equipment" stays the first choice and works as before.
///
/// The script is written in esdtool's text form: functions named t607001000_x&lt;number&gt; are state machines, `assert X`
/// waits until X is true, `return 0` ends the machine. The dialogue and the mod talk through flags (GameFlags.Loadout):
/// the dialogue turns a request flag ON and waits up to 15 s for the mod's answer (RequestSucceeded / RequestFailed).
/// </summary>
public static class LoadoutDialogue
{
    const string Script = "t607001000";

    // Our machine numbers (the stock script uses x0..x3).
    const int StockEquipmentMenu = 903; // the stock x3, renamed: it opens the game's own equipment menu
    const int SaveMenu = 901;
    const int LoadMenu = 902;
    const int EmptyMessage = 912, FailedMessage = 914;
    const int NoSavedLoadoutsMessage = 915;
    const int FirstSaveSlot = 920; // 920..929: save into slot 1..10
    const int FirstLoadSlot = 940; // 940..949: load slot 1..10

    internal const string OpenSideMenu = "ShowShopMessageAlt(TalkOptionsType.Regular, True)";
    internal static readonly string MarkCustomSideMenu = $"SetEventFlag({Flags.CustomSideMenu}, FlagState.On)";
    internal static readonly string ClearCustomSideMenu = $"SetEventFlag({Flags.CustomSideMenu}, FlagState.Off)";
    internal const string WaitSideMenuClosed =
        "assert not (CheckSpecificPersonMenuIsOpen(1, 0) and not CheckSpecificPersonGenericDialogIsOpen(0))";

    public static readonly TalkFilePatch Patch = new()
    {
        BundlePath = "script/talk/m10_00_00_00.talkesdbnd.dcx",
        OriginalSha256 = "43D5005F1934A37121CA2589C58684E73964F2440B1D13BB79443AC689796CD1",
        ScriptName = Script,
        Patch = AddLoadoutMenu,
    };

    static string AddLoadoutMenu(string source)
    {
        source = source.Replace("\r\n", "\n");
        if (CountOf(source, $"def {Script}_x3():") != 1 || !source.Contains("OpenSparringEquipmentMenu()"))
            throw new InvalidDataException($"{Script}: not the expected Sparring Equipment script");
        if (source.Contains($"def {Script}_x9"))
            throw new InvalidDataException($"{Script}: our machines are already there (patched twice?)");

        // The stock x2 keeps calling x3 (with its distance and death checks): x3 becomes our top menu, the stock one moves to 903.
        source = source.Replace($"def {Script}_x3():", $"def {Script}_x{StockEquipmentMenu}():");

        return ClearTitleOnClose(source) + LoadoutMachines(3);
    }

    internal static string ClearTitleOnClose(string source) =>
        source.Replace("    ForceCloseMenu()", $"    {ClearCustomSideMenu}\n    ForceCloseMenu()", StringComparison.Ordinal);

    internal static string ForRoundtable(string script, int menu)
    {
        string equipment = Machine(StockEquipmentMenu,
        [
            "OpenSparringEquipmentMenu()",
            "assert not (CheckSpecificPersonMenuIsOpen(40, 0) and not CheckSpecificPersonGenericDialogIsOpen(0))",
            "return 0",
        ]);
        return (LoadoutMachines(menu) + equipment)
            .Replace(Script + "_x", script + "_x", StringComparison.Ordinal);
    }

    static string LoadoutMachines(int menu)
    {
        string source = Machine(menu, ["while True:", .. Indent(TopMenu())]);
        source += Machine(SaveMenu, ["while True:", .. Indent(SlotMenu(save: true))]);
        source += Machine(LoadMenu, SlotMenu(save: false));

        for (int slot = 0; slot < Flags.SlotCount; slot++)
        {
            source += Machine(FirstSaveSlot + slot, Request(Flags.FirstSaveRequest + (uint)slot));
            source += Machine(FirstLoadSlot + slot, Request(Flags.FirstLoadRequest + (uint)slot));
        }

        source += Machine(EmptyMessage, Message(LoadoutTexts.SlotEmpty));
        source += Machine(FailedMessage, Message(LoadoutTexts.RequestFailed));
        source += Machine(NoSavedLoadoutsMessage, Message(LoadoutTexts.NoSavedLoadouts));
        return source;
    }

    // Save and Load show only while the mod says it is ready.
    static List<string> TopMenu() =>
    [
        .. ChoicesMenu(
        [
            $"AddTalkListDataAlt(1, {LoadoutTexts.ChangeEquipment}, -1, 1, False)",
            $"AddTalkListDataAltIf(GetEventFlag({Flags.MenuReady}), 2, {LoadoutTexts.SaveLoadout}, -1, 2, False)",
            $"AddTalkListDataAltIf(GetEventFlag({Flags.MenuReady}), 3, {LoadoutTexts.LoadLoadout}, -1, 3, False)",
        ]),
        "if GetTalkListEntryResult() == 1:",
        $"    assert {Script}_x{StockEquipmentMenu}()",
        "elif GetTalkListEntryResult() == 2:",
        $"    assert {Script}_x{SaveMenu}()",
        "elif GetTalkListEntryResult() == 3:",
        $"    assert {Script}_x{LoadMenu}()",
        "else:",
        "    return 0",
    ];

    // Save lists all slots. Load lists saved slots.
    static List<string> SlotMenu(bool save)
    {
        List<string> lines =
        [
            $"SetEventFlag({Flags.RefreshRequested}, FlagState.On)",
            $"assert not GetEventFlag({Flags.RefreshRequested}) or GetCurrentStateElapsedTime() > 3",
            $"if GetEventFlag({Flags.RefreshRequested}):",
            "    return 0",
            "else:",
            "    pass",
        ];

        if (!save)
        {
            string anyOccupied = string.Join(" or ", Enumerable.Range(0, Flags.SlotCount)
                .Select(slot => $"GetEventFlag({Flags.FirstOccupiedSlot + (uint)slot})"));
            lines.AddRange(
            [
                $"if not ({anyOccupied}):",
                $"    assert {Script}_x{NoSavedLoadoutsMessage}()",
                "    return 0",
                "else:",
                "    pass",
            ]);
        }

        List<string> choices = [];
        for (int slot = 0; slot < Flags.SlotCount; slot++)
        {
            uint occupied = Flags.FirstOccupiedSlot + (uint)slot;
            if (save)
                choices.Add($"AddTalkListDataAltIf(not GetEventFlag({occupied}), {slot + 1}, {LoadoutTexts.FirstEmptySlotText + slot}, -1, {slot + 1}, False)");
            choices.Add($"AddTalkListDataAltIf(GetEventFlag({occupied}), {slot + 1}, {LoadoutMenuText.FirstSavedSlotId + slot}, -1, {slot + 1}, False)");
        }
        lines.AddRange(ChoicesMenu(choices));

        for (int slot = 0; slot < Flags.SlotCount; slot++)
        {
            uint occupied = Flags.FirstOccupiedSlot + (uint)slot;
            lines.Add($"{(slot == 0 ? "if" : "elif")} GetTalkListEntryResult() == {slot + 1}:");

            List<string> branch = save
                // Leaving overwrite confirmation reopens the save slots.
                ? [
                    $"if GetEventFlag({occupied}):",
                    .. Indent(ChoicesMenu(
                    [
                        $"AddTalkListDataAlt(1, {LoadoutTexts.Overwrite}, -1, 1, False)",
                    ])),
                    "    if GetTalkListEntryResult() != 1:",
                    "        continue",
                    "    else:",
                    "        pass",
                    "else:",
                    "    pass",
                ]
                // Loading an empty slot says so and stops.
                : [
                    $"if not GetEventFlag({occupied}):",
                    $"    assert {Script}_x{EmptyMessage}()",
                    "    return 0",
                    "else:",
                    "    pass",
                ];
            // Each slot has its own machine with no arguments, so esdtool never has to work out arithmetic on arguments.
            branch.Add($"assert {Script}_x{(save ? FirstSaveSlot : FirstLoadSlot) + slot}()");
            lines.AddRange(Indent(branch));
        }

        lines.AddRange(["else:", "    pass", "return 0"]);
        return lines;
    }

    // Wait up to 15 s for the mod. It shows the success toast after completing the request.
    static List<string> Request(uint requestFlag) =>
    [
        $"SetEventFlag({Flags.RequestSucceeded}, FlagState.Off)",
        $"SetEventFlag({Flags.RequestFailed}, FlagState.Off)",
        $"SetEventFlag({requestFlag}, FlagState.On)",
        $"assert GetEventFlag({Flags.RequestSucceeded}) or GetEventFlag({Flags.RequestFailed}) or GetCurrentStateElapsedTime() > 15",
        $"if GetEventFlag({Flags.RequestSucceeded}):",
        "    pass",
        "else:",
        $"    SetEventFlag({requestFlag}, FlagState.Off)",
        $"    assert {Script}_x{FailedMessage}()",
        "return 0",
    ];

    // A message box at the bottom of the screen, closed by the player.
    static List<string> Message(int textId) =>
    [
        $"OpenGenericDialog(DialogBoxType.CenterBottom1, {textId}, DialogResult.Left, DialogBoxStyle.OrnateNoOptions, 1)",
        "assert not CheckSpecificPersonGenericDialogIsOpen(0)",
        "return 0",
    ];

    // Wait for a selection or the side menu's native Go Back action.
    static List<string> ChoicesMenu(List<string> entries) =>
        ["ClearPreviousMenuSelection()", "ClearTalkListData()", .. entries,
            MarkCustomSideMenu, OpenSideMenu, WaitSideMenuClosed, ClearCustomSideMenu];

    // A machine (function) with these lines as its body.
    static string Machine(int number, List<string> body) =>
        $"\ndef {Script}_x{number}():\n" + string.Join("\n", Indent(body)) + "\n";

    static List<string> Indent(List<string> lines) => lines.Select(line => line.Length == 0 ? "" : "    " + line).ToList();

    static int CountOf(string text, string part) => text.Split(part).Length - 1;
}
