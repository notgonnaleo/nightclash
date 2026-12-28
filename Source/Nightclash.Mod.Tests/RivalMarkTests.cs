using Nightclash.GameApi.Models;
using Nightclash.Mod.Modules;

namespace Nightclash.Mod.Tests;

/// <summary>
/// The team type each player gets in a match, and which players the HUD hides. A rival's team type is Indiscriminate.
/// </summary>
public class RivalMarkTests
{
    [Fact]
    public void PlayerOfAnotherTeamBecomesARival()
    {
        TeamType? team = PvpModule.GetNewTeam(GetPlayer(TeamType.Coop), isTeammate: false, directArena: false);

        Assert.Equal(TeamType.Indiscriminate, team);
    }

    [Fact]
    public void TeammateStaysInCoop()
    {
        Assert.Null(PvpModule.GetNewTeam(GetPlayer(TeamType.Coop), isTeammate: true, directArena: false));
    }

    [Fact]
    public void PlayerStillLoadingIsNotMarkedYet()
    {
        Player loading = GetPlayer(TeamType.Coop, steamId: 0);

        Assert.Null(PvpModule.GetNewTeam(loading, isTeammate: false, directArena: false));
    }

    [Fact]
    public void RivalIsMarkedOnlyOnce()
    {
        Assert.Null(PvpModule.GetNewTeam(GetPlayer(TeamType.Indiscriminate), isTeammate: false, directArena: true));
    }

    [Fact]
    public void RoundtableTeamIsReplacedOnlyInTheArena()
    {
        Player player = GetPlayer(TeamType.RoundtablePlayer);

        Assert.Equal(TeamType.Coop, PvpModule.GetNewTeam(player, isTeammate: true, directArena: true));
        Assert.Equal(TeamType.Indiscriminate, PvpModule.GetNewTeam(player, isTeammate: false, directArena: true));
        Assert.Null(PvpModule.GetNewTeam(player, isTeammate: false, directArena: false));
    }

    [Theory]
    [InlineData(TeamType.Coop, TeamType.Indiscriminate, true)] // marked just now
    [InlineData(TeamType.Indiscriminate, null, true)] // marked before
    [InlineData(TeamType.Coop, null, false)] // a teammate, or still loading
    [InlineData(TeamType.RoundtablePlayer, TeamType.Coop, false)] // a teammate arriving in the arena
    public void OnlyARivalsBeastAndFamilyBecomeRivals(TeamType team, TeamType? newTeam, bool expected)
    {
        Assert.Equal(expected, PvpModule.IsRival(GetPlayer(team), newTeam));
    }

    [Theory]
    [InlineData(TeamType.RoundtablePlayer, true)] // the Executor's beast
    [InlineData(TeamType.SpiritSummon, true)] // the Revenant's family
    [InlineData(TeamType.Indiscriminate, false)] // changed before
    [InlineData(TeamType.Enemy, false)] // one we do not understand
    public void CompanionIsChangedOnlyWhileItHasItsFirstTeam(TeamType team, bool expected)
    {
        Assert.Equal(expected, PvpModule.IsFriendOfEveryPlayer(team));
    }

    [Fact]
    public void OnlyRivalsAreHiddenFromTheHud()
    {
        Player local = new Player { Slot = 0, Handle = 10, Team = TeamType.Coop, Stats = new Stats { MarkerOwnerId = 1 } };
        Player teammate = new Player { Slot = 1, Handle = 11, Team = TeamType.Coop, Stats = new Stats { MarkerOwnerId = 2 } };
        Player rival = new Player { Slot = 2, Handle = 12, Team = TeamType.Indiscriminate, Stats = new Stats { MarkerOwnerId = 3 } };

        var hidden = RivalHudModule.GetHiddenPlayers([local, teammate, rival], local);

        Assert.Equal([12UL], hidden.Handles);
        Assert.Equal([(ushort)3], hidden.MapIds);
    }

    [Theory]
    [InlineData(0u)] // not loaded
    [InlineData(1u)] // the local player's own
    [InlineData(65535u)]
    [InlineData(70000u)] // too large for an id
    public void MarkerIdThatIsNotTheRivalsIsNotHidden(uint markerOwnerId)
    {
        Player local = new Player { Slot = 0, Handle = 10, Team = TeamType.Coop, Stats = new Stats { MarkerOwnerId = 1 } };
        Player rival = new Player { Slot = 1, Handle = 12, Team = TeamType.Indiscriminate, Stats = new Stats { MarkerOwnerId = markerOwnerId } };

        var hidden = RivalHudModule.GetHiddenPlayers([local, rival], local);

        Assert.Equal([12UL], hidden.Handles);
        Assert.Empty(hidden.MapIds);
    }

    private static Player GetPlayer(TeamType team, ulong steamId = 2)
    {
        return new Player { Slot = 1, SteamId = steamId, Team = team };
    }
}
