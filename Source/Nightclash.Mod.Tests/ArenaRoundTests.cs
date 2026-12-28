using Nightclash.GameApi.Models;
using Nightclash.Mod.Modules;
using Nightclash.Shared;
using Nightclash.Shared.Models;

namespace Nightclash.Mod.Tests;

/// <summary>
/// Who wins an Arena round. The local player is never in the lists: `isLocalOut` and `own` are about them. Won and Lost are from
/// their side, and a winner of 0 is the local player or nobody.
/// </summary>
public class ArenaRoundTests
{
    private const ulong Rival = 10;
    private const ulong OtherRival = 11;

    [Theory]
    [InlineData(0, 0, true)] // dead
    [InlineData(0, 1, true)] // down
    [InlineData(681, 1, true)] // down with HP left
    [InlineData(1, 0, false)]
    public void PlayerWhoGoesDownIsOutWhateverTheirHp(uint healthPoints, byte combatState, bool isBeaten)
    {
        Player player = new Player { HealthPoints = healthPoints, MaxHealthPoints = 840, CombatState = combatState };

        Assert.Equal(isBeaten, ArenaRoundModule.IsBeaten(player));
    }

    [Fact]
    public void PlayerStandsUpOnlyOnceTheScoreHidesThem()
    {
        Assert.False(ArenaRoundModule.IsSceneHidden(coveredSinceMs: 0, now: 5000));
        Assert.False(ArenaRoundModule.IsSceneHidden(coveredSinceMs: 5000, now: 5499));
        Assert.True(ArenaRoundModule.IsSceneHidden(coveredSinceMs: 5000, now: 5500));
    }

    [Fact]
    public void RoundGoesOnWhileATeammateFights()
    {
        var result = ArenaRoundModule.TeamsDecided(isLocalOut: true, team: [GetFighter(isOut: false)], against: [GetFighter(isOut: false)]);

        Assert.Null(result);
    }

    [Fact]
    public void TeamWithEveryoneOutLosesTheRound()
    {
        var won = ArenaRoundModule.TeamsDecided(isLocalOut: false, team: [], against: [GetFighter(isOut: true), GetFighter(isOut: true)]);
        var lost = ArenaRoundModule.TeamsDecided(isLocalOut: true, team: [GetFighter(isOut: true)], against: [GetFighter(isOut: false)]);

        Assert.Equal(ArenaRoundModule.Outcome.Won, won?.Outcome);
        Assert.Equal(ArenaRoundModule.Outcome.Lost, lost?.Outcome);
    }

    [Fact]
    public void BothTeamsOutTogetherIsADraw()
    {
        // The verdict waits 0.6 s, so a rival who falls right after the player still counts.
        Assert.False(ArenaRoundModule.IsVerdictDue(teamOutSinceMs: 1000, now: 1599));
        Assert.True(ArenaRoundModule.IsVerdictDue(teamOutSinceMs: 1000, now: 1600));

        var result = ArenaRoundModule.TeamsDecided(isLocalOut: true, team: [], against: [GetFighter(isOut: true)]);

        Assert.Equal(ArenaRoundModule.Outcome.Draw, result?.Outcome);
        Assert.Equal((1, 0), ArenaRoundModule.GetScoreAfter(ArenaRoundModule.Outcome.Draw, localWins: 1, rivalWins: 0));
    }

    [Fact]
    public void PlayerNotSeenForTenSecondsLeft()
    {
        ArenaRoundModule.Fighter fighter = new ArenaRoundModule.Fighter { LastSeenMs = 1000 };

        Assert.False(ArenaRoundModule.HasLeft(fighter, now: 10999));
        Assert.True(ArenaRoundModule.HasLeft(fighter, now: 11000));
    }

    [Fact]
    public void MatchIsWonWhenEveryRivalLeft()
    {
        Assert.True(ArenaRoundModule.EveryRivalLeft(rivalsCame: true, against: []));
        Assert.False(ArenaRoundModule.EveryRivalLeft(rivalsCame: true, against: [GetFighter(isOut: false)]));
    }

    [Fact]
    public void MatchIsNotWonBeforeTheFirstRivalArrives()
    {
        Assert.False(ArenaRoundModule.EveryRivalLeft(rivalsCame: false, against: []));
    }

