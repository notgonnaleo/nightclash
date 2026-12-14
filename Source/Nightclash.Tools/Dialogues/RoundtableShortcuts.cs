using Nightclash.Tools.GameData;
using Flags = Nightclash.Shared.ModFlags.GameFlags.CustomMatch;

namespace Nightclash.Tools.Dialogues;

internal static class RoundtableShortcuts
{
    const int Expedition = 99101100;
    const int Character = 99101101;
    const int Relics = 99101102;
    const int Armory = 99101103;
    const int CustomMatches = 99101104;

    public static readonly TextFilePatch Texts = new()
    {
        FmgName = "EventTextForTalk_dlc01",
        Entries = new()
        {
            [Expedition] = "Commence expedition",
            [Character] = "Change character",
            [Relics] = "Relic Rites",
            [Armory] = "Armory",
            [CustomMatches] = "Custom Matches",
        },
    };

    public static readonly TalkFilePatch Talk = new()
    {
        BundlePath = LoadoutDialogue.Patch.BundlePath,
        OriginalSha256 = LoadoutDialogue.Patch.OriginalSha256,
        ScriptName = "t600001000",
        Patch = AddShortcuts,
    };

    static string AddShortcuts(string source)
    {
        const string stockCall = "call = t600001000_x4()";
        if (source.Split(stockCall).Length != 2 || source.Contains("def t600001000_x900("))
            throw new InvalidDataException("The Roundtable expedition script differs from the expected version.");

        // A story-triggered expedition request still opens the matching menu directly. While a menu of the mod is open the table
        // does nothing: its confirm button is the table's own button too.
        return LoadoutDialogue.ClearTitleOnClose(source.Replace(stockCall, "call = t600001000_x900(flag1)")) + "\n" + $$"""
            def t600001000_x900(flag1=_):
                if GetEventFlag({{Flags.MenuOpen}}):
                    return 0
                elif GetEventFlag(flag1):
                    assert t600001000_x4()
                else:
                    assert t600001000_x950()
                return 0

            def t600001000_x950():
                while True:
                    ClearPreviousMenuSelection()
                    ClearTalkListData()
                    AddTalkListDataAlt(1, {{Expedition}}, -1, 1, False)
                    AddTalkListDataAlt(2, {{Character}}, -1, 2, False)
                    AddTalkListDataAlt(3, {{Relics}}, -1, 3, False)
                    AddTalkListDataAlt(4, {{Armory}}, -1, 4, False)
                    AddTalkListDataAlt(5, {{CustomMatches}}, -1, 5, False)
                    {{LoadoutDialogue.MarkCustomSideMenu}}
                    {{LoadoutDialogue.OpenSideMenu}}
                    {{LoadoutDialogue.WaitSideMenuClosed}}
                    {{LoadoutDialogue.ClearCustomSideMenu}}
                    if GetTalkListEntryResult() == 1:
                        assert t600001000_x4()
                    elif GetTalkListEntryResult() == 2:
                        ClearTalkActionState()
                        OpenChangeCharacterMenu()
                        assert not (CheckSpecificPersonMenuIsOpen(35, 0) and not CheckSpecificPersonGenericDialogIsOpen(0))
                    elif GetTalkListEntryResult() == 3:
                        OpenRelicMenu()
                        assert not (CheckSpecificPersonMenuIsOpen(37, 0) and not CheckSpecificPersonGenericDialogIsOpen(0))
                    elif GetTalkListEntryResult() == 4:
                        assert t600001000_x951()
                    elif GetTalkListEntryResult() == 5:
                        assert t600001000_x952()
                        return 0
                    else:
                        return 0

            def t600001000_x952():
                SetEventFlag({{Flags.OpenRequested}}, FlagState.On)
                assert not GetEventFlag({{Flags.OpenRequested}}) or GetCurrentStateElapsedTime() > 3
                SetEventFlag({{Flags.OpenRequested}}, FlagState.Off)
                assert not GetEventFlag({{Flags.MenuOpen}})
                return 0

            """ + LoadoutDialogue.ForRoundtable(Talk.ScriptName, 951);
    }
}
