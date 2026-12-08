using Nightclash.Tools.GameData;
using Nightclash.Shared.ModFlags;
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
}