    [Fact]
    public void TeamWithMoreHpWinsTheOvertime()
    {
        // The local team has 60% on average, the rivals 50%.
        ArenaRoundModule.Outcome won = ArenaRoundModule.JudgeTeams(own: 0.9f, team: [GetFighter(health: 0.3f)], against: [GetFighter(health: 0.5f)]);
        ArenaRoundModule.Outcome lost = ArenaRoundModule.JudgeTeams(own: 0.2f, team: [], against: [GetFighter(health: 0.5f)]);

        Assert.Equal(ArenaRoundModule.Outcome.Won, won);
        Assert.Equal(ArenaRoundModule.Outcome.Lost, lost);
    }

    [Fact]
    public void OvertimeWithAlmostTheSameHpIsADraw()
    {
        ArenaRoundModule.Outcome draw = ArenaRoundModule.JudgeTeams(own: 0.504f, team: [], against: [GetFighter(health: 0.5f)]);
        ArenaRoundModule.Outcome won = ArenaRoundModule.JudgeTeams(own: 0.51f, team: [], against: [GetFighter(health: 0.5f)]);

        Assert.Equal(ArenaRoundModule.Outcome.Draw, draw);
        Assert.Equal(ArenaRoundModule.Outcome.Won, won);
    }

    [Fact]
    public void LastPlayerStandingWinsAFreeForAllRound()
    {
        var localWon = ArenaRoundModule.FreeForAllDecided(isLocalOut: false, against: [GetFighter(isOut: true), GetFighter(isOut: true)]);
        var rivalWon = ArenaRoundModule.FreeForAllDecided(isLocalOut: true, against: [GetFighter(isOut: false, steamId: Rival), GetFighter(isOut: true)]);
        var stillFighting = ArenaRoundModule.FreeForAllDecided(isLocalOut: false, against: [GetFighter(isOut: false), GetFighter(isOut: true)]);

        Assert.Equal((ArenaRoundModule.Outcome.Won, 0UL), localWon);
        Assert.Equal((ArenaRoundModule.Outcome.Lost, Rival), rivalWon);
        Assert.Null(stillFighting);
    }

    [Fact]
    public void FreeForAllRoundWithNobodyStandingIsADraw()
    {
        var result = ArenaRoundModule.FreeForAllDecided(isLocalOut: true, against: [GetFighter(isOut: true), GetFighter(isOut: true)]);

        Assert.Equal((ArenaRoundModule.Outcome.Draw, 0UL), result);
    }

    [Fact]
    public void PlayerWithMostHpWinsTheFreeForAllOvertime()
    {
        ArenaRoundModule.Fighter weaker = GetFighter(health: 0.4f, steamId: Rival);
        ArenaRoundModule.Fighter stronger = GetFighter(health: 0.7f, steamId: OtherRival);

        var localWon = ArenaRoundModule.JudgeFreeForAll(isLocalOut: false, own: 0.9f, against: [weaker, stronger]);
        var rivalWon = ArenaRoundModule.JudgeFreeForAll(isLocalOut: false, own: 0.1f, against: [weaker, stronger]);
        var draw = ArenaRoundModule.JudgeFreeForAll(isLocalOut: false, own: 0.7f, against: [weaker, stronger]);

        Assert.Equal((ArenaRoundModule.Outcome.Won, 0UL), localWon);
        Assert.Equal((ArenaRoundModule.Outcome.Lost, OtherRival), rivalWon);
        Assert.Equal((ArenaRoundModule.Outcome.Draw, 0UL), draw);
    }

    [Fact]
    public void SecondRoundWonWinsTheMatch()
    {
        Assert.Equal((2, 1), ArenaRoundModule.GetScoreAfter(ArenaRoundModule.Outcome.Won, localWins: 1, rivalWins: 1));
        Assert.Equal((1, 2), ArenaRoundModule.GetScoreAfter(ArenaRoundModule.Outcome.Lost, localWins: 1, rivalWins: 1));

        Assert.False(ArenaRoundModule.IsMatchDecided(localWins: 1, rivalWins: 1));
        Assert.True(ArenaRoundModule.IsMatchDecided(localWins: 2, rivalWins: 1));
        Assert.True(ArenaRoundModule.IsMatchDecided(localWins: 1, rivalWins: 2));
    }

