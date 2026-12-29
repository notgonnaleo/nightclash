using Nightclash.Tools.GameData;
using Nightclash.Shared;
using Nightclash.Shared.ModFlags;
using Nightclash.Tools.Params;
using SoulsFormats;
using static Nightclash.Tools.GameData.Instructions;

namespace Nightclash.Tools.Events;

public static class ArenaEvents
{
    /// <summary>
    /// The entity id that means "this game's own player" in an event.
    /// </summary>
    const int LocalPlayerEntity = 10000;

    /// <summary>
    /// The Nightlord maps end an expedition with the banner (Banner.Victory or Banner.Defeat), then the result flag
    /// (7000 = expedition won, 7001 = failed), which brings the result screen and the way back to the Roundtable.
    /// </summary>
    const uint ExpeditionWonFlag = 7000, ExpeditionLostFlag = 7001;
    const float BannerSeconds = 10.0f;

    // Roundtable destination used by m10 event 100009304.
    const uint RoundtableArrivalEntity = 10002970;

    public static readonly EventFilePatch[] Patches =
    [
        // Event to teleport (aka Warp) into the Arena map (the Raider's Tourney arena, m13_20_00_00) when the mod turns WarpFlag ON.
        new()
        {
            FileName = "common.emevd.dcx",
            OriginalSha256 = "0018635B07959514CD9F1DF4E4889959B649C04E175567E6D8A8E2F11B0E2805",
            // Battle Royale's changes to vanilla events of this file (one patch per file).
            CardBodies = BattleRoyaleEvents.CommonCardBodies,
            NewEvents =
            [
                NewEvent(ModEventIds.Arena.WarpEvent,
                    NetworkSyncOff(),
                    WaitForFlagOn(GameFlags.Arena.WarpFlag),
                    SetFlag(GameFlags.Arena.WarpFlag, on: false),
                    WarpPlayer(13, 20, 0, 0, ModEventIds.Arena.TourneyStartPoint),
                    Restart()),

                WhenFlagOn(ModEventIds.Arena.ReturnToRoundtableEvent, GameFlags.Arena.ReturnToRoundtableFlag,
                    WarpPlayerWithoutPlayerOffset(10, 0, 0, 0, RoundtableArrivalEntity)),

                // Screen and camera of this game only, each started by its flag.
                WhenFlagOn(ModEventIds.Arena.BlackScreenEvent, GameFlags.Arena.BlackScreenFlag, FadeScreen(1.0f, 0.0f, freezePlayer: true)),
                WhenFlagOn(ModEventIds.Arena.FadeInEvent, GameFlags.Arena.FadeInFlag, FadeScreen(0.0f, 1.0f, freezePlayer: false)),
                // Y is the player's yaw in degrees: spawn A faces yaw 0 (towards -z), spawn B yaw 180 (MEMORY_MAP §27, §31).
                WhenFlagOn(ModEventIds.Arena.CameraSpawnAEvent, GameFlags.Arena.CameraSpawnAFlag, SetCameraAngle(5.0f, 0.0f)),
                WhenFlagOn(ModEventIds.Arena.CameraSpawnBEvent, GameFlags.Arena.CameraSpawnBFlag, SetCameraAngle(5.0f, 180.0f)),
                // Free-for-All spawns round a circle: the yaw nearest the player's when it is neither 0 nor 180.
                WhenFlagOn(ModEventIds.Arena.CameraYaw90Event, GameFlags.Arena.CameraYaw90Flag, SetCameraAngle(5.0f, 90.0f)),
                WhenFlagOn(ModEventIds.Arena.CameraYaw270Event, GameFlags.Arena.CameraYaw270Flag, SetCameraAngle(5.0f, 270.0f)),
                WhenFlagOn(ModEventIds.Arena.HealEvent, GameFlags.Arena.HealFlag, RecoverPlayer()),
                WhenFlagOn(ModEventIds.Arena.RefillFlasksEvent, GameFlags.Arena.RefillFlasksFlag, RefillFlasks()),
                // A player down in a round: "YOU DIED" on their own screen; a player still up on the side that won the round: "RIVAL FELLED".
                WhenFlagOn(ModEventIds.Arena.DeathBannerEvent, GameFlags.Arena.DeathBannerFlag, ShowBanner(Banner.YouDied)),
                WhenFlagOn(ModEventIds.Arena.RoundWonBannerEvent, GameFlags.Arena.RoundWonBannerFlag, ShowBanner(Banner.RivalFelled)),
                // The mod points these two banner rows at our countdown and our score for the length of an Arena match.
                WhenFlagOn(ModEventIds.Arena.CountdownEvent, GameFlags.Arena.CountdownFlag, Countdown()),
                WhenFlagOn(ModEventIds.Arena.ScoreEvent, GameFlags.Arena.ScoreFlag,
                    FadeScreen(0.0f, 0.0f, freezePlayer: true), ShowBanner((Banner)ArenaScoreScreen.BannerRow)),

                // Immortal (whole match) and invincible (between rounds) while the mod holds the flag ON.
                WhileFlagOn(ModEventIds.Arena.ImmortalEvent, GameFlags.Arena.ImmortalFlag,
                    on: [SetCharacterImmortality(LocalPlayerEntity, on: true)], off: [SetCharacterImmortality(LocalPlayerEntity, on: false)]),
                WhileFlagOn(ModEventIds.Arena.InvincibleEvent, GameFlags.Arena.InvincibleFlag,
                    on: [SetCharacterInvincibility(LocalPlayerEntity, on: true)], off: [SetCharacterInvincibility(LocalPlayerEntity, on: false)]),

                // A player out of the round who watches a teammate: frozen, out of everyone's way and not drawn.
                WhenFlagOn(ModEventIds.Arena.FreezeEvent, GameFlags.Arena.FreezeFlag, FadeScreen(0.0f, 0.0f, freezePlayer: true)),
                WhileFlagOnOnly(ModEventIds.Arena.GhostEvent, GameFlags.Arena.GhostFlag,
                    on: [SetCharacterCollision(LocalPlayerEntity, on: false), SetCharacterGravity(LocalPlayerEntity, on: false)],
                    off: [SetCharacterCollision(LocalPlayerEntity, on: true), SetCharacterGravity(LocalPlayerEntity, on: true)]),
                WhileFlagOnOnly(ModEventIds.Arena.HideEvent, GameFlags.Arena.HideFlag,
                    on: [SetCharacterEnabled(LocalPlayerEntity, on: false)], off: [SetCharacterEnabled(LocalPlayerEntity, on: true)]),

                DismissSummons(),
                BattleRoyaleEvents.DeathmatchSound(),

                // The match ending of this game: frozen, the banner, then the return to the Roundtable.
                MatchEnding(ModEventIds.Arena.WinEvent, GameFlags.Arena.WinFlag, Banner.Victory, ExpeditionWonFlag),
                MatchEnding(ModEventIds.Arena.LoseEvent, GameFlags.Arena.LoseFlag, Banner.Defeat, ExpeditionLostFlag),

                // Tells the mod which of our cards this expedition came from: once a second, the flag of the target card ON, the others OFF.
                // Every game of the session runs it, so guests know the mode too (they never see the host's card list).
                NewEvent(ModEventIds.MatchMode.CardEvent,
                [
                    NetworkSyncOff(),
                    // A match that departed without a card: the mod says which mode it is.
                    GotoIfFlagOn(0, GameFlags.Arena.DirectMatchFlag),
                    GotoIfFlagOn(1, GameFlags.MatchMode.DirectBattleRoyale),
                    GotoIfExpeditionCard(0, ExpeditionCards.ArenaRow),
                    GotoIfExpeditionCard(1, ExpeditionCards.BattleRoyaleRow),
                    GotoIfExpeditionCard(2, ExpeditionCards.FreeForAllRow),
                    .. KeepOnlyModeFlag(null), // any other card
                    Label(0),
                    .. KeepOnlyModeFlag(GameFlags.MatchMode.Arena),
                    Label(1),
                    .. KeepOnlyModeFlag(GameFlags.MatchMode.BattleRoyale),
                    Label(2),
                    .. KeepOnlyModeFlag(GameFlags.MatchMode.FreeForAll),
                ]),
            ]
        },
        // LEGACY (Heolstor's arena m18, the Arena map until 2026-12-09): removed the Nightlord from the arena. The Arena now
        // uses the Tourney arena below, so m18 stays vanilla.
        // new()
        // {
        //     FileName = "m18_00_00_00.emevd.dcx",
        //     OriginalSha256 = "685531433FB79CB955E9D6B864098128E9DBD0097610E5AA6B3C1FDCC1A4FED4",
        //     NewEvents =
        //     [
        //         NewEvent(ModEventIds.Arena.EmptyArenaEvent,
        //         DisableCharacter(ModEventIds.Arena.HeolstorNightlordBoss_Phase1),
        //         DisableCharacterAi(ModEventIds.Arena.HeolstorNightlordBoss_Phase1),
        //         DisableCharacter(ModEventIds.Arena.HeolstorNightlordBoss_Phase2),
        //         DisableCharacterAi(ModEventIds.Arena.HeolstorNightlordBoss_Phase2),
        //         DisableCharacter(ModEventIds.Arena.HeolstorNightlordBoss_Group),
        //         DisableCharacterAi(ModEventIds.Arena.HeolstorNightlordBoss_Group),
        //         DisableCharacter(ModEventIds.Arena.HeolstorNightlordBoss_FightCharacter),
        //         DisableCharacterAi(ModEventIds.Arena.HeolstorNightlordBoss_FightCharacter),
        //         Wait(1.0f),
        //         Restart())
        //     ]
        // },
        // The Tourney arena without the Raider's remembrance: its four events (MEMORY_MAP §31) would put one of the four
        // opponents in, and warp the player back to the Roundtable when that opponent or the player dies, or on flag 72100.
        // Only the opponents' disable is kept.
        new()
        {
            FileName = "m13_20_00_00.emevd.dcx",
            OriginalSha256 = "87196053644856B0FD8C65CA5BCAB4C46EA1C466FDE1A86BEE161EBDF824C334",
            NewBodies =
            {
                [ModEventIds.Arena.TourneyOpponentsEvent] =
                [
                    .. ModEventIds.Arena.TourneyOpponents.SelectMany(id => new[] { DisableCharacter(id), DisableCharacterAi(id) }),
                    End(),
                ],
                [ModEventIds.Arena.TourneyResultEvent] = [End()],
                [ModEventIds.Arena.TourneyLeaveOnFlagEvent] = [End()],
                [ModEventIds.Arena.TourneyLeaveOnDeathEvent] = [End()],
            },
        },
        // LEGACY (Heolstor's arena m18): blocked Heolstor's fight start (90075701) and boss bar (90075704), which also ran in
        // the empty arena (MEMORY_MAP §27). Unused since the Tourney arena; turned off so real Heolstor fights stay vanilla.
        // new()
        // {
        //     FileName = "common_func.emevd.dcx",
        //     OriginalSha256 = "374186FCC2782FA9EABCEEE4F8ADA8854C50DB309CC7D476D262EF3B7B105794",
        //     NewBodies =
        //     {
        //         [90075701] = [End()],
        //         [90075704] = [End()],
        //     },
        // }
    ];

