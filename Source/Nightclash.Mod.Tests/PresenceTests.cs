using Nightclash.GameApi.Models;
using Nightclash.Mod.Models;
using Nightclash.Mod.Modules;
using Nightclash.Shared;
using Nightclash.Shared.Models;

namespace Nightclash.Mod.Tests;

/// <summary>
/// What the player is doing, as our API is told, and when it is told.
/// </summary>
public class PresenceTests
{
    private static readonly Player AtTheRoundtable = new Player { MapId = MapIds.Roundtable };
    private static readonly Player InAnExpedition = new Player { MapId = 0x3C2B2600 };

    [Theory]
    [InlineData(false, PresenceState.Searching)]
    [InlineData(true, PresenceState.InMatch)]
    public void SearchBecomesAMatchWhenThePlayersAreFound(bool matched, PresenceState state)
    {
        var presence = PresenceModule.GetPresence((MatchMode.BattleRoyale, 2, matched), AtTheRoundtable, MatchMode.None, room: null);

        Assert.Equal((state, MatchMode.BattleRoyale, 2), presence);
    }

    [Fact]
    public void MatchThePlayerStartedAloneCounts()
    {
        var presence = PresenceModule.GetPresence(activity: null, InAnExpedition, MatchMode.BattleRoyale, room: null);

        Assert.Equal((PresenceState.InMatch, MatchMode.BattleRoyale, null), presence);
    }

    [Fact]
    public void NormalExpeditionIsTheMenu()
    {
        Assert.Equal((PresenceState.Menu, null, null), PresenceModule.GetPresence(null, InAnExpedition, MatchMode.None, room: null));
        Assert.Equal((PresenceState.Menu, null, null), PresenceModule.GetPresence(null, AtTheRoundtable, MatchMode.Arena, room: null));
        Assert.Equal((PresenceState.Menu, null, null), PresenceModule.GetPresence(null, local: null, MatchMode.None, room: null));
    }

    [Fact]
    public void RoomHasItsModeAndItsTeamSize()
    {
        var duo = PresenceModule.GetPresence(null, AtTheRoundtable, MatchMode.None, GetRoom(RoomMode.Duo, size: 6));
        var arena = PresenceModule.GetPresence(null, AtTheRoundtable, MatchMode.None, GetRoom(RoomMode.Arena, size: 4));

        Assert.Equal((PresenceState.InRoom, MatchMode.BattleRoyale, 2), duo);
        Assert.Equal((PresenceState.InRoom, MatchMode.Arena, 2), arena);
    }

    [Theory]
    [InlineData(true, false, 0, true)] // the first one
    [InlineData(false, true, 4999, false)]
    [InlineData(false, true, 5000, true)]
    [InlineData(false, false, 119999, false)]
    [InlineData(false, false, 120000, true)]
    public void HeartbeatGoesOnAChangeOrEveryTwoMinutes(bool isFirst, bool hasChanged, long sinceLastMs, bool isDue)
    {
        Assert.Equal(isDue, PresenceModule.IsHeartbeatDue(isFirst, hasChanged, sinceLastMs));
    }

    private static CustomRoom GetRoom(RoomMode mode, int size)
    {
        return new CustomRoom(
            Lobby: 100,
            Owner: 1,
            OwnerName: "Leo",
            IsPrivate: false,
            Mode: mode,
            Size: size,
            Teams: new RoomTeams(),
            Players: [],
            Away: []);
    }
}
