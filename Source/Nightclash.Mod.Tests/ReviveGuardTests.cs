using Nightclash.GameApi.Models;
using Nightclash.Mod.Services;

namespace Nightclash.Mod.Tests;

/// <summary>
/// Rivals never revive the player: their hits on the revive bar finish the player instead.
/// </summary>
public class ReviveGuardTests
{
    private const ulong Rival = 20;
    private const ulong Teammate = 21;
    private static readonly List<ulong> Rivals = [Rival];

    [Fact]
    public void EachRivalHitTakesThreeSecondsOffTheBleedOut()
    {
        Assert.Equal(17f, ReviveGuardService.GetBleedOutAfterRivalHits(clock: 20, hits: 1));
        Assert.Equal(11f, ReviveGuardService.GetBleedOutAfterRivalHits(clock: 20, hits: 3));
    }

    [Fact]
    public void BleedOutNeverReachesZeroByAHit()
    {
        Assert.Equal(0.05f, ReviveGuardService.GetBleedOutAfterRivalHits(clock: 2, hits: 1));
    }

    [Theory]
    [InlineData(-1f)]
    [InlineData(61f)]
    [InlineData(float.NaN)]
    public void BleedOutThatCannotBeReadIsLeftAlone(float clock)
    {
        Assert.Null(ReviveGuardService.GetBleedOutAfterRivalHits(clock, hits: 1));
    }

    [Fact]
    public void OnlyARivalsHitOnTheReviveBarIsUndone()
    {
        Assert.True(ReviveGuardService.IsRivalHitOnReviveBar(barBefore: 100, bar: 60, Rival, Rivals));
        Assert.False(ReviveGuardService.IsRivalHitOnReviveBar(barBefore: 100, bar: 60, Teammate, Rivals));
    }

    [Fact]
    public void ReviveBarThatDidNotDropIsNotAHit()
    {
        Assert.False(ReviveGuardService.IsRivalHitOnReviveBar(barBefore: 100, bar: 100, Rival, Rivals));
        Assert.False(ReviveGuardService.IsRivalHitOnReviveBar(barBefore: 60, bar: 100, Rival, Rivals));
        Assert.False(ReviveGuardService.IsRivalHitOnReviveBar(barBefore: float.NaN, bar: 60, Rival, Rivals)); // the first read of this down
    }

    [Fact]
    public void WithATeammateOnlyARivalsReviveIsUndone()
    {
        Assert.True(ReviveGuardService.IsRevivedByRival(GetDownedPlayer(revivedBy: Rival), Rivals, hasTeammate: true));
        Assert.False(ReviveGuardService.IsRevivedByRival(GetDownedPlayer(revivedBy: Teammate), Rivals, hasTeammate: true));
    }

    [Fact]
    public void WithoutATeammateEveryReviveIsUndone()
    {
        Assert.True(ReviveGuardService.IsRevivedByRival(GetDownedPlayer(revivedBy: null), Rivals, hasTeammate: false));
    }

    [Fact]
    public void ReviverThatIsNotKnownIsTheLastAttacker()
    {
        Player player = GetDownedPlayer(revivedBy: null, lastAttacker: Rival);

        Assert.True(ReviveGuardService.IsRevivedByRival(player, Rivals, hasTeammate: true));
    }

    [Fact]
    public void AttackerIsTheLastOneElseWhoDownedThePlayer()
    {
        Assert.Equal(Teammate, ReviveGuardService.GetAttacker(new Player { LastAttacker = Teammate, DowningAttacker = Rival }));
        Assert.Equal(Rival, ReviveGuardService.GetAttacker(new Player { DowningAttacker = Rival }));
        Assert.Equal(0UL, ReviveGuardService.GetAttacker(new Player()));
    }

    private static Player GetDownedPlayer(ulong? revivedBy, ulong? lastAttacker = null)
    {
        return new Player { CombatState = 1, LastAttacker = lastAttacker, Downed = new DownedState { RevivedBy = revivedBy } };
    }
}
