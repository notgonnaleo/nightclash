using System.Diagnostics;
using System.Numerics;
using Nightclash.GameApi.Models;
using Nightclash.Mod.Modules;

namespace Nightclash.Mod.Tests;

/// <summary>
/// Which hits count as a hit between players in a Battle Royale.
/// </summary>
public class RivalHitTests
{
    private const ulong Rival = 20;
    private const ulong Mob = 30;
    private static readonly List<ulong> Rivals = [Rival];

    [Fact]
    public void OnlyARivalIsTakenAsTheAttacker()
    {
        Assert.Equal(Rival, BattleRoyaleCombatModule.GetRivalAttacker(new Player { LastAttacker = Rival }, lostHp: true, Rivals));
        Assert.Null(BattleRoyaleCombatModule.GetRivalAttacker(new Player { LastAttacker = Mob }, lostHp: true, Rivals));
        Assert.Null(BattleRoyaleCombatModule.GetRivalAttacker(new Player { LastAttacker = null }, lostHp: true, Rivals));
    }

    [Fact]
    public void AttackerOfADownedPlayerIsLeftForTheReviveRules()
    {
        Player downed = new Player { CombatState = 1, LastAttacker = Rival };

        Assert.Null(BattleRoyaleCombatModule.GetRivalAttacker(downed, lostHp: false, Rivals));
        Assert.Equal(Rival, BattleRoyaleCombatModule.GetRivalAttacker(downed, lostHp: true, Rivals)); // the hit that downed them
    }

    [Fact]
    public void HpLostLongAfterTheHitIsFromSomethingElse()
    {
        long hitAt = 100 * Stopwatch.Frequency;

        Assert.True(BattleRoyaleCombatModule.IsHitOf(hitAt, hitAt + Stopwatch.Frequency / 10));
        Assert.False(BattleRoyaleCombatModule.IsHitOf(hitAt, hitAt + Stopwatch.Frequency / 2));
    }

    [Theory]
    [InlineData(500u, 30f, true)]
    [InlineData(500u, 31f, false)]
    [InlineData(400u, 30f, false)] // no HP lost
    public void RivalWhoLosesHpCloseByWasHitByThePlayer(uint healthPointsBefore, float metres, bool isHit)
    {
        Player local = new Player { Position = Vector3.Zero };
        Player rival = new Player { Position = new Vector3(metres, 0, 0), HealthPoints = 400 };

        Assert.Equal(isHit, BattleRoyaleCombatModule.IsHitOnRival(local, rival, healthPointsBefore));
    }
}
