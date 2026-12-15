using Nightclash.Shared.ModFlags;
using Nightclash.Tools.GameData;
using Nightclash.Tools.Params;
using SoulsFormats;
using static Nightclash.Tools.GameData.Instructions;

namespace Nightclash.Tools.Events;

/// <summary>
/// Battle Royale nights: no night boss, no minions, no Day 3, no vanilla "everyone down = expedition failed" (re/PROJECT_SCOPE.md,
/// Battle Royale §1). Each vanilla event below runs another body only in a Battle Royale match (CardBody); every other
/// expedition keeps the vanilla events. The event list is the one the old build used (archive/research/M5-no-boss-nights.md).
/// </summary>
public static class BattleRoyaleEvents
{
    static IEnumerable<EMEVD.Event> BotEvents(int slot)
    {
        int entity = GameFlags.ExpeditionBots.Entity(slot);
        uint present = GameFlags.ExpeditionBots.Present(slot), fighting = GameFlags.ExpeditionBots.Fighting(slot);
        yield return NewEvent(99100710 + slot, NetworkSyncOff(),
            DisableCharacterAi(entity), DisableCharacter(entity), SetCharacterGravity(entity, false),
            WaitForFlagOn(present),
            SetCharacterImmortality(entity, true), SetCharacterEnabled(entity, true),
            WaitForFlagOff(present), Restart());
        yield return NewEvent(99100720 + slot, NetworkSyncOff(),
            SetCharacterInvincibility(entity, true), SetCharacterGravity(entity, false), WaitForFlagOn(fighting),
            SetCharacterGravity(entity, true),
            SetCharacterInvincibility(entity, false), EnableCharacterAi(entity),
            WaitForFlagOff(fighting), DisableCharacterAi(entity), Restart());
    }

    const int Card = ExpeditionCards.BattleRoyaleRow;
    const uint Match = GameFlags.MatchMode.DirectBattleRoyale;

    static CardBody EndOnCard() => new(Card, Match, [End()]);

    /// <summary>
    /// Disables the minion group named by the event's parameter (source byte X0 or X12) and its AI, then ends,
    /// so the boss map's fight flag is never set and its boss never enabled.
    /// </summary>
    static CardBody DisableGroupOnCard(int sourceByte) =>
        new(Card, Match, [DisableCharacter(0), DisableCharacterAi(0), End()], [(0, sourceByte), (1, sourceByte)]);

    /// <summary>
    /// For the common.emevd patch (ArenaEvents holds the one patch of that file).
    /// </summary>
    public static readonly Dictionary<long, CardBody> CommonCardBodies = new()
    {
        [1180] = EndOnCard(), // everyone down at night: the expedition fails for all (flag 7001)
        [1302] = EndOnCard(), // the boss arena SpEffect 102120, which holds a downed player's bleed-out at 15 s at night
    };

    public static readonly EventFilePatch[] Patches =
    [
        new()
        {
            FileName = "m60_00_00_99.emevd.dcx",
            OriginalSha256 = "9CE644C7A1839502630B5A48F78179D5E9F0FB8806CBA62D2A7EBCCF8CE34BD8",
            NewEvents = [.. Enumerable.Range(0, GameFlags.ExpeditionBots.Count).SelectMany(BotEvents)],
        },
        new()
        {
            FileName = "common_func.emevd.dcx",
            OriginalSha256 = "374186FCC2782FA9EABCEEE4F8ADA8854C50DB309CC7D476D262EF3B7B105794",
            CardBodies =
            {
                [90055000] = DisableGroupOnCard(0),  // a night boss's minions and the fight start (35 boss maps)
                [90055001] = EndOnCard(),
                [90065251] = DisableGroupOnCard(12), // the wave version on m52_12
                [90065252] = DisableGroupOnCard(0),
                [90065253] = EndOnCard(),
                [90035000] = EndOnCard(),            // back-to-back bosses (map variation 1, flag 8035)
                [90015442] = EndOnCard(),            // map variation 2
                [90005910] = EndOnCard(),            // after 7508: the warp to Day 3 and the Nightlord
            },
        },
    ];
}
