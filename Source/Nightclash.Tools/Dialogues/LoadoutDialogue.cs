using Nightclash.Tools.GameData;
using Nightclash.Tools.Texts;
using Flags = Nightclash.Shared.ModFlags.GameFlags.Loadout;

namespace Nightclash.Tools.Dialogues;

public static class LoadoutDialogue
{
    const string Script = "t607001000";
    const int StockEquipmentMenu = 903;
    const int FirstDetails = 920;
    const int CreateMenu = 905;
    const int FirstEdit = 940;

    // The game shows the rows by their number: these come after the saved loadouts, in this order.
    const int StartingWeaponsChoice = Flags.SlotCount + 1;
    const int CreateChoice = Flags.SlotCount + 2;
    const int CurrentEquipmentChoice = Flags.SlotCount + 3;

    internal const string OpenSideMenu = "ShowShopMessageAlt(TalkOptionsType.Regular, True)";
    internal static readonly string MarkCustomSideMenu = Set(Flags.CustomSideMenu, true);
    internal static readonly string ClearCustomSideMenu = Set(Flags.CustomSideMenu, false);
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
        string stock = $"def {Script}_x3():";
        if (source.Split(stock).Length != 2 || !source.Contains("OpenSparringEquipmentMenu()") ||
            source.Contains($"def {Script}_x9"))
            throw new InvalidDataException($"{Script}: not the expected Sparring Equipment script");