    /// <summary>
    /// An event of this game only: `on` while the mod holds `flag` ON, applied again every half second (a recovery or a level
    /// change can clear it); `off` once the flag is OFF.
    /// The mod can turn the flag OFF at any moment, so every pass that finds it OFF runs `off` before it waits. An event that
    /// restarts into the wait first can miss the change, and the player then keeps the state for the rest of the match.
    /// </summary>
    static EMEVD.Event WhileFlagOn(long eventId, uint flag, EMEVD.Instruction[] on, EMEVD.Instruction[] off) =>
        NewEvent(eventId,
        [
            NetworkSyncOff(),
            GotoIfFlagOn(0, flag),
            .. off,
            WaitForFlagOn(flag),
            Label(0),
            .. on,
            Wait(0.5f),
            Restart(),
        ]);

    /// <summary>
    /// As WhileFlagOn, but `off` runs only after `on` did. WhileFlagOn also runs it once at every load, in every expedition; for the
    /// body itself (drawn, collision, gravity) that could undo what the game does with the player at its start.
    /// </summary>
    static EMEVD.Event WhileFlagOnOnly(long eventId, uint flag, EMEVD.Instruction[] on, EMEVD.Instruction[] off) =>
        NewEvent(eventId,
        [
            NetworkSyncOff(),
            WaitForFlagOn(flag),
            .. on,
            Wait(0.5f),
            GotoIfFlagOn(0, flag),
            .. off,
            Label(0),
            Restart(),
        ]);

