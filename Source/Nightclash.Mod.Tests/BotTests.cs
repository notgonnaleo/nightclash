using System.Numerics;
using Nightclash.GameApi.Models;
using Nightclash.Mod.Models;
using Nightclash.Mod.Modules;
using Nightclash.Mod.Services;
using Nightclash.Shared.Models;

namespace Nightclash.Mod.Tests;

/// <summary>
/// The bots of a custom match: their places in the room, their team types, and what each goes after.
/// </summary>
public class BotTests
{
    private const ulong OwnId = 76561190000000001;
    private static readonly List<ulong> Bots = BotIds.GetFirst(5);

    [Fact]
    public void BotsTakeEveryPlaceThePlayerLeavesFree()
    {
        List<ulong> players = CustomRoomModule.GetPlayersWithBots([OwnId], size: 4);

        Assert.Equal([OwnId, Bots[0], Bots[1], Bots[2]], players);
        Assert.Equal("Bot 3", BotIds.GetName(Bots[2]));
        Assert.False(BotIds.IsBot(OwnId));
    }

    [Fact]
    public void OurApiKnowsEveryBotOfTheMod()
    {
        List<ulong> bots = BotIds.GetFirst(BotIds.MostBots);

        Assert.All(bots, bot => Assert.Equal(BotIds.GetName(bot), BotSteamId.GetName((long)bot)));
        Assert.All(bots, bot => Assert.True(BotSteamId.IsBot((long)bot)));
        Assert.Equal((ulong)BotSteamId.Last, bots[^1]);
    }

    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(6)]
    public void RoomWithBotsCanStartAlone(int size)
    {
        foreach (RoomMode mode in new[] { RoomMode.Arena, RoomMode.Duo })
        {
            var teams = new RoomTeams();
            teams.Update(CustomRoomModule.GetPlayersWithBots([OwnId], size), mode.TeamCount, mode.PlacesIn(size));

            List<RoomPlayer> players = [.. teams.Players.Select(id => new RoomPlayer(id, "", teams.TeamOf(id)!.Value, id == OwnId))];
            var room = new CustomRoom(100, OwnId, "", false, mode, size, teams, players, []);

            Assert.Equal(size, players.Count);
            Assert.Null(room.Missing());
            Assert.True(room.HasBots);
        }
    }

    [Fact]
    public void SmallerRoomLosesItsLastBots()
    {
        var teams = new RoomTeams();
        teams.Update(CustomRoomModule.GetPlayersWithBots([OwnId], 6), 2, 5);
        teams.Update(CustomRoomModule.GetPlayersWithBots([OwnId], 2), 2, 1);

        Assert.Equal([OwnId, Bots[0]], teams.Players.Order().Reverse());
    }

    [Fact]
    public void FriendWhoEntersTakesABotsPlace()
    {
        const ulong Friend = 76561190000000002;
        var teams = new RoomTeams();
        teams.Update(CustomRoomModule.GetPlayersWithBots([OwnId], 4), 2, 3);
        teams.Update(CustomRoomModule.GetPlayersWithBots([OwnId, Friend], 4), 2, 3);

        Assert.Equal(4, teams.Players.Count());
        Assert.Equal([OwnId, Friend, Bots[0], Bots[1]], teams.Players.OrderByDescending(player => player == OwnId).ThenBy(BotIds.IsBot).ThenBy(player => player));
        Assert.Equal(2, CustomRoomModule.CountPeople(teams));
    }

    [Fact]
    public void RoomFullOfBotsTakesAnotherPlayer()
    {
        RoomTeams seated = RoomTeams.Parse($"{OwnId};{Bots[0]}");

        Assert.False(CustomRoomModule.IsFullWithout(player: 2, seated, size: 2));
        Assert.True(CustomRoomModule.IsFullWithout(player: 2, RoomTeams.Parse($"{OwnId};3"), size: 2));
    }

    [Fact]
    public void GuestChangesPlacesWithABotButNotWithAPlayer()
    {
        RoomTeams withBot = RoomTeams.Parse($"{OwnId},{Bots[0]};2,{Bots[1]}");
        RoomTeams withPlayer = RoomTeams.Parse($"{OwnId};2");

        Assert.Equal(0, CustomRoomModule.GetFreeTeam(withBot, [0], places: 2));
        Assert.True(withBot.Move(2, 0, places: 2, swap: false));
        Assert.Equal(0, withBot.TeamOf(2));
        Assert.Equal(1, withBot.TeamOf(Bots[0]));
        Assert.Equal(0, withBot.TeamOf(OwnId));

        Assert.Null(CustomRoomModule.GetFreeTeam(withPlayer, [0], places: 1));
        Assert.False(withPlayer.Move(2, 0, places: 1, swap: false));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void FriendsAndBotsPlayTogether(bool isBattleRoyale)
    {
        RoomMode mode = isBattleRoyale ? RoomMode.Duo : RoomMode.Arena;
        RoomTeams teams = RoomTeams.Parse($"{OwnId},{Bots[0]};2,{Bots[1]}");
        List<RoomPlayer> players = [.. teams.Players.Select(id => new RoomPlayer(id, "", teams.TeamOf(id)!.Value, id == OwnId))];

        Assert.Null(new CustomRoom(100, OwnId, "", false, mode, 4, teams, players, []).Missing());
    }

    [Fact]
    public void EachPlayersGamePlaysSomeOfTheBots()
    {
        RoomTeams solo = RoomTeams.Parse($"{OwnId};2;{Bots[0]};{Bots[1]};{Bots[2]};{Bots[3]}");

        Dictionary<ulong, ulong> dealt = BotDealer.GetPlayers(solo, [2, OwnId]);

        Assert.Equal([OwnId, 2, OwnId, 2], Bots.Take(4).Select(bot => dealt[bot]));
        Assert.All(BotDealer.GetPlayers(solo, [2]).Values, player => Assert.Equal(2ul, player)); // the other one left
        Assert.Empty(BotDealer.GetPlayers(solo, []));
    }

    [Fact]
    public void BotTeammateIsPlayedByItsPlayersGameAndABotTeamStaysTogether()
    {
        RoomTeams duos = RoomTeams.Parse($"{Bots[0]},{Bots[1]};2,{Bots[2]};{OwnId},{Bots[3]}");

        Dictionary<ulong, ulong> dealt = BotDealer.GetPlayers(duos, [OwnId, 2]);

        Assert.Equal(2ul, dealt[Bots[2]]);
        Assert.Equal(OwnId, dealt[Bots[3]]);
        Assert.Equal(dealt[Bots[0]], dealt[Bots[1]]);
        Assert.Equal(OwnId, BotDealer.GetPlayers(duos, [OwnId])[Bots[2]]); // its player left
    }

    [Fact]
    public void PositionArrivesToTheMeter()
    {
        var sent = new BotPosition { BotIndex = 4, Birth = 0x1007, OnIsland = new Vector3(-812.4f, -35.6f, 1490.2f) };

        (uint key, uint value) = sent.Encode();

        Assert.Equal(new BotPosition { BotIndex = 4, Birth = 7, OnIsland = new Vector3(-812, -36, 1490) }, BotPosition.Decode(key, value));
    }

    [Fact]
    public void DefeatOfABotNamesTheBot()
    {
        const long DiedAt = 1798477200123;

        (uint key, uint value) = BattleRoyaleEndModule.GetDefeatMessage(DiedAt, Bots[4]);

        Assert.Equal(Bots[4], BattleRoyaleEndModule.GetDefeatedBot(key));
        Assert.Equal(DiedAt, BattleRoyaleEndModule.GetDeathTime(key, value));
        Assert.Null(BattleRoyaleEndModule.GetDefeatedBot(BattleRoyaleEndModule.GetDefeatMessage(DiedAt).Key)); // the sender
    }

    [Fact]
    public void AnnouncementArrivesAsItWasSent()
    {
        var sent = new BotAnnouncement { BotIndex = 4, Birth = 300, Round = 7, Level = 15, Character = 90006, PlayerNumber = 3 };

        (uint key, uint value) = sent.Encode();

        Assert.Equal(sent, BotAnnouncement.Decode(key, value));
    }

    [Fact]
    public void EveryBotHasItsOwnPlaceWhereTheGameSendsHealth()
    {
        List<int> places = [];
        for (byte number = 1; number <= SharedBotPlace.LastPlayerNumber; number++)
        {
            places.AddRange(Bots.Select(bot => BotsModule.GetPlace(bot, number, isPlayedHere: true).ListIndex));
        }

        Assert.Equal(places.Count, places.Distinct().Count());
        Assert.All(places, place => Assert.InRange(place, 20, 59));
        Assert.All(places, place => Assert.InRange(place % 10, 4, 9)); // below: the Revenant's family and the Executor's beast
    }

    [Fact]
    public void BotAndPlayerOfOneTeamGetTheSameTeamType()
    {
        RoomTeams mixed = RoomTeams.Parse($"{OwnId},{Bots[0]};2,{Bots[1]}");

        Assert.Equal(TeamType.FirstBotTeam, MatchTeams.GetRivalTeamType(2, mixed, OwnId));
        Assert.Equal(TeamType.FirstBotTeam, MatchTeams.GetRivalTeamType(Bots[1], mixed, OwnId));
    }

    [Fact]
    public void OnlyRivalThereIsKilledTheBotOfAnArenaRound()
    {
        var fallen = new Player { Slot = 6, SessionId = 60 };

        Assert.Equal(1ul, BotsModule.GetArenaKiller(fallen, [GetPlayer(1, 0)])?.Handle);
        Assert.Null(BotsModule.GetArenaKiller(fallen, [GetPlayer(1, 0), GetPlayer(2, 0)]));
    }

    [Fact]
    public void BotsOfOneTeamGetATeamTypeThatIsItsOwnFriend()
    {
        RoomTeams duos = RoomTeams.Parse($"{OwnId},{Bots[0]};{Bots[1]},{Bots[2]};{Bots[3]},{Bots[4]}");

        Assert.Equal(TeamType.FirstBotTeam, MatchTeams.GetRivalTeamType(Bots[1], duos, OwnId));
        Assert.Equal(TeamType.FirstBotTeam, MatchTeams.GetRivalTeamType(Bots[2], duos, OwnId));
        Assert.Equal(TeamType.SecondBotTeam, MatchTeams.GetRivalTeamType(Bots[4], duos, OwnId));
    }

    [Fact]
    public void BotAloneAndPlayersAreIndiscriminate()
    {
        RoomTeams alone = RoomTeams.Parse($"{OwnId};{Bots[0]};2,3");

        Assert.Equal(TeamType.Indiscriminate, MatchTeams.GetRivalTeamType(Bots[0], alone, OwnId));
        Assert.Equal(TeamType.Indiscriminate, MatchTeams.GetRivalTeamType(2, alone, OwnId));
        Assert.Equal(TeamType.Indiscriminate, MatchTeams.GetRivalTeamType(2, teams: null, OwnId));
    }

    [Fact]
    public void ArenaStartsWithRivalsOfAnyBotTeam()
    {
        List<Player> rivals = [GetPlayer(1, 0, TeamType.FirstBotTeam), GetPlayer(2, 0, TeamType.SecondBotTeam)];

        Assert.True(ArenaRoundModule.CanStartFirstRound(rivals, here: 3, expected: 3, waitedMs: 0, isSomeoneLoading: false));
    }

    [Fact]
    public void ExpeditionOfAMatchWithBotsNeedsNoSession()
    {
        var local = new Player { MapId = 1, Team = TeamType.Coop };

        Assert.True(MatchmakingModule.IsExpeditionLoaded(local, SessionRole.None, isAloneWithBots: true));
        Assert.False(MatchmakingModule.IsExpeditionLoaded(local, SessionRole.None));
    }

    [Fact]
    public void BotKeepsItsOpponentUntilAnotherIsClearlyNearer()
    {
        List<Player> rivals = [GetPlayer(1, 20), GetPlayer(2, 18)];

        Assert.Equal(1ul, BotBrain.GetNearest(Vector3.Zero, rivals, current: 1, within: 100));
        Assert.Equal(2ul, BotBrain.GetNearest(Vector3.Zero, rivals, current: null, within: 100));
        Assert.Equal(2ul, BotBrain.GetNearest(Vector3.Zero, [GetPlayer(1, 20), GetPlayer(2, 10)], current: 1, within: 100));
        Assert.Null(BotBrain.GetNearest(Vector3.Zero, rivals, null, within: 5));
    }

    [Fact]
    public void BotFarmsUntilItSeesARival()
    {
        List<Character> enemies = [new Character { Handle = 50, Position = new Vector3(60, 0, 0) }];

        BotGoal farming = BotBrain.GetBattleRoyaleGoal(GetPlayer(9, 0), [GetPlayer(1, 100)], enemies, null, null, isDeathmatch: false, null);
        BotGoal fighting = BotBrain.GetBattleRoyaleGoal(GetPlayer(9, 0), [GetPlayer(1, 30)], enemies, null, null, isDeathmatch: false, 50);

        Assert.Equal(new BotGoal(null, 50), farming);
        Assert.Equal(new BotGoal(null, 1), fighting);
    }

    [Fact]
    public void BotHuntsInTheDeathmatchAndWhenNothingIsLeftToFarm()
    {
        List<Character> enemies = [new Character { Handle = 50, Position = new Vector3(5, 0, 0) }];

        Assert.Equal(1ul, BotBrain.GetBattleRoyaleGoal(GetPlayer(9, 0), [GetPlayer(1, 300)], enemies, null, null, isDeathmatch: true, null).Opponent);
        Assert.Equal(1ul, BotBrain.GetBattleRoyaleGoal(GetPlayer(9, 0), [GetPlayer(1, 300)], [], null, null, isDeathmatch: false, null).Opponent);
    }

    [Fact]
    public void BotGoesBackToItsTeamBeforeItFarms()
    {
        List<Character> enemies = [new Character { Handle = 50, Position = new Vector3(5, 0, 0) }];

        Assert.Equal(8ul, BotBrain.GetBattleRoyaleGoal(GetPlayer(9, 0), [], enemies, GetPlayer(8, 60), null, isDeathmatch: false, null).Opponent);
        Assert.Equal(50ul, BotBrain.GetBattleRoyaleGoal(GetPlayer(9, 0), [], enemies, GetPlayer(8, 20), null, isDeathmatch: false, null).Opponent);
    }

    [Fact]
    public void BotRunsFromTheTide()
    {
        var closing = new TideCircle { Centre = Vector2.Zero, Radius = 200, EndCentre = new Vector2(50, 0), EndRadius = 100 };

        Vector3 refuge = BotBrain.GetRefuge(new Vector3(-180, 7, 0), closing, isDeathmatch: false)!.Value;

        Assert.Equal(-10, refuge.X, tolerance: 0.01f);
        Assert.Equal(7, refuge.Y);
        Assert.Null(BotBrain.GetRefuge(new Vector3(60, 0, 0), closing, isDeathmatch: false));
        Assert.Null(BotBrain.GetRefuge(new Vector3(-100, 0, 0), closing, isDeathmatch: false)); // the tide is still far
        Assert.Null(BotBrain.GetRefuge(new Vector3(-180, 0, 0), null, isDeathmatch: false));
    }

    [Fact]
    public void BotInTheDeathmatchFightsOnWhenTheRivalIsClose()
    {
        var gone = new TideCircle { Centre = Vector2.Zero, Radius = 0, EndCentre = Vector2.Zero, EndRadius = 0 };

        BotGoal close = BotBrain.GetBattleRoyaleGoal(GetPlayer(9, 0), [GetPlayer(1, 5)], [], null, gone, isDeathmatch: true, null);
        BotGoal far = BotBrain.GetBattleRoyaleGoal(GetPlayer(9, 50), [GetPlayer(1, 5)], [], null, gone, isDeathmatch: true, null);

        Assert.Equal(1ul, close.Opponent);
        Assert.Equal(Vector3.Zero, far.Destination);
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(150, 3)]
    [InlineData(840, 12)]
    [InlineData(2000, 12)]
    public void BotLevelsUpWithTime(double seconds, int level)
    {
        Assert.Equal(level, BotBrain.GetBattleRoyaleLevel(seconds));
    }

    [Fact]
    public void BotsStartFarFromThePlayerAndFromEachOther()
    {
        List<Character> enemies = [GetEnemy(20), GetEnemy(150), GetEnemy(-200), GetEnemy(900)];

        Assert.Equal(new Vector3(-200, 0, 0), BotBrain.GetStartPlace(Vector3.Zero, [new Vector3(150, 0, 0)], enemies, null));
        Assert.Null(BotBrain.GetStartPlace(Vector3.Zero, [], [GetEnemy(20), GetEnemy(900)], null));
        Assert.Null(BotBrain.GetStartPlace(Vector3.Zero, [new Vector3(150, 0, 0)], [GetEnemy(160)], null));
    }

    [Fact]
    public void BotGoesAfterThePlayerFromFarAway()
    {
        List<Character> enemies = [new Character { Handle = 50, Position = new Vector3(5, 0, 0) }];
        List<Player> near = [GetLocalPlayer(120), GetPlayer(2, 10)];
        List<Player> far = [GetLocalPlayer(150)];

        Assert.Equal(1ul, BotBrain.GetBattleRoyaleGoal(GetPlayer(9, 0), near, enemies, null, null, isDeathmatch: false, null).Opponent);
        Assert.Equal(50ul, BotBrain.GetBattleRoyaleGoal(GetPlayer(9, 0), far, enemies, null, null, isDeathmatch: false, null).Opponent);
        Assert.Equal(1ul, BotBrain.GetBattleRoyaleGoal(GetPlayer(9, 0), far, enemies, null, null, isDeathmatch: false, current: 1).Opponent);
    }

    [Theory]
    [InlineData(false, 18, true)]
    [InlineData(false, 11, false)]
    [InlineData(true, 11, true)]
    [InlineData(true, 8, false)]
    [InlineData(false, 60, false)]
    public void BotRunsUpToAnOpponentItWouldOnlyCircle(bool isClosingIn, float distance, bool expected)
    {
        Assert.Equal(expected, BotBrain.ShouldCloseIn(isClosingIn, distance));
    }

    [Fact]
    public void HuntingBotComesFromTheSideItWasOn()
    {
        List<Character> enemies = [GetEnemy(30), GetEnemy(100), GetEnemy(-80), GetEnemy(-120), GetEnemy(-300)];

        Assert.Equal(new Vector3(100, 0, 0), BotBrain.GetHuntPlace(Vector3.Zero, new Vector3(400, 0, 0), enemies, null, 100));
        Assert.Equal(-80, BotBrain.GetHuntPlace(Vector3.Zero, new Vector3(-400, 0, 0), [GetEnemy(100), GetEnemy(-80)], null, 100)!.Value.X);
        Assert.Equal(100, BotBrain.GetHuntPlace(Vector3.Zero, new Vector3(-400, 0, 0), [GetEnemy(100)], null, 100)!.Value.X);
        Assert.Null(BotBrain.GetHuntPlace(Vector3.Zero, new Vector3(400, 0, 0), [GetEnemy(30), GetEnemy(300)], null, 100));

        var onALedge = new Character { Handle = 2, Position = new Vector3(100, 15, 0) };
        Assert.Equal(-80, BotBrain.GetHuntPlace(Vector3.Zero, new Vector3(400, 0, 0), [onALedge, GetEnemy(-80)], null, 100)!.Value.X);
    }

    [Theory]
    [InlineData(25, false, true)]
    [InlineData(97, true, true)]
    [InlineData(97, false, false)] // stands on a ledge without a way down
    [InlineData(200, true, false)]
    public void BotKeepsThePlayerBusyWhenItFightsOrComesNearer(float distance, bool isComing, bool expected)
    {
        Assert.Equal(expected, BotBrain.IsOnPlayer(distance, isComing));
    }

    [Theory]
    [InlineData(0, 10000, 60000, true)] // nobody comes
    [InlineData(0, 5000, 60000, false)] // the last one was only just brought
    [InlineData(0, 60000, 10000, false)] // a fight just ended
    [InlineData(1, 30000, 0, false)]
    [InlineData(1, 45000, 0, true)] // a second team joins
    [InlineData(2, 90000, 0, false)]
    public void NextBotIsBroughtWhenThePlayerHasNobodyToFight(int onPlayer, long sinceLastHuntMs, long sinceLastFightMs, bool expected)
    {
        Assert.Equal(expected, BotBrain.ShouldHunt(onPlayer, sinceLastHuntMs, sinceLastFightMs));
    }

    [Fact]
    public void BotIsPutBesideAnEnemyInTheCircleAwayFromTheOthers()
    {
        var circle = new TideCircle { Centre = Vector2.Zero, Radius = 200, EndCentre = new Vector2(50, 0), EndRadius = 60 };
        List<Character> enemies = [GetEnemy(-100), GetEnemy(10), GetEnemy(90)];

        Assert.Equal(90, BotBrain.GetPlaceInCircle(circle, [new Vector3(20, 0, 0)], enemies)!.Value.X);
        Assert.Equal(10, BotBrain.GetPlaceInCircle(circle, [new Vector3(80, 0, 0)], enemies)!.Value.X);
        Assert.Null(BotBrain.GetPlaceInCircle(circle, [], [GetEnemy(-100)]));
    }

    [Fact]
    public void SameGoalIsNotSentAgain()
    {
        var before = new BotGoal(Vector3.Zero, null);

        Assert.False(BotsModule.IsNewGoal(before, new BotGoal(new Vector3(1, 0, 0), null)));
        Assert.True(BotsModule.IsNewGoal(before, new BotGoal(new Vector3(10, 0, 0), null)));
        Assert.True(BotsModule.IsNewGoal(before, new BotGoal(null, 4)));
        Assert.True(BotsModule.IsNewGoal(null, before));
    }

    [Fact]
    public void KillerIsTheRivalWhoHitLast()
    {
        var fallen = new Player { Slot = 6, SessionId = 60, LastAttacker = 1 };

        Assert.Equal(1ul, BotsModule.GetKiller(fallen, [GetPlayer(1, 0), GetPlayer(2, 0)])?.Handle);
        Assert.Null(BotsModule.GetKiller(fallen, [GetPlayer(2, 0)])); // a mob's hit
        Assert.Null(BotsModule.GetKiller(new Player { Slot = 6 }, [GetPlayer(1, 0)]));
    }

    private static Player GetLocalPlayer(float x)
    {
        return new Player { Slot = 0, Handle = 1, SessionId = 1, HealthPoints = 100, Position = new Vector3(x, 0, 0) };
    }

    private static Player GetPlayer(ulong handle, float x, TeamType team = TeamType.Indiscriminate)
    {
        return new Player { Slot = 7, Handle = handle, SessionId = handle + 1000, HealthPoints = 100, Position = new Vector3(x, 0, 0), Team = team };
    }

    private static Character GetEnemy(float x)
    {
        return new Character { Handle = 1, Position = new Vector3(x, 0, 0) };
    }
}