        return ClearTitleOnClose(source.Replace(stock, $"def {Script}_x{StockEquipmentMenu}():")) + LoadoutMachines(3);
    }

    internal static string ClearTitleOnClose(string source) =>
        source.Replace("    ForceCloseMenu()",
            $"    {Set(Flags.NameRequestActive, false)}\n    {Set(Flags.LibrarySideMenu, false)}\n    {Set(Flags.ReviewSideMenu, false)}\n    {ClearCustomSideMenu}\n    ForceCloseMenu()",
            StringComparison.Ordinal);

    internal static string ForRoundtable(string script, int menu)
    {
        string equipment = Machine(StockEquipmentMenu,
        [
            "OpenSparringEquipmentMenu()",
            "assert not (CheckSpecificPersonMenuIsOpen(40, 0) and not CheckSpecificPersonGenericDialogIsOpen(0))",
            "return 0",
        ]);
        return (LoadoutMachines(menu) + equipment).Replace(Script + "_x", script + "_x", StringComparison.Ordinal);
    }

    static string LoadoutMachines(int menu)
    {
        string source = "";
        var rows = new List<string>();
        var create = new List<string>();
        var emptySlots = new List<string>();
        for (int slot = 0; slot < Flags.SlotCount; slot++)
        {
            string occupied = Flag(Flags.FirstOccupiedSlot + (uint)slot);
            rows.Add(Choice(slot + 1, Nightclash.Shared.LoadoutMenuText.FirstSavedSlotId + slot, occupied));
            emptySlots.Add($"not {occupied}");
            create.Add($"{(slot == 0 ? "if" : "elif")} not {occupied}:");
            create.AddRange(Indent(Request(Flags.FirstCreateRequest + (uint)slot, naming: true)));
            create.Add($"    if {Flag(Flags.RequestSucceeded)}:");
            create.Add($"        assert {Script}_x{FirstDetails + slot}()");
            create.Add("    else:");
            create.Add("        pass");
        }
        create.AddRange(["else:", "    pass", "return 0"]);
        source += Machine(CreateMenu, create);

        rows.Add(Choice(StartingWeaponsChoice, Nightclash.Shared.LoadoutMenuText.StartingWeaponsRowId, Flag(Flags.MenuReady)));
        rows.Add(Choice(CreateChoice, LoadoutTexts.NewLoadout,
            $"{Flag(Flags.MenuReady)} and ({string.Join(" or ", emptySlots)})"));
        rows.Add(Choice(CurrentEquipmentChoice, LoadoutTexts.ChangeEquipment));
        List<string> library = Choices(rows, library: true);
        library.Add($"if GetTalkListEntryResult() == {CreateChoice}:");
        library.Add($"    assert {Script}_x{CreateMenu}()");
        library.Add($"elif GetTalkListEntryResult() == {CurrentEquipmentChoice}:");
        library.Add($"    assert {Script}_x{StockEquipmentMenu}()");
        library.Add($"elif GetTalkListEntryResult() == {StartingWeaponsChoice}:");
        library.AddRange(Indent(Request(Flags.StartingWeaponsRequest)));
        for (int slot = 0; slot < Flags.SlotCount; slot++)
        {
            library.Add($"elif GetTalkListEntryResult() == {slot + 1}:");
            library.Add($"    assert {Script}_x{FirstDetails + slot}()");
            source += Machine(FirstDetails + slot, ["while True:", .. Indent(SlotDetails((uint)slot))]);
            source += Machine(FirstEdit + slot, EditEquipment((uint)slot));
        }
        library.AddRange(["else:", "    return 0"]);
        return source + Machine(menu, ["while True:", .. Indent(library)]);
    }

    static List<string> SlotDetails(uint slot) =>
    [
        .. Choices(
        [
            Choice(1, LoadoutTexts.Equip, $"not {Flag(Flags.FirstEquippedSlot + slot)}"),
            Choice(2, LoadoutTexts.EditEquipment),
            Choice(3, LoadoutTexts.Rename),
            Choice(4, LoadoutTexts.Delete),
        ], library: true, detailSlot: slot),
        "if GetTalkListEntryResult() == 1:",
        .. Indent(Request(Flags.FirstLoadRequest + slot)),
        "elif GetTalkListEntryResult() == 2:",
        $"    assert {Script}_x{FirstEdit + slot}()",
        "elif GetTalkListEntryResult() == 3:",
        .. Indent(Request(Flags.FirstRenameRequest + slot, naming: true)),
        "elif GetTalkListEntryResult() == 4:",
        .. Indent(Choices(
        [
            Choice(1, LoadoutTexts.KeepLoadout),
            Choice(2, LoadoutTexts.ConfirmDelete),
        ], library: true, detailSlot: slot)),
        "    if GetTalkListEntryResult() == 2:",
        .. Indent(Indent(Request(Flags.FirstDeleteRequest + slot))),
        $"        if {Flag(Flags.RequestSucceeded)}:",
        "            return 0",
        "        else:",
        "            pass",
        "    else:",
        "        pass",
        "else:",
        "    return 0",
    ];

    static List<string> EditEquipment(uint slot) =>
    [
        .. Request(Flags.FirstLoadRequest + slot),
        $"if not {Flag(Flags.RequestSucceeded)}:",
        "    return 0",
        "else:",
        "    pass",
        "while True:",
        .. Indent(
        [
            $"assert {Script}_x{StockEquipmentMenu}()",
            .. Request(Flags.FirstReviewRequest + slot),
            $"if not {Flag(Flags.RequestSucceeded)} or not {Flag(Flags.EditHasChanges)}:",
            "    return 0",
            "else:",
            "    pass",
            .. Choices(
            [
                Choice(1, LoadoutTexts.ConfirmReplace),
                Choice(2, LoadoutTexts.ContinueEditing),
                Choice(3, LoadoutTexts.DiscardEdits),
            ], library: true, detailSlot: slot, review: true),
            "if GetTalkListEntryResult() == 1:",
            .. Indent(Request(Flags.FirstSaveRequest + slot)),
            $"    if {Flag(Flags.RequestSucceeded)}:",
            "        return 0",
            "    else:",
            "        pass",
            "elif GetTalkListEntryResult() == 3:",
            .. Indent(Request(Flags.FirstLoadRequest + slot)),
            $"    if {Flag(Flags.RequestSucceeded)}:",
            "        return 0",
            "    else:",
            "        pass",
            "else:",
            "    pass",
        ]),
    ];

    static List<string> Request(uint request, bool naming = false) =>
    [
        Set(Flags.RequestSucceeded, false),
        Set(Flags.RequestFailed, false),
        Set(Flags.RequestCancelled, false),
        .. (naming ? new[] { Set(Flags.NameRequestActive, true) } : []),
        Set(request, true),
        $"assert {Flag(Flags.RequestSucceeded)} or {Flag(Flags.RequestFailed)} or {Flag(Flags.RequestCancelled)} or GetCurrentStateElapsedTime() > {(naming ? 125 : 15)}",
        Set(request, false),
        .. (naming ? new[] { Set(Flags.NameRequestActive, false) } : []),
        $"if {Flag(Flags.RequestSucceeded)} or {Flag(Flags.RequestCancelled)}:",
        "    pass",
        "else:",
        $"    OpenGenericDialog(DialogBoxType.CenterBottom1, {LoadoutTexts.RequestFailed}, DialogResult.Left, DialogBoxStyle.OrnateNoOptions, 1)",
        "    assert not CheckSpecificPersonGenericDialogIsOpen(0)",
    ];

    static string Choice(int index, int text, string? condition = null) => condition is null
        ? $"AddTalkListDataAlt({index}, {text}, -1, {index}, False)"
        : $"AddTalkListDataAltIf({condition}, {index}, {text}, -1, {index}, False)";

    static List<string> Choices(List<string> entries, bool library = false, uint? detailSlot = null, bool review = false) =>
    [
        "ClearPreviousMenuSelection()", "ClearTalkListData()", .. entries,
        Set(Flags.LibrarySideMenu, library), Set(Flags.ReviewSideMenu, review),
        .. (library ? Enumerable.Range(0, Flags.SlotCount)
            .Select(slot => Set(Flags.FirstDetailTitle + (uint)slot, (uint)slot == detailSlot)) : []),
        MarkCustomSideMenu, OpenSideMenu, WaitSideMenuClosed,
        Set(Flags.LibrarySideMenu, false), Set(Flags.ReviewSideMenu, false), ClearCustomSideMenu,
    ];

    static string Flag(uint flag) => $"GetEventFlag({flag})";
    static string Set(uint flag, bool enabled) => $"SetEventFlag({flag}, FlagState.{(enabled ? "On" : "Off")})";
    static string Machine(int number, List<string> body) =>
        $"\ndef {Script}_x{number}():\n" + string.Join("\n", Indent(body)) + "\n";
    static List<string> Indent(List<string> lines) => lines.Select(line => "    " + line).ToList();
}
