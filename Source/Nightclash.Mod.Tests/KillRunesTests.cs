using Nightclash.GameApi.Models;
using Nightclash.Mod.Services;

namespace Nightclash.Mod.Tests;

/// <summary>
/// Who gets the runes of a dead enemy in a Battle Royale. The service is static, so each test first says who is in the match.
/// </summary>
public class KillRunesTests
{
    private const ulong LocalPlayer = 101;
    private const ulong Teammate = 102;
    private const ulong Rival = 103;
    private const ulong Nobody = ulong.MaxValue;

    [Fact]
    public void SoloPlayerIsPaidForTheirKillingBlow()
    {
        StartMatch(hasTeammate: false);

        Assert.True(RuneShareService.ShouldPayRunes(GetCredit(killingBlowBy: LocalPlayer)));
    }

    [Fact]
    public void SoloPlayerIsNotPaidForARivalsKillingBlow()
    {
        StartMatch(hasTeammate: false);

        Assert.False(RuneShareService.ShouldPayRunes(GetCredit(killingBlowBy: Rival)));
    }

    [Fact]
    public void SoloPlayerWhoHitLastIsPaidWhenNoKillingBlowWasSeen()
    {
        // Bleed, poison and fire over time kill without a killing blow.
        StartMatch(hasTeammate: false);

        Assert.True(RuneShareService.ShouldPayRunes(GetCredit(killingBlowBy: null, lastAttacker: LocalPlayer)));
        Assert.False(RuneShareService.ShouldPayRunes(GetCredit(killingBlowBy: null, lastAttacker: Rival)));
    }

    [Fact]
    public void PlayerIsPaidForATeammatesKillingBlow()
    {
        StartMatch(hasTeammate: true);

        Assert.True(RuneShareService.ShouldPayRunes(GetCredit(killingBlowBy: Teammate)));
    }

    [Fact]
    public void PlayerWithATeammateIsNotPaidForARivalsKill()
    {
        StartMatch(hasTeammate: true);

        Assert.False(RuneShareService.ShouldPayRunes(GetCredit(killingBlowBy: Rival)));
        Assert.False(RuneShareService.ShouldPayRunes(GetCredit(killingBlowBy: null, lastAttacker: Rival)));
        Assert.False(RuneShareService.ShouldPayRunes(GetCredit(killingBlowBy: null, lastAttacker: Nobody)));
    }

    [Fact]
    public void EnemyKilledFarAwayPaysOnlyAPlayerWithATeammate()
    {
        // This game does not know who killed it, and with a teammate it may have been them.
        RuneCredit farAway = new RuneCredit { Type = RuneCreditType.EnemyFarAway, Amount = 100, KillingBlowBy = null, LastAttacker = Nobody };

        StartMatch(hasTeammate: false);
        Assert.False(RuneShareService.ShouldPayRunes(farAway));

        StartMatch(hasTeammate: true);
        Assert.True(RuneShareService.ShouldPayRunes(farAway));
    }

    [Fact]
    public void EveryKillIsPaidOutsideABattleRoyale()
    {
        RuneShareService.UpdatePlayers(on: false, LocalPlayer, [Rival], localHasTeammate: false);

        Assert.True(RuneShareService.ShouldPayRunes(GetCredit(killingBlowBy: Rival)));
    }

    private static void StartMatch(bool hasTeammate)
    {
        RuneShareService.UpdatePlayers(on: true, LocalPlayer, [Rival], hasTeammate);
    }

    private static RuneCredit GetCredit(ulong? killingBlowBy, ulong lastAttacker = Nobody)
    {
        return new RuneCredit { Type = RuneCreditType.EnemyNearby, Amount = 100, KillingBlowBy = killingBlowBy, LastAttacker = lastAttacker };
    }
}
