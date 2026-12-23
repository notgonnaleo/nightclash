using Nightclash.Mod.Models;
using Nightclash.Mod.Modules;

namespace Nightclash.Mod.Tests;

/// <summary>
/// Who can enter a custom match room and stay in it. The player has Steam id 1, the owner 2; the room's data is what the
/// owner's game wrote to its lobby.
/// </summary>
public class RoomEntryTests
{
    private const ulong Player = 1;
    private const ulong Owner = 2;
    private const uint Now = 1000;

    private readonly Dictionary<string, string> room = new Dictionary<string, string>
    {
        [CustomRoomModule.KeyTag] = CustomRoomModule.Tag,
        [CustomRoomModule.KeyProto] = CustomRoomModule.Proto,
        [CustomRoomModule.KeyMode] = RoomMode.Arena.Id,
        [CustomRoomModule.KeyHost] = Owner.ToString(),
        [CustomRoomModule.KeyAlive] = Now.ToString(),
        [CustomRoomModule.KeyState] = CustomRoomModule.Waiting,
        [CustomRoomModule.KeyAccess] = CustomRoomModule.Public,
        [CustomRoomModule.KeySize] = "2",
        [CustomRoomModule.KeyTeams] = "2;",
    };

    [Fact]
    public void PlayerEntersAnOpenRoom()
    {
        Assert.Null(Enter());
    }

    [Fact]
    public void LobbyThatIsNotARoomIsRefused()
    {
        room.Remove(CustomRoomModule.KeyTag);

        Assert.Equal("This room no longer exists", Enter());
    }

    [Theory]
    [InlineData(CustomRoomModule.KeyProto)]
    [InlineData(CustomRoomModule.KeyMode)]
    public void RoomOfAnotherVersionIsRefused(string key)
    {
        room[key] = "from another version";

        Assert.Equal("This room uses a different Nightclash version", Enter());
    }

    [Fact]
    public void RoomWhoseOwnerIsGoneIsRefused()
    {
        // Steam gave the lobby to another player.
        Assert.Equal("This room is closed", Enter(owner: 3));

        // The owner's game closed, and Steam did not notice.
        room[CustomRoomModule.KeyAlive] = (Now - 20).ToString();
        Assert.Equal("This room is closed", Enter());
    }

    [Fact]
    public void RemovedPlayerCannotComeBack()
    {
        room[CustomRoomModule.KeyRemoved] = "5,1";

        Assert.Equal("The owner removed you from this room", Enter());
    }

    [Fact]
    public void RoomInAMatchIsRefused()
    {
        room[CustomRoomModule.KeyState] = CustomRoomModule.GetStartText(1, RoomTeams.Parse("2;3"), Guid.NewGuid());

        Assert.Equal("This room is already in a match", Enter());
    }

    [Fact]
    public void PrivateRoomNeedsAnInvite()
    {
        room[CustomRoomModule.KeyAccess] = CustomRoomModule.Private;

        Assert.Equal("This room is private: you need an invite", Enter(hasInvite: false));
        Assert.Null(Enter(hasInvite: true));
    }

    [Fact]
    public void FullRoomIsRefused()
    {
        room[CustomRoomModule.KeyTeams] = "2;3";

        Assert.Equal("This room is full", Enter());
    }

    [Fact]
    public void PlayerWithAPlaceStaysInAFullRoom()
    {
        RoomTeams seated = RoomTeams.Parse("2;1");

        Assert.False(CustomRoomModule.IsFullWithout(Player, seated, size: 2));
        Assert.True(CustomRoomModule.IsFullWithout(player: 3, seated, size: 2));
    }

    [Fact]
    public void OwnerGivesNoPlaceToAnotherVersionOrWithoutAValidInvite()
    {
        Assert.True(CustomRoomModule.IsLetIn(sameVersion: true, isPrivate: false, hasValidInvite: false));
        Assert.True(CustomRoomModule.IsLetIn(sameVersion: true, isPrivate: true, hasValidInvite: true));
        Assert.False(CustomRoomModule.IsLetIn(sameVersion: true, isPrivate: true, hasValidInvite: false));
        Assert.False(CustomRoomModule.IsLetIn(sameVersion: false, isPrivate: false, hasValidInvite: true));
    }

    [Fact]
    public void GameWithNoSignOfLifeForTwentySecondsIsGone()
    {
        Assert.True(CustomRoomModule.IsAlive(lastSignMs: 1000, now: 20999));
        Assert.False(CustomRoomModule.IsAlive(lastSignMs: 1000, now: 21000));

        Assert.False(CustomRoomModule.IsAbandoned(lastSign: "981", serverTime: Now));
        Assert.True(CustomRoomModule.IsAbandoned(lastSign: "980", serverTime: Now));
        Assert.False(CustomRoomModule.IsAbandoned(lastSign: "", serverTime: Now)); // not written yet
    }

    [Fact]
    public void InviteReadByAFriendIsTheSame()
    {
        Assert.Equal((500UL, "A1B2"), CustomRoomModule.ReadInviteText(CustomRoomModule.GetInviteText(room: 500, invite: "A1B2")));
    }

    [Theory]
    [InlineData("")]
    [InlineData("+connect 1.2.3.4")] // an invite of another game or mod
    [InlineData("nightclash_room=500")]
    [InlineData("nightclash_room=five,A1B2")]
    public void InviteThatIsNotForARoomIsIgnored(string text)
    {
        Assert.Null(CustomRoomModule.ReadInviteText(text));
    }

    private string? Enter(ulong owner = Owner, bool hasInvite = false)
    {
        return CustomRoomModule.GetEntryRefusal(key => room.GetValueOrDefault(key, ""), owner, Player, hasInvite, serverTime: Now);
    }
}
