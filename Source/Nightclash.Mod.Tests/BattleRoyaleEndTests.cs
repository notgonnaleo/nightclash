using System.Diagnostics;
using Nightclash.GameApi.Models;
using Nightclash.Mod.Modules;

namespace Nightclash.Mod.Tests;

/// <summary>
/// Which teams are still in a Battle Royale. Times are the clock's ticks, as Stopwatch gives them.
/// </summary>
public class BattleRoyaleEndTests
{
    private const ulong OwnTeam = 1;
    private const ulong RivalTeam = 2;

    [Fact]
    public void LastTeamStandingWinsAlsoForItsFallenPlayers()
    {
        long now = GetTime(seconds: 100);
        BattleRoyaleEndModule.Seen deadRival = GetSeen(RivalTeam, lastSeen: 100, deadSince: 90);
        BattleRoyaleEndModule.Seen teammate = GetSeen(OwnTeam, lastSeen: 100, deadSince: null);

        // The local player fell too: the teammate still stands for the team.
        HashSet<ulong> standing = BattleRoyaleEndModule.GetStandingSides([deadRival, teammate], OwnTeam, isDefeated: true, now);

        Assert.Equal([OwnTeam], standing);
        Assert.True(BattleRoyaleEndModule.IsOneSideLeft(standing, otherPlayers: 2, isDefeated: true));
        Assert.False(BattleRoyaleEndModule.IsResultDue(GetTime(seconds: 100), GetTime(seconds: 101)));
        Assert.True(BattleRoyaleEndModule.IsResultDue(GetTime(seconds: 100), GetTime(seconds: 102)));
    }

    [Fact]
    public void NobodyStandingEndsTheMatchWithoutAWinner()
    {
        long now = GetTime(seconds: 100);
        BattleRoyaleEndModule.Seen deadRival = GetSeen(RivalTeam, lastSeen: 100, deadSince: 90);

        HashSet<ulong> standing = BattleRoyaleEndModule.GetStandingSides([deadRival], OwnTeam, isDefeated: true, now);

        Assert.Empty(standing);
        Assert.True(BattleRoyaleEndModule.IsOneSideLeft(standing, otherPlayers: 1, isDefeated: true));
    }

    [Fact]
    public void MatchGoesOnWhileTheLastRivalIsDowned()
    {
        long now = GetTime(seconds: 100);
        Player downed = new Player { HealthPoints = 0, CombatState = 1 };
        Player dead = new Player { HealthPoints = 0, CombatState = 0 };

        Assert.Null(BattleRoyaleEndModule.GetDeadSince(downed, deadSince: null, now));
        Assert.Equal(now, BattleRoyaleEndModule.GetDeadSince(dead, deadSince: null, now));

        BattleRoyaleEndModule.Seen downedRival = GetSeen(RivalTeam, lastSeen: 100, deadSince: null);
        HashSet<ulong> standing = BattleRoyaleEndModule.GetStandingSides([downedRival], OwnTeam, isDefeated: false, now);

        Assert.False(BattleRoyaleEndModule.IsOneSideLeft(standing, otherPlayers: 1, isDefeated: false));
    }

    [Fact]
    public void DeathKeepsTheTimeItStarted()
    {
        Player dead = new Player { HealthPoints = 0, CombatState = 0 };
        long diedAt = GetTime(seconds: 97);

        Assert.Equal(diedAt, BattleRoyaleEndModule.GetDeadSince(dead, diedAt, GetTime(seconds: 100)));
    }

    [Fact]
    public void RivalDeadForThreeSecondsIsOut()
    {
        BattleRoyaleEndModule.Seen rival = GetSeen(RivalTeam, lastSeen: 100, deadSince: 98);

        Assert.False(BattleRoyaleEndModule.IsOut(rival, GetTime(seconds: 100)));
        Assert.True(BattleRoyaleEndModule.IsOut(rival, GetTime(seconds: 101)));
    }

    [Fact]
    public void RivalNotSeenForTenSecondsIsOut()
    {
        BattleRoyaleEndModule.Seen rival = GetSeen(RivalTeam, lastSeen: 100, deadSince: null);

        Assert.False(BattleRoyaleEndModule.IsOut(rival, GetTime(seconds: 109)));
        Assert.True(BattleRoyaleEndModule.IsOut(rival, GetTime(seconds: 110)));
    }

    [Fact]
    public void PlayerWhoNeverHadARivalHasNotWon()
    {
        HashSet<ulong> standing = BattleRoyaleEndModule.GetStandingSides([], OwnTeam, isDefeated: false, GetTime(seconds: 100));

        Assert.False(BattleRoyaleEndModule.IsOneSideLeft(standing, otherPlayers: 0, isDefeated: false));
    }

    private static BattleRoyaleEndModule.Seen GetSeen(ulong team, int lastSeen, int? deadSince)
    {
        return new BattleRoyaleEndModule.Seen
        {
            Side = team,
            LastSeen = GetTime(lastSeen),
            DeadSince = deadSince == null ? null : GetTime(deadSince.Value),
        };
    }

    private static long GetTime(int seconds)
    {
        return seconds * Stopwatch.Frequency;
    }
}