    [Fact]
    public void FirstRoundWaitsThirtySecondsForEveryone()
    {
        List<Player> oneRival = [new Player { Slot = 1, Team = TeamType.Indiscriminate }];

        Assert.True(ArenaRoundModule.CanStartFirstRound(oneRival, here: 2, expected: 2, waitedMs: 0, isSomeoneLoading: false));
        Assert.False(ArenaRoundModule.CanStartFirstRound(oneRival, here: 2, expected: 4, waitedMs: 29999, isSomeoneLoading: false));
        Assert.True(ArenaRoundModule.CanStartFirstRound(oneRival, here: 2, expected: 4, waitedMs: 30000, isSomeoneLoading: false));
    }

    [Fact]
    public void FirstRoundWaitsLongerForAPlayerWhoIsLoading()
    {
        List<Player> oneRival = [new Player { Slot = 1, Team = TeamType.Indiscriminate }];

        Assert.False(ArenaRoundModule.CanStartFirstRound(oneRival, here: 2, expected: 4, waitedMs: 45000, isSomeoneLoading: true));
        Assert.True(ArenaRoundModule.CanStartFirstRound(oneRival, here: 4, expected: 4, waitedMs: 45000, isSomeoneLoading: false));
    }

    [Fact]
    public void FirstRoundNeverStartsWithoutARivalToFight()
    {
        List<Player> notMarkedYet = [new Player { Slot = 1, Team = TeamType.Coop }];

        Assert.False(ArenaRoundModule.CanStartFirstRound([], here: 1, expected: 2, waitedMs: 60000, isSomeoneLoading: false));
        Assert.False(ArenaRoundModule.CanStartFirstRound(notMarkedYet, here: 2, expected: 2, waitedMs: 60000, isSomeoneLoading: false));
    }

    [Theory]
    [InlineData(0u, 1000u, true)]
    [InlineData(0u, 990u, true)]
    [InlineData(0u, 989u, false)]
    [InlineData(1u, 1000u, false)] // down
    public void PlayerStandsWithFullHpBeforeTheRound(uint combatState, uint healthPoints, bool isReady)
    {
        Player player = new Player { CombatState = (byte)combatState, HealthPoints = healthPoints, MaxHealthPoints = 1000 };

        Assert.Equal(isReady, ArenaStartModule.IsStandingWithFullHealth(player));
    }

    [Theory]
    [InlineData(MatchMode.Arena, MapIds.RaidersTourney, true)]
    [InlineData(MatchMode.FreeForAll, MapIds.RaidersTourney, true)]
    [InlineData(MatchMode.Arena, MapIds.Roundtable, false)] // the card is chosen, the match has not started
    [InlineData(MatchMode.BattleRoyale, MapIds.RaidersTourney, false)]
    public void StaminaIsAlwaysSpentInTheArena(MatchMode mode, uint mapId, bool hasCost)
    {
        Assert.Equal(hasCost, ArenaModule.HasStaminaCostOutOfBattle(mode, new Player { MapId = mapId }));
    }

    [Theory]
    [InlineData(500u, 1000, 480u)] // 2% of the maximum HP per second
    [InlineData(500u, 1, 499u)]
    [InlineData(10u, 1000, 0u)]
    public void OvertimeDrainsTheHp(uint healthPoints, long elapsedMs, uint left)
    {
        Player player = new Player { HealthPoints = healthPoints, MaxHealthPoints = 1000 };

        Assert.Equal(left, ArenaRoundModule.GetDrainedHealthPoints(player, elapsedMs));
    }

    [Theory]
    [InlineData(0, 180u)]
    [InlineData(1, 180u)]
    [InlineData(1000, 179u)]
    [InlineData(179999, 1u)]
    [InlineData(180000, 60u)] // the overtime has its own minute
    [InlineData(200000, 40u)]
    [InlineData(240000, 0u)]
    [InlineData(250000, 0u)]
    public void RoundClockCountsThreeMinutesDownThenTheOvertime(long foughtMs, uint seconds)
    {
        Assert.Equal(seconds, ArenaRoundModule.GetSecondsLeft(foughtMs));
    }

