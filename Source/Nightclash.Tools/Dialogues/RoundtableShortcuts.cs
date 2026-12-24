using Nightclash.Tools.GameData;
using Flags = Nightclash.Shared.ModFlags.GameFlags.CustomMatch;
using LoadoutFlags = Nightclash.Shared.ModFlags.GameFlags.Loadout;

namespace Nightclash.Tools.Dialogues;

internal static class RoundtableShortcuts
{
    const int Expedition = 99101100;
    const int Character = 99101101;
    const int Relics = 99101102;
    const int Armory = 99101103;
    const int CustomMatches = 99101104;
    const int Ready = 99101105;
    const int CancelReady = 99101106;
    const int ForceStart = 99101107;
    const int CancelMatch = 99101108;
    const int LeaveRoom = 99101109;
    const int OpenRoom = 99101110;
    const int ArenaLoadout = Nightclash.Shared.LoadoutMenuText.ArenaRowId;

    public static readonly TextFilePatch Texts = new()
    {
        FmgName = "EventTextForTalk_dlc01",
        Entries = new()
        {
            [Expedition] = "Commence expedition",
            [Character] = "Change character",
            [Relics] = "Relic Rites",
            [Armory] = "Loadouts",
            [CustomMatches] = "Custom Matches",
            [Ready] = "Ready",
            [CancelReady] = "Cancel ready",
            [ForceStart] = "Force start",
            [CancelMatch] = "Cancel match",
            [LeaveRoom] = "Leave room",
            [OpenRoom] = "Open room",
            [ArenaLoadout] = Nightclash.Shared.LoadoutMenuText.ArenaRowLabel(Nightclash.Shared.LoadoutMenuText.StartingWeaponsName),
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
        // While a custom match waits for its players the menu starts with Ready, so two presses at the table are enough, and the
        // rows that start something else are gone. In a room Open room takes Commence's place: matches start from the room.
        // Commence on an Arena card with saved loadouts: the mod closes the expedition menu and the talk ends there (no table menu
        // again), so the mod's loadout list can open. The "else: pass" there is needed: without it esdtool compiles the "if" as a
        // wait for the flag, and the table stays dead after the expedition menu is closed.
        // In an Arena or Free-for-All room the "Arena loadout" row (its text written by the mod: the current choice) opens the same
        // list; the table waits while it is open and then shows its menu again, with the new choice.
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
                    AddTalkListDataAltIf(GetEventFlag({{Flags.MatchWaiting}}) and not GetEventFlag({{Flags.IsReady}}), 1, {{Ready}}, -1, 1, False)
                    AddTalkListDataAltIf(GetEventFlag({{Flags.MatchWaiting}}) and GetEventFlag({{Flags.IsReady}}), 1, {{CancelReady}}, -1, 1, False)
                    AddTalkListDataAltIf(GetEventFlag({{Flags.MatchWaiting}}) and GetEventFlag({{Flags.IsOwner}}), 2, {{ForceStart}}, -1, 2, False)
                    AddTalkListDataAltIf(GetEventFlag({{Flags.InRoom}}) and GetEventFlag({{Flags.InArenaRoom}}), 9, {{ArenaLoadout}}, -1, 9, False)
                    AddTalkListDataAltIf(not GetEventFlag({{Flags.MatchWaiting}}) and not GetEventFlag({{Flags.InRoom}}), 3, {{Expedition}}, -1, 3, False)
                    AddTalkListDataAltIf(not GetEventFlag({{Flags.MatchWaiting}}) and GetEventFlag({{Flags.InRoom}}), 7, {{OpenRoom}}, -1, 7, False)
                    AddTalkListDataAlt(4, {{Character}}, -1, 4, False)
                    AddTalkListDataAlt(5, {{Relics}}, -1, 5, False)
                    AddTalkListDataAlt(6, {{Armory}}, -1, 6, False)
                    AddTalkListDataAltIf(not GetEventFlag({{Flags.MatchWaiting}}) and not GetEventFlag({{Flags.InRoom}}), 7, {{CustomMatches}}, -1, 7, False)
                    AddTalkListDataAltIf(GetEventFlag({{Flags.MatchWaiting}}) and GetEventFlag({{Flags.IsOwner}}), 8, {{CancelMatch}}, -1, 8, False)
                    AddTalkListDataAltIf(GetEventFlag({{Flags.MatchWaiting}}) and not GetEventFlag({{Flags.IsOwner}}), 8, {{LeaveRoom}}, -1, 8, False)
                    {{LoadoutDialogue.MarkCustomSideMenu}}
                    {{LoadoutDialogue.OpenSideMenu}}
                    {{LoadoutDialogue.WaitSideMenuClosed}}
                    {{LoadoutDialogue.ClearCustomSideMenu}}
                    if GetTalkListEntryResult() == 1:
                        assert t600001000_x953()
                        return 0
                    elif GetTalkListEntryResult() == 2:
                        assert t600001000_x954()
                        return 0
                    elif GetTalkListEntryResult() == 8:
                        assert t600001000_x955()
                        return 0
                    elif GetTalkListEntryResult() == 3:
                        assert t600001000_x4()
                        if GetEventFlag({{LoadoutFlags.ArenaChoiceWaiting}}):
                            return 0
                        else:
                            pass
                    elif GetTalkListEntryResult() == 4:
                        ClearTalkActionState()
                        OpenChangeCharacterMenu()
                        assert not (CheckSpecificPersonMenuIsOpen(35, 0) and not CheckSpecificPersonGenericDialogIsOpen(0))
                    elif GetTalkListEntryResult() == 5:
                        OpenRelicMenu()
                        assert not (CheckSpecificPersonMenuIsOpen(37, 0) and not CheckSpecificPersonGenericDialogIsOpen(0))
                    elif GetTalkListEntryResult() == 6:
                        assert t600001000_x951()
                    elif GetTalkListEntryResult() == 7:
                        assert t600001000_x952()
                    elif GetTalkListEntryResult() == 9:
                        assert t600001000_x956()
                    else:
                        return 0

            def t600001000_x956():
                SetEventFlag({{Flags.LoadoutPressed}}, FlagState.On)
                assert not GetEventFlag({{Flags.LoadoutPressed}}) or GetCurrentStateElapsedTime() > 3
                SetEventFlag({{Flags.LoadoutPressed}}, FlagState.Off)
                assert not GetEventFlag({{Flags.MenuOpen}})
                return 0

            def t600001000_x952():
                SetEventFlag({{Flags.OpenRequested}}, FlagState.On)
                assert not GetEventFlag({{Flags.OpenRequested}}) or GetCurrentStateElapsedTime() > 3
                SetEventFlag({{Flags.OpenRequested}}, FlagState.Off)
                assert not GetEventFlag({{Flags.MenuOpen}})
                return 0

            """ + Press(953, Flags.ReadyPressed) + Press(954, Flags.ForcePressed) + Press(955, Flags.LeavePressed) +
            LoadoutDialogue.ForRoundtable(Talk.ScriptName, 951);
    }

    /// <summary>
    /// A machine that hands the pressed row to the mod and waits until the mod is done with it.
    /// </summary>
    static string Press(int machine, uint flag) => $$"""

        def t600001000_x{{machine}}():
            SetEventFlag({{flag}}, FlagState.On)
            assert not GetEventFlag({{flag}}) or GetCurrentStateElapsedTime() > 3
            SetEventFlag({{flag}}, FlagState.Off)
            return 0

        """;
}
