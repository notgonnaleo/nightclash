using Nightclash.Tools.GameData;
using Nightclash.Shared.ModFlags;
using Nightclash.Tools.Params;
using SoulsFormats;
using static Nightclash.Tools.GameData.Instructions;

namespace Nightclash.Tools.Events;

public static class ArenaEvents
{
    public static readonly EventFilePatch[] Patches =
    [
        // Event to teleport (aka Warp) into Nightlord arena when the mod turns WarpFlag ON.
        new()
        {
            FileName = "common.emevd.dcx",
            OriginalSha256 = "0018635B07959514CD9F1DF4E4889959B649C04E175567E6D8A8E2F11B0E2805",
            NewEvents =
            [
                NewEvent(ModEventIds.Arena.WarpEvent,
                    NetworkSyncOff(),
                    WaitForFlagOn(GameFlags.Arena.WarpFlag),
                    SetFlag(GameFlags.Arena.WarpFlag, on: false),
                    WarpPlayer(18, 0, 0, 0, 18002200), // Triggers the second loading screen because puts the player into the 3rd day/arena.
                    Restart()),

                // Screen and camera of this game only, each started by its flag.
                WhenFlagOn(ModEventIds.Arena.BlackScreenEvent, GameFlags.Arena.BlackScreenFlag, FadeScreen(1.0f, 0.0f, freezePlayer: true)),
                WhenFlagOn(ModEventIds.Arena.FadeInEvent, GameFlags.Arena.FadeInFlag, FadeScreen(0.0f, 1.0f, freezePlayer: false)),
                // Y is the player's yaw in degrees: spawn A faces yaw -90 (= 270), spawn B yaw +90 (MEMORY_MAP §27).
                WhenFlagOn(ModEventIds.Arena.CameraSpawnAEvent, GameFlags.Arena.CameraSpawnAFlag, SetCameraAngle(5.0f, 270.0f)),
                WhenFlagOn(ModEventIds.Arena.CameraSpawnBEvent, GameFlags.Arena.CameraSpawnBFlag, SetCameraAngle(5.0f, 90.0f)),
                WhenFlagOn(ModEventIds.Arena.HealEvent, GameFlags.Arena.HealFlag, RecoverPlayer()),

                // Tells the mod which of our cards this expedition came from: once a second, the flag of the target card ON, the others OFF.
                // Every game of the session runs it, so guests know the mode too (they never see the host's card list).
                NewEvent(ModEventIds.MatchMode.CardEvent,
                [
                    NetworkSyncOff(),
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
        // Event to remove the Nightlord from the Arena
        new()
        {
            FileName = "m18_00_00_00.emevd.dcx",
            OriginalSha256 = "685531433FB79CB955E9D6B864098128E9DBD0097610E5AA6B3C1FDCC1A4FED4",
            NewEvents = 
            [
                NewEvent(ModEventIds.Arena.EmptyArenaEvent,
                DisableCharacter(ModEventIds.Arena.HeolstorNightlordBoss_Phase1),
                DisableCharacterAi(ModEventIds.Arena.HeolstorNightlordBoss_Phase1),
                DisableCharacter(ModEventIds.Arena.HeolstorNightlordBoss_Phase2),
                DisableCharacterAi(ModEventIds.Arena.HeolstorNightlordBoss_Phase2),
                DisableCharacter(ModEventIds.Arena.HeolstorNightlordBoss_Group),
                DisableCharacterAi(ModEventIds.Arena.HeolstorNightlordBoss_Group),
                DisableCharacter(ModEventIds.Arena.HeolstorNightlordBoss_FightCharacter),
                DisableCharacterAi(ModEventIds.Arena.HeolstorNightlordBoss_FightCharacter),
                Wait(1.0f),
                Restart())
            ]
        },
        // Event to block the boss fight to be triggered
        new()
        {
            FileName = "common_func.emevd.dcx",
            OriginalSha256 = "374186FCC2782FA9EABCEEE4F8ADA8854C50DB309CC7D476D262EF3B7B105794",
            NewBodies =
            {
                [90075701] = [End()],
                [90075704] = [End()],
            },
        }
    ];

    /// <summary>
    /// An event of this game only: waits for `flag`, turns it OFF, runs `action`, then waits again.
    /// </summary>
    static EMEVD.Event WhenFlagOn(long eventId, uint flag, EMEVD.Instruction action) =>
        NewEvent(eventId,
            NetworkSyncOff(),
            WaitForFlagOn(flag),
            SetFlag(flag, on: false),
            action,
            Restart());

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