    [Fact]
    public void KillerIsWhoHitLastElseTheOnlyRival()
    {
        Player first = new Player { Slot = 1, Handle = 11 };
        Player second = new Player { Slot = 2, Handle = 12 };

        Assert.Equal(second, ArenaRoundModule.KillerOf(new Player { LastAttacker = 12 }, [first, second]));
        Assert.Equal(first, ArenaRoundModule.KillerOf(new Player(), [first]));
        Assert.Null(ArenaRoundModule.KillerOf(new Player(), [first, second]));
    }

    [Fact]
    public void UltimateIsFilledOnceAndNeverRecharges()
    {
        // Not full when the round starts: it is filled.
        Assert.Equal((false, null, 100f), ArenaRoundModule.GetUltimate(charge: 40, needed: 100, seenFull: false, lowSinceUsed: null));
        // Full: it is left alone.
        Assert.Equal((true, null, null), ArenaRoundModule.GetUltimate(charge: 100, needed: 100, seenFull: false, lowSinceUsed: null));
        // Used: it goes down, and whatever it gains is taken back.
        Assert.Equal((true, 70f, null), ArenaRoundModule.GetUltimate(charge: 70, needed: 100, seenFull: true, lowSinceUsed: null));
        Assert.Equal((true, 0f, null), ArenaRoundModule.GetUltimate(charge: 0, needed: 100, seenFull: true, lowSinceUsed: 70));
        Assert.Equal((true, 0f, 0f), ArenaRoundModule.GetUltimate(charge: 15, needed: 100, seenFull: true, lowSinceUsed: 0));
    }

    [Fact]
    public void RoundWaitsForEveryPlayerWhoDidNotSayTheyAreReady()
    {
        Player ready = new Player { Slot = 1, SteamId = Rival };
        Player silent = new Player { Slot = 2, SteamId = OtherRival };
        Player unknown = new Player { Slot = 3 }; // the Steam id is not loaded yet
        Dictionary<ulong, uint> readyRounds = new Dictionary<ulong, uint> { [Rival] = 1 };

        Assert.Equal([silent, unknown], ArenaStartModule.GetPlayersNotReady([ready, silent, unknown], readyRounds, round: 1));
        Assert.Empty(ArenaStartModule.GetPlayersNotReady([], readyRounds, round: 1));
    }

    [Fact]
    public void ReadyForARoundDoesNotCountForTheNext()
    {
        Player rival = new Player { Slot = 1, SteamId = Rival };
        Dictionary<ulong, uint> readyRounds = new Dictionary<ulong, uint> { [Rival] = 1 };

        Assert.Equal([rival], ArenaStartModule.GetPlayersNotReady([rival], readyRounds, round: 2));
    }

    [Theory]
    [InlineData(0, 3)]
    [InlineData(999, 3)]
    [InlineData(1000, 2)]
    [InlineData(2000, 1)]
    [InlineData(2999, 1)]
    [InlineData(3000, 0)] // fight
    [InlineData(9000, 0)]
    public void CountdownGoesThreeTwoOneFight(long elapsedMs, int count)
    {
        Assert.Equal(count, ArenaStartModule.GetCountdown(elapsedMs));
    }

    [Theory]
    [InlineData(0, 0, 1, ArenaCountdown.FirstRoundTextId)]
    [InlineData(1, 0, 2, ArenaCountdown.MatchPointTextId)]
    [InlineData(0, 1, 2, ArenaCountdown.MatchPointTextId)]
    [InlineData(1, 1, 3, ArenaCountdown.FinalRoundTextId)]
    public void CountdownSaysWhenTheRoundCanEndTheMatch(int localWins, int rivalWins, int round, int textId)
    {
        Assert.Equal(textId, ArenaRoundModule.GetRoundTitle(round, [localWins, rivalWins]));
    }

    [Theory]
    [InlineData(ArenaCountdown.FirstRoundTextId, ArenaCountdown.RoundSoundId)]
    [InlineData(ArenaCountdown.FirstRoundTextId + 1, ArenaCountdown.RoundSoundId)]
    [InlineData(ArenaCountdown.MatchPointTextId, ArenaCountdown.DecisiveRoundSoundId)]
    [InlineData(ArenaCountdown.FinalRoundTextId, ArenaCountdown.DecisiveRoundSoundId)]
    public void RoundThatCanEndTheMatchHasItsOwnSound(int titleTextId, int soundId)
    {
        Assert.Equal(soundId, ArenaRoundModule.GetRoundSound(titleTextId));
    }

    [Fact]
    public void FreeForAllRoundIsTheFinalOneOnlyWhenEveryoneCanWin()
    {
        Assert.Equal(ArenaCountdown.MatchPointTextId, ArenaRoundModule.GetRoundTitle(3, [1, 1, 0]));
        Assert.Equal(ArenaCountdown.FinalRoundTextId, ArenaRoundModule.GetRoundTitle(4, [1, 1, 1]));
    }

    [Fact]
    public void ScoreNamesTheRivalWithTheMostRounds()
    {
        const ulong Other = Rival + 1;

        Assert.Equal(Rival, ArenaRoundModule.GetNamedRival(new() { [Rival] = 0 }));
        Assert.Equal(Other, ArenaRoundModule.GetNamedRival(new() { [Rival] = 0, [Other] = 1 }));
        Assert.Equal(0ul, ArenaRoundModule.GetNamedRival(new() { [Rival] = 1, [Other] = 1 }));
        Assert.Equal(0ul, ArenaRoundModule.GetNamedRival([]));
    }

    [Fact]
    public void FreeForAllScoreHasTheSameOrderOnEveryScreen()
    {
        const ulong Other = Rival + 1;
        const ulong Third = Rival + 2;

        Assert.Equal([Other, Third, Rival], ArenaRoundModule.GetPlayersByWins(new() { [Third] = 1, [Rival] = 0, [Other] = 1 }));
        Assert.Equal([Other, Third, Rival], ArenaRoundModule.GetPlayersByWins(new() { [Other] = 1, [Rival] = 0, [Third] = 1 }));
    }

    [Fact]
    public void FreeForAllScoreSplitsManyPlayersInTwoLines()
    {
        Assert.Equal(["A 1   ·   B 1   ·   C 0   ·   D 0"], ArenaRoundModule.GetPlayerLines(["A 1", "B 1", "C 0", "D 0"]));
        Assert.Equal(["A 1   ·   B 1   ·   C 0", "D 0   ·   E 0"], ArenaRoundModule.GetPlayerLines(["A 1", "B 1", "C 0", "D 0", "E 0"]));
    }

    /// <summary>
    /// Four players with the longest names the score shows: a line longer than its placeholder would be cut.
    /// </summary>
    [Fact]
    public void LongestFreeForAllLineFitsItsPlaceholder()
    {
        string player = $"{ArenaRoundModule.GetShortName(new string('W', 30))} 1";
        string line = ArenaRoundModule.GetPlayerLines([player, player, player, player]).Single();

        Assert.True(line.Length <= FreeForAllScoreScreen.PlaceholderLength - 2);
    }

    [Fact]
    public void LongNameIsCutOnTheScore()
    {
        Assert.Equal("12345678901234", ArenaRoundModule.GetShortName("12345678901234"));
        Assert.Equal("1234567890123.", ArenaRoundModule.GetShortName("123456789012345"));
    }

    [Theory]
    [InlineData(15u, 1000u, false)]
    [InlineData(14u, 1000u, true)]
    [InlineData(15u, 999u, true)]
    public void PlayerKeepsTheArenasLevelAndHp(uint level, uint maxHealthPoints, bool hasSlipped)
    {
        Stats stats = new Stats { Level = level, MaxHealthPoints = maxHealthPoints };

        Assert.Equal(hasSlipped, ArenaLoadoutModule.HasLevelSlipped(stats, heldMaxHp: 1000));
    }

    /// <summary>
    /// `health`: the share of their maximum HP, 1 = full.
    /// </summary>
    private static ArenaRoundModule.Fighter GetFighter(bool isOut = false, float health = 1f, ulong steamId = 0)
    {
        return new ArenaRoundModule.Fighter { SteamId = steamId, IsOut = isOut, IsUp = !isOut, Health = health };
    }
}