    /// <summary>
    /// An event of this game only: sends the Revenant's family away while the mod holds the flag ON, with the effect the game uses for
    /// it at the Roundtable (m10 1000002220). When the effect ends the game gives the three full HP, and she can summon them again.
    /// </summary>
    private static EMEVD.Event DismissSummons()
    {
        const int familyAwayEffect = 9621; // MEMORY_MAP §39

        return NewEvent(ModEventIds.Arena.DismissSummonsEvent,
            NetworkSyncOff(),
            WaitForFlagOn(GameFlags.Arena.DismissSummonsFlag),
            SetCharacterEffect(LocalPlayerEntity, familyAwayEffect, on: true),
            WaitForFlagOff(GameFlags.Arena.DismissSummonsFlag),
            SetCharacterEffect(LocalPlayerEntity, familyAwayEffect, on: false),
            Restart());
    }

    /// <summary>
    /// An event of this game only: waits for `flag`, freezes the player with the screen clear, shows the banner, and after
    /// BannerSeconds goes back to the Roundtable directly or ends the expedition with `resultFlag`.
    /// </summary>
    static EMEVD.Event MatchEnding(long eventId, uint flag, Banner banner, uint resultFlag) =>
        NewEvent(eventId,
            NetworkSyncOff(),
            WaitForFlagOn(flag),
            SetFlag(flag, on: false),
            FadeScreen(0.0f, 0.0f, freezePlayer: true),
            ShowBanner(banner),
            Wait(BannerSeconds),
            // Direct Arena has no expedition result to finalize, so it requests its own Roundtable warp.
            GotoIfFlagOn(0, GameFlags.Arena.DirectMatchFlag),
            SetFlag(resultFlag, on: true),
            End(),
            Label(0),
            SetFlag(GameFlags.Arena.ReturnToRoundtableFlag, on: true),
            Restart());

