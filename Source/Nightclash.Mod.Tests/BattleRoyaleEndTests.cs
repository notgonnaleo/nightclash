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
        BattleRoyaleEndModule.Seen deadRival = GetSeen(RivalTeam, lastSeen: 100, deadSince: 85);
        BattleRoyaleEndModule.Seen teammate = GetSeen(OwnTeam, lastSeen: 100, deadSince: null);

        // The local player fell too: the teammate still stands for the team.
        HashSet<ulong> standing = BattleRoyaleEndModule.GetStandingSides([deadRival, teammate], OwnTeam, isDefeated: true, now);

        Assert.Equal([OwnTeam], standing);
        Assert.True(BattleRoyaleEndModule.IsOneSideLeft(standing, otherPlayers: 2, isDefeated: true));
        Assert.False(BattleRoyaleEndModule.IsResultDue(GetTime(seconds: 100), GetTime(seconds: 101)));
        Assert.True(BattleRoyaleEndModule.IsResultDue(GetTime(seconds: 100), GetTime(seconds: 102)));
    }

    [Fact]
    public void NobodyStandingEndsTheMatch()
    {
        long now = GetTime(seconds: 100);
        BattleRoyaleEndModule.Seen deadRival = GetSeen(RivalTeam, lastSeen: 100, deadSince: 85);

        HashSet<ulong> standing = BattleRoyaleEndModule.GetStandingSides([deadRival], OwnTeam, isDefeated: true, now);

        Assert.Empty(standing);
        Assert.True(BattleRoyaleEndModule.IsOneSideLeft(standing, otherPlayers: 1, isDefeated: true));
    }

    [Fact]
    public void LastPlayerToDieWinsWhenNobodyStands()
    {
        // The match of 2026-12-23 13:45: the tide took both, 2.1 s apart.
        List<BattleRoyaleEndModule.Fallen> fallen = [GetFallen(OwnTeam, diedAt: 13_308), GetFallen(RivalTeam, diedAt: 15_366)];

        Assert.Equal(RivalTeam, BattleRoyaleEndModule.GetLastSideToFall(fallen, Guid.Empty));
    }

    [Fact]
    public void LastDeathWinsAlsoAgainstMoreKills()
    {
        List<BattleRoyaleEndModule.Fallen> fallen = [GetFallen(OwnTeam, diedAt: 1000, kills: 5), GetFallen(RivalTeam, diedAt: 1001, kills: 0)];

        Assert.Equal(RivalTeam, BattleRoyaleEndModule.GetLastSideToFall(fallen, Guid.Empty));
    }

    [Fact]
    public void TeamWinsWithTheLastDeathOfAnyOfItsPlayers()
    {
        List<BattleRoyaleEndModule.Fallen> fallen =
        [
            GetFallen(OwnTeam, diedAt: 1000), GetFallen(OwnTeam, diedAt: 4000),
            GetFallen(RivalTeam, diedAt: 2000), GetFallen(RivalTeam, diedAt: 3000),
        ];

        Assert.Equal(OwnTeam, BattleRoyaleEndModule.GetLastSideToFall(fallen, Guid.Empty));
    }

    [Fact]
    public void DeathsAtTheSameMillisecondGoToMoreKills()
    {
        List<BattleRoyaleEndModule.Fallen> fallen = [GetFallen(OwnTeam, diedAt: 1000, kills: 0), GetFallen(RivalTeam, diedAt: 1000, kills: 1)];

        Assert.All(GetMatchGuids(), guid => Assert.Equal(RivalTeam, BattleRoyaleEndModule.GetLastSideToFall(fallen, guid)));
    }

    [Fact]
    public void LevelTeamsAreDrawnByLotTheSameInEveryGame()
    {
        BattleRoyaleEndModule.Fallen own = GetFallen(OwnTeam, diedAt: 1000);
        BattleRoyaleEndModule.Fallen rival = GetFallen(RivalTeam, diedAt: 1000);

        // Each game has its own player first in the list.
        List<ulong> winners = [.. GetMatchGuids().Select(guid => BattleRoyaleEndModule.GetLastSideToFall([own, rival], guid))];
        List<ulong> winnersInTheOtherGame = [.. GetMatchGuids().Select(guid => BattleRoyaleEndModule.GetLastSideToFall([rival, own], guid))];

        Assert.Equal(winners, winnersInTheOtherGame);
        Assert.Equal(50, winners.Count(winner => winner == OwnTeam)); // half of the 100 matches each
    }

    [Fact]
    public void RivalWhoseGameToldTheirDeathIsOutAtOnce()
    {
        BattleRoyaleEndModule.Seen rival = GetSeen(RivalTeam, lastSeen: 100, deadSince: null);
        rival.DiedAt = 1_766_508_313_308;

        Assert.True(BattleRoyaleEndModule.IsOut(rival, GetTime(seconds: 100)));
    }

    [Fact]
    public void DeathFromBeforeTheDeathmatchIsNoDefeat()
    {
        long start = GetTime(seconds: 100);

        Assert.True(BattleRoyaleEndModule.IsComingBack(start, GetTime(seconds: 107)));
        Assert.False(BattleRoyaleEndModule.IsComingBack(start, GetTime(seconds: 112))); // the game did not bring them back
        Assert.False(BattleRoyaleEndModule.IsComingBack(null, start)); // alive as it began
    }

    [Fact]
    public void DeathTimeArrivesAsItWasSent()
    {
        long diedAt = new DateTimeOffset(2026, 12, 23, 13, 45, 13, 308, TimeSpan.FromHours(-3)).ToUnixTimeMilliseconds();

        (uint key, uint value) = BattleRoyaleEndModule.GetDefeatMessage(diedAt);

        Assert.Equal(diedAt, BattleRoyaleEndModule.GetDeathTime(key, value));
        Assert.Equal(uint.MaxValue, BattleRoyaleEndModule.GetDeathTime(0, uint.MaxValue)); // the lower half never turns negative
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
    public void RivalDeadLongerThanAComebackTakesIsOut()
    {
        BattleRoyaleEndModule.Seen rival = GetSeen(RivalTeam, lastSeen: 100, deadSince: 98);

        Assert.False(BattleRoyaleEndModule.IsOut(rival, GetTime(seconds: 100)));
        Assert.True(BattleRoyaleEndModule.IsOut(rival, GetTime(seconds: 110)));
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

    private static BattleRoyaleEndModule.Fallen GetFallen(ulong team, long diedAt, int kills = 0)
    {
        return new BattleRoyaleEndModule.Fallen { Side = team, SteamId = 76561199023125438 + team, DiedAt = diedAt, Kills = kills };
    }

    /// <summary>
    /// The ids of 100 matches, 0 to 99 in the part the draw reads.
    /// </summary>
    private static IEnumerable<Guid> GetMatchGuids()
    {
        return Enumerable.Range(0, 100).Select(number => new Guid(number, 0, 0, new byte[8]));
    }

    private static long GetTime(int seconds)
    {
        return seconds * Stopwatch.Frequency;
    }
}
