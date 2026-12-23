using System.Numerics;
using Nightclash.GameApi.Models;
using Nightclash.Mod.Modules;
using Nightclash.Mod.Services;

namespace Nightclash.Mod.Tests;

/// <summary>
/// Whom a player who is out watches.
/// </summary>
public class SpectateTests
{
    [Fact]
    public void ClosestPlayerIsWatchedFirst()
    {
        Player? watched = SpectatorSwitch.ChoosePlayer(
            [GetPlayer(1, metres: 50), GetPlayer(2, metres: 10)], watched: null, Vector3.Zero, next: false, previous: false);

        Assert.Equal(2UL, watched?.SessionId);
    }

    [Theory]
    [InlineData(1, false, false, 1)]
    [InlineData(1, true, false, 2)]
    [InlineData(3, true, false, 1)] // after the last one comes the first
    [InlineData(1, false, true, 3)]
    [InlineData(3, false, true, 2)]
    public void ClicksGoToTheNextAndThePreviousPlayer(ulong watched, bool next, bool previous, ulong expected)
    {
        // The order of the list never matters: the players go by session id.
        List<Player> players = [GetPlayer(3), GetPlayer(1), GetPlayer(2)];

        Player? chosen = SpectatorSwitch.ChoosePlayer(players, watched, Vector3.Zero, next, previous);

        Assert.Equal(expected, chosen?.SessionId);
    }

    [Fact]
    public void WatchedPlayerWhoFallsGivesPlaceToTheClosest()
    {
        Player? chosen = SpectatorSwitch.ChoosePlayer(
            [GetPlayer(1, metres: 50), GetPlayer(3, metres: 10)], watched: 2, Vector3.Zero, next: false, previous: false);

        Assert.Equal(3UL, chosen?.SessionId);
    }

    [Fact]
    public void NobodyIsWatchedWhenNobodyIsLeft()
    {
        Assert.Null(SpectatorSwitch.ChoosePlayer([], watched: 2, Vector3.Zero, next: true, previous: false));
    }

    [Fact]
    public void HeldMouseButtonIsOneClick()
    {
        bool wasDown = false;

        Assert.True(SpectatorSwitch.Edge(down: true, ref wasDown));
        Assert.False(SpectatorSwitch.Edge(down: true, ref wasDown));
        Assert.False(SpectatorSwitch.Edge(down: false, ref wasDown));
        Assert.True(SpectatorSwitch.Edge(down: true, ref wasDown));
    }

    [Fact]
    public void BattleRoyaleWatchesTheTeammatesFirst()
    {
        Player local = new Player { Slot = 0, SessionId = 1 };
        Player downedTeammate = new Player { Slot = 1, SessionId = 2, HealthPoints = 0, CombatState = 1 };
        Player rival = new Player { Slot = 2, SessionId = 3, HealthPoints = 100 };

        List<Player> watchable = BattleRoyaleSpectateModule.GetWatchablePlayers([local, downedTeammate, rival], teammates: [downedTeammate]);

        Assert.Equal([downedTeammate], watchable);
    }

    [Fact]
    public void BattleRoyaleWatchesTheRivalsWhenTheTeamIsDead()
    {
        Player local = new Player { Slot = 0, SessionId = 1, HealthPoints = 100 };
        Player deadTeammate = new Player { Slot = 1, SessionId = 2, HealthPoints = 0 };
        Player rival = new Player { Slot = 2, SessionId = 3, HealthPoints = 100 };
        Player deadRival = new Player { Slot = 3, SessionId = 4, HealthPoints = 0 };

        List<Player> watchable = BattleRoyaleSpectateModule.GetWatchablePlayers([local, deadTeammate, rival, deadRival], teammates: [deadTeammate]);

        Assert.Equal([rival], watchable);
    }

    [Fact]
    public void ArenaKeepsTheLastPlayerWatchedWhenTheRoundIsOver()
    {
        Player first = GetPlayer(2);
        Player second = GetPlayer(3);

        Assert.Equal([second], ArenaSpectateModule.GetWatchablePlayers([first, second], standing: [second], watched: 2));
        Assert.Equal([first], ArenaSpectateModule.GetWatchablePlayers([first, second], standing: [], watched: 2));
        Assert.Empty(ArenaSpectateModule.GetWatchablePlayers([first, second], standing: [], watched: null));
    }

    /// <summary>
    /// A player this far from the one who is out.
    /// </summary>
    private static Player GetPlayer(ulong sessionId, float metres = 10)
    {
        return new Player { Slot = 1, SessionId = sessionId, HealthPoints = 100, Position = new Vector3(metres, 0, 0) };
    }
}