    /// <summary>
    /// An event of this game only: waits for `flag`, turns it OFF, runs `actions`, then waits again.
    /// </summary>
    static EMEVD.Event WhenFlagOn(long eventId, uint flag, params EMEVD.Instruction[] actions) =>
        NewEvent(eventId,
        [
            NetworkSyncOff(),
            WaitForFlagOn(flag),
            SetFlag(flag, on: false),
            .. actions,
            Restart(),
        ]);

    /// <summary>
    /// The countdown's banner, which has the sound of its title, with a sound for each number and one for "FIGHT!".
    /// </summary>
    static EMEVD.Instruction[] Countdown()
    {
        List<EMEVD.Instruction> lines = [ShowBanner((Banner)ArenaCountdown.BannerRow)];
        for (int number = ArenaCountdown.Seconds; number >= 1; number--)
        {
            lines.Add(PlayMenuSound(ArenaCountdown.NumberSoundId));
            lines.Add(Wait(number > 1 ? 1.0f : 1.0f - ArenaCountdown.FightSoundLeadSeconds));
        }
        lines.Add(PlayMenuSound(ArenaCountdown.FightSoundId));
        return [.. lines];
    }

    /// <summary>
    /// The match mode flag `on` ON (none for null) and the other two OFF, then wait a second and read the card again.
    /// </summary>
    static EMEVD.Instruction[] KeepOnlyModeFlag(uint? on) =>
    [
        SetFlag(GameFlags.MatchMode.Arena, on == GameFlags.MatchMode.Arena),
        SetFlag(GameFlags.MatchMode.BattleRoyale, on == GameFlags.MatchMode.BattleRoyale),
        SetFlag(GameFlags.MatchMode.FreeForAll, on == GameFlags.MatchMode.FreeForAll),
        Wait(1.0f),
        Restart(),
    ];
}