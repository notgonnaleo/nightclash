# Unit tests

The catalog of what is worth a unit test, one section per project. A unit test sets up a situation, asks one rule and checks the answer.

- **Entity:** the class or rule under test.
- **Scenario:** the situation, one per test.
- **Acceptance criteria:** what must be true for the test to pass.
- **Test:** the name of the test, filled in once it is written. Empty = not written yet.

## Nightclash.Mod

The tests are in `Source/Nightclash.Mod.Tests`. Run them in the Test Explorer, or with `dotnet test Source/Nightclash.Mod.Tests`.

These tests run without the game. Not here: anything that reads or changes the game (reading HP or a position from memory, hooks),
Steam calls, menus and toasts. Those are tested by playing.

| Entity | Scenario | Acceptance criteria | Test |
|---|---|---|---|
| Player | HP is 0 and the player is not downed | `IsDead` is true | `PlayerWithNoHpIsDead` |
| Player | HP is 0 and the player is downed | `IsDead` is false | `DownedPlayerIsNotDead` |
| Player | HP is above 0 | `IsDead` is false | `PlayerWithHpIsNotDead` |
| Player | The player's map is the Roundtable | `IsPlayerAtRoundtable` is true | `PlayerInTheRoundtableMapIsAtTheRoundtable` |
| InventoryItem | The item is a weapon | Only `IsWeapon` is true | `WeaponIsOnlyAWeapon` |
| InventoryItem | The item is a talisman | Only `IsTalisman` is true | `TalismanIsOnlyATalisman` |
| InventoryItem | The item is a normal consumable | `IsGoods` is true, `IsFlask` and `IsSystemGoods` are false | `ConsumableIsNotTheFlaskAndNotASystemItem` |
| InventoryItem | The item is the starting flask | `IsFlask` is true | `FlaskIsTheFlask` |
| InventoryItem | The item is a relic, murk or a key | `IsSystemGoods` is true | `RelicsAndKeysAreSystemItems` |
| Scoreboard | A rival kills a player | The victim gets 1 death, the rival gets 1 kill | `KillGivesADeathToTheVictimAndAKillToTheRival` |
| Scoreboard | A player dies to a mob or a fall | The victim gets 1 death, nobody gets a kill | `DeathToAMobGivesNobodyAKill` |
| Scoreboard | A player is their own killer | The player gets 1 death and no kill | `PlayerNeverGetsAKillForTheirOwnDeath` |
| Scoreboard | The Status page shows each player | Its note says You, Teammate or Eliminated | `StatusPageSaysWhoEachPlayerIs` |
| Scoreboard | The Status page shows a rival | Their equipment is hidden, a teammate's is not | `StatusPageHidesOnlyTheEquipmentOfARival` |
| Scoreboard | 1 kill, 2 kills | "1 kill", "2 kills" | `StatusPageCountsOneKillAndManyKills` |
| Loadout | Valid weapons and consumables | Accepted | `ValidLoadoutIsAccepted` |
| Loadout | Two weapons in the same hand slot | Refused | `TwoWeaponsInTheSameHandSlotAreRefused` |
| Loadout | A weapon in a hand slot that does not exist | Refused | `WeaponInAHandSlotThatDoesNotExistIsRefused` |
| Loadout | The flask is one of the quick items | Refused | `FlaskAsAQuickItemIsRefused` |
| Loadout | A consumable with quantity 0 or 1000 | Refused | `QuantityTheGameDoesNotAllowIsRefused` |
| Loadout | The same consumable in two slots, same quantity | Accepted | `SameConsumableInTwoSlotsIsAccepted` |
| Loadout | The same consumable in two slots, different quantities | Refused | `SameConsumableWithTwoQuantitiesIsRefused` |
| Loadout | Two loadouts with the same weapons listed in another order | They count as the same loadout | `OrderOfTheWeaponsDoesNotChangeTheLoadout` |
| Loadout | Reading an inventory with the flask in a quick slot | The flask is not part of the loadout | `FlaskIsNotReadIntoTheLoadout` |
| Loadout | Reading an inventory in the middle of a change (quantity above 999) | No loadout: it is read again later | `InventoryInTheMiddleOfAChangeGivesNoLoadout` |
| Loadout | One of the weapons is the empty hand | Refused | `EmptyHandIsNotAWeapon` |
| Loadout | 18 and 19 quick items | 18 are accepted, 19 are refused | `LoadoutHasAtMostEighteenQuickItems` |
| Loadout | A name with more than 32 letters, only spaces, or `<` and `>` | Refused | `OnlyANameThePlayerCanTypeIsAccepted` |
| Loadout | The new loadout with the flask in the pouch | 17 quick items fit, 18 do not | `FlaskKeepsItsPlaceInThePouch` |
| Loadout | A loadout is put on over another one | The old weapons and consumables leave, each stack once, never the flask | `NewLoadoutTakesTheOldWeaponsAndConsumablesAway` |
| RoomTeams | Two players enter a room with two teams | One player in each team | `TwoPlayersEnterDifferentTeams` |
| RoomTeams | A player leaves | The others keep their team | `OthersKeepTheirTeamWhenAPlayerLeaves` |
| RoomTeams | More players than places | The extra player has no team | `PlayerWithoutAPlaceHasNoTeam` |
| RoomTeams | A player moves to a team with a free place | The player is in the new team | `PlayerMovesToATeamWithAFreePlace` |
| RoomTeams | A player moves to a full team, without swap | Refused, nobody changes team | `MoveToAFullTeamIsRefused` |
| RoomTeams | A player moves to a full team, with swap | The two players change places | `MoveToAFullTeamWithSwapChangesPlaces` |
| RoomTeams | The teams are written to the lobby and read back | The teams are the same | `TeamsReadFromTheLobbyAreTheSame` |
| RoomTeams | A player moves to a team that does not exist, or to their own | Refused | `MoveToATeamThatDoesNotExistIsRefused` |
| RoomTeams | The room changes to teams with fewer places | Who lost their place gets a free one | `PlayerWhoLostTheirPlaceGetsAFreeOne` |
| RoomTeams | There are places nobody took yet | They count for the smaller team first | `OpenPlacesGoToTheSmallerTeamFirst` |
| RoomTeams | The lobby's text has unreadable ids | They are left out | `UnreadableIdsInTheLobbyAreLeftOut` |
| CustomRoom | The owner is alone | Cannot start: waiting for a rival | `RoomWithOnlyTheOwnerCannotStart` |
| CustomRoom | Everyone is in the same team | Cannot start | `RoomWithEveryoneInOneTeamCannotStart` |
| CustomRoom | A player is not back from the last match | Cannot start, the message names that player | `RoomWaitsForAPlayerStillInTheLastMatch` |
| CustomRoom | Players in two teams, everyone back | Can start | `RoomWithTwoTeamsCanStart` |
| CustomRoom | Any Battle Royale split, or Free-for-All | There are exactly 6 places | `BattleRoyaleSplitsSixPlayers` |
| CustomRoom | An Arena room of any size | A team can have everyone but one player | `ArenaRoomAllowsAnySplitThatLeavesARival` |
| CustomRoom | The owner changes the match | Arena, Battle Royale, Free-for-All, Arena again | `MatchButtonGoesThroughEveryModeAndComesBack` |
| CustomRoom | The owner changes the split | Solo, Duo, Trio, Solo again | `SplitButtonStaysInTheSameMatch` |
| CustomRoom | Each mode on the room's screen | It has its own name and goal | `EachModeHasItsNameAndItsGoal` |
| CustomRoom | A mode where everyone is alone | Nobody picks a team | `PlayersPickATeamOnlyInAModeWithTeammates` |
| CustomRoom | The lobby has a mode this version does not know | No mode is found | `ModeIsFoundByTheTextOfTheLobby` |
| QueuePacking | Duo: a party of 2 and two solo players | The party is one team, the two solo players are the other | `PartyStaysTogetherAndSoloPlayersFillTheOtherTeam` |
| QueuePacking | The same parties in another order | The same teams | `OrderOfThePartiesDoesNotChangeTheTeams` |
| QueuePacking | Trio: three parties of 2 for two teams | No match: a party is never split | `PartyIsNeverSplit` |
| QueuePacking | A party larger than the team | No match | `PartyLargerThanTheTeamDoesNotFit` |
| QueuePacking | The parties do not fit | The highest party id is sent away, never the queue owner's | `HighestPartyIsSentAwayButNeverTheOwners` |
| QueuePacking | A new party wants to come in | Only if it still fits in a team | `QueueTakesOnlyAPartyThatStillFits` |
| QueuePacking | Battle Royale Duo: two parties of 2 and two solo players | Three teams, the two solo players together | `BattleRoyaleDuoFillsThreeTeams` |
| QueuePacking | The teams are ready | Every player is in the team of their party | `EveryPlayerGoesToTheTeamOfTheirParty` |
| QueuePacking | Free-for-All: 7 players for 6 places | The highest party id is sent away | `FreeForAllCountsOnlyPlayers` |
| QueuePacking | Free-for-All starts | Every player is a team of their own | `FreeForAllPlayersAreEachATeam` |
| QueuePacking | Only the queue owner's party is there and it does not fit | It stays | `OwnersPartyStaysEvenWhenItDoesNotFit` |
| IslandMap | Five position reads in a row agree | The island's position is known | `FiveReadsThatAgreeGiveTheIslandsPosition` |
| IslandMap | An old position read in the middle of a match | The island's position does not change | `OldPositionDoesNotMoveTheIsland` |
| IslandMap | A position far from the island | Not walkable | `PositionFarFromTheIslandIsNotWalkable` |
| IslandMap | The hawk's ride from a place on the island, and from the sea | Only the first ends on land | `HawkRideOverTheIslandEndsOnLand` |
| Console | A cheat command with `sv_cheats` 0 | The command does not run | `CheatDoesNotRunWithCheatsOff` |
| Console | A cheat command behind an alias with `sv_cheats` 0 | The command does not run | `CheatBehindAnAliasDoesNotRunWithCheatsOff` |
| Console | An argument in quotes | It arrives as one argument, with its spaces | `QuotedArgumentKeepsItsSpaces` |
| Console | A cheat command with `sv_cheats` 1 | The command runs | `CheatRunsWithCheatsOn` |
| Console | Two commands with `;` and a comment with `//` | Both run, the comment does not | `LineCanHoldManyCommandsAndAComment` |
| Console | An alias that calls itself | It stops with a message | `AliasThatCallsItselfStops` |
| Console | An alias with the name of a command | Refused | `AliasCannotTakeTheNameOfACommand` |
| Console | `wait` between two commands | The second one runs on the next tick | `WaitLeavesTheRestForTheNextTick` |
| Console | A variable is read, changed, and given an invalid value | The invalid value is refused | `VariableIsReadAndChanged` |
| Console | The first letters of a name | Every command, variable and alias that starts with them | `NamesAreCompletedFromTheirFirstLetters` |
| Console | A command that does not exist | A message says so | `UnknownCommandIsToldToThePlayer` |
| Console | A command that fails | A message says why, the next command runs | `CommandThatFailsDoesNotStopTheNext` |
| Arena round | One player of a team is out, a teammate still fights | The round goes on | `RoundGoesOnWhileATeammateFights` |
| Arena round | A player goes down, also with HP left | They are out of the round | `PlayerWhoGoesDownIsOutWhateverTheirHp` |
| Arena round | A fallen player at the end of a round | Stands up only once the score hides them (0.5 s) | `PlayerStandsUpOnlyOnceTheScoreHidesThem` |
| Arena round | Every player of a team is out | The other team wins the round | `TeamWithEveryoneOutLosesTheRound` |
| Arena round | Both teams are out within 0.6 s | Draw: nobody scores, the round is played again | `BothTeamsOutTogetherIsADraw` |
| Arena round | A player is not seen for 10 s | They left: their team plays on without them | `PlayerNotSeenForTenSecondsLeft` |
| Arena round | Every rival left | The match is won | `MatchIsWonWhenEveryRivalLeft` |
| Arena round | The overtime ends with both teams standing | The team with more HP (average, in percent) wins | `TeamWithMoreHpWinsTheOvertime` |
| Arena round | The overtime ends with less than 0.5% of HP between the teams | Draw | `OvertimeWithAlmostTheSameHpIsADraw` |
| Arena round | Free-for-All: one player still stands | That player wins the round | `LastPlayerStandingWinsAFreeForAllRound` |
| Arena round | A side wins its second round | That side wins the match | `SecondRoundWonWinsTheMatch` |
| Arena round | Nobody has arrived yet | The match is not won | `MatchIsNotWonBeforeTheFirstRivalArrives` |
| Arena round | Free-for-All: nobody stands | Draw | `FreeForAllRoundWithNobodyStandingIsADraw` |
| Arena round | Free-for-All: the overtime ends with two or more standing | The player with the most HP wins, a tie is a draw | `PlayerWithMostHpWinsTheFreeForAllOvertime` |
| Arena round | Not everyone arrived | The first round waits 30 s for them | `FirstRoundWaitsThirtySecondsForEveryone` |
| Arena round | No rival is here, or not marked as one yet | The first round does not start | `FirstRoundNeverStartsWithoutARivalToFight` |
| Arena round | A player before the round | Ready when standing with at least 99% of their HP | `PlayerStandsWithFullHpBeforeTheRound` |
| Arena round | Arena or Free-for-All, inside the arena | Stamina is always spent; anywhere else the game's own rule stays | `StaminaIsAlwaysSpentInTheArena` |
| Arena round | The overtime | Takes 2% of the maximum HP per second, never below 0 | `OvertimeDrainsTheHp` |
| Arena round | The round's clock | Counts down from 180 s and stays at 0 in the overtime | `RoundClockCountsThreeMinutesDown` |
| Arena round | The player falls | The killer is who hit last, else the only rival, else nobody | `KillerIsWhoHitLastElseTheOnlyRival` |
| Arena round | The ultimate | Filled once per round; after it is used it never recharges | `UltimateIsFilledOnceAndNeverRecharges` |
| Arena round | Not every player said they are ready | The round waits for the ones who did not | `RoundWaitsForEveryPlayerWhoDidNotSayTheyAreReady` |
| Arena round | A player was ready for the last round | They must say it again for the next one | `ReadyForARoundDoesNotCountForTheNext` |
| Arena round | Everyone is ready | 3, 2, 1, one second each, then fight | `CountdownGoesThreeTwoOneFight` |
| Arena round | One side is a round away from winning the match | The countdown says "MATCH POINT", or "FINAL ROUND" when both are | `CountdownSaysWhenTheRoundCanEndTheMatch` |
| Arena round | The countdown says "MATCH POINT" or "FINAL ROUND" | It has another sound than a normal round | `RoundThatCanEndTheMatchHasItsOwnSound` |
| Arena round | Free-for-All: some players are a round away | "FINAL ROUND" only when every player is | `FreeForAllRoundIsTheFinalOneOnlyWhenEveryoneCanWin` |
| Arena round | The score between two rounds | It names the rival with the most rounds, "RIVALS" when several have the same | `ScoreNamesTheRivalWithTheMostRounds` |
| Arena round | A name with more than 14 letters on the score | It is cut | `LongNameIsCutOnTheScore` |
| Arena round | The player's level or maximum HP goes below the Arena's | They are given again | `PlayerKeepsTheArenasLevelAndHp` |
| Battle Royale end | One team is left standing for 2 s | That team wins, also its players who fell before | `LastTeamStandingWinsAlsoForItsFallenPlayers` |
| Battle Royale end | Nobody is left standing | The match ends | `NobodyStandingEndsTheMatch` |
| Battle Royale end | Nobody is left standing, one player died after the other | Who died last wins | `LastPlayerToDieWinsWhenNobodyStands` |
| Battle Royale end | Nobody is left standing, who died first has more kills | Who died last still wins | `LastDeathWinsAlsoAgainstMoreKills` |
| Battle Royale end | Nobody is left standing, with teams | The team of the last player to die wins | `TeamWinsWithTheLastDeathOfAnyOfItsPlayers` |
| Battle Royale end | Two teams end at the same millisecond | More kills wins | `DeathsAtTheSameMillisecondGoToMoreKills` |
| Battle Royale end | Two teams end at the same millisecond with the same kills | Drawn by lot, the same team in every game | `LevelTeamsAreDrawnByLotTheSameInEveryGame` |
| Battle Royale end | A rival's game says they died | They are out at once | `RivalWhoseGameToldTheirDeathIsOutAtOnce` |
| Battle Royale end | The time of a death goes to the other players | It arrives the same | `DeathTimeArrivesAsItWasSent` |
| Battle Royale end | The last rival is downed, not dead | The match goes on | `MatchGoesOnWhileTheLastRivalIsDowned` |
| Battle Royale end | A rival is not seen for 10 s | They are out | `RivalNotSeenForTenSecondsIsOut` |
| Battle Royale end | A rival is dead for 3 s | They are out | `RivalDeadForThreeSecondsIsOut` |
| Battle Royale end | A rival is still dead on the next read | The time counts from the first one | `DeathKeepsTheTimeItStarted` |
| Battle Royale end | The player never had a rival | The match is not won | `PlayerWhoNeverHadARivalHasNotWon` |
| Kill runes | Solo: the player lands the killing blow | Paid | `SoloPlayerIsPaidForTheirKillingBlow` |
| Kill runes | Solo: a rival lands the killing blow | Not paid | `SoloPlayerIsNotPaidForARivalsKillingBlow` |
| Kill runes | Solo: no killing blow seen, the player hit last | Paid | `SoloPlayerWhoHitLastIsPaidWhenNoKillingBlowWasSeen` |
| Kill runes | With a teammate: the teammate lands the killing blow | Paid | `PlayerIsPaidForATeammatesKillingBlow` |
| Kill runes | With a teammate: a rival lands the killing blow, or nobody is recorded | Not paid | `PlayerWithATeammateIsNotPaidForARivalsKill` |
| Kill runes | An enemy dies far away | Paid only with a teammate | `EnemyKilledFarAwayPaysOnlyAPlayerWithATeammate` |
| Kill runes | Outside a Battle Royale | Always paid | `EveryKillIsPaidOutsideABattleRoyale` |
| Death drop | The player dies within 30 s of a rival's hit | The equipment drops | `DeathSoonAfterARivalsHitDropsTheEquipment` |
| Death drop | The player dies to a mob, a fall or the tide, with no rival hit in the last 30 s | Nothing drops | `DeathWithoutARecentRivalHitDropsNothing` |
| Death drop | The player has the flask and system goods | They never drop | `FlaskAndSystemGoodsNeverDrop` |
| Death drop | The same stack is in two quick-item slots | It drops once | `StackInTwoQuickItemSlotsDropsOnce` |
| Death drop | More than 5 talismans or 10 consumables | At most 5 talismans and 10 consumables drop | `AtMostFiveTalismansAndTenConsumablesDrop` |
| Battle Royale clock | Day 1 starts | The clock speed takes it to 11:50 in 7 minutes | `DayOneReachesItsEndInSevenMinutes` |
| Battle Royale clock | The deathmatch started less than 2 minutes ago | The circle keeps its size | `DeathmatchCircleKeepsItsSizeForTwoMinutes` |
| Battle Royale clock | 30 s after the final circle starts to close | The circle has half its size | `DeathmatchCircleClosesInOneMinute` |
| Battle Royale clock | The circle has no closing time | It closes at once | `DeathmatchCircleWithNoClosingTimeClosesAtOnce` |
| Battle Royale clock | The clock is at the end of night 2 and the circle is there | The deathmatch starts; never on night 1 | `DeathmatchStartsAtTheEndOfNightTwo` |
| Battle Royale clock | The clock reaches 11:50 on day 1 | The host's game ends the day, a guest's does not | `HostEndsDayOneAtTenToTwelve` |
| Battle Royale clock | Day 2 starts and the clock still shows day 1 | Its speed waits for the morning | `DayTwoClockWaitsForTheMorning` |
| Battle Royale clock | Day 2 has a chosen length | The clock speed fits the day in it | `DayTwoTakesTheChosenTime` |
| Battle Royale clock | Day 2 has no chosen length | The game's own speed comes back | `DayTwoWithoutAChosenTimeHasTheGamesSpeed` |
| Site of Grace | A rival hits the player | Graces are off for 15 s | `GracesAreOffForFifteenSecondsAfterARivalsHit` |
| Site of Grace | No living rival within 100 m for 1.5 s | Graces are on again | `FightIsOverWhenNoLivingRivalIsNear` |
| Site of Grace | A rival is farther than 100 m, or has no HP | They do not count as near | `OnlyALivingRivalWithinAHundredMetersIsNear` |
| Killfeed | The player dies within 30 s of a rival's hit | It counts as that rival's kill | `DeathSoonAfterARivalsHitIsAKill` |
| Killfeed | The player dies with no rival hit in the last 30 s | It counts as a death only, with no line on the feed | `DeathWithoutARecentRivalHitHasNoLine` |
| Killfeed | A kill is sent to another game and read there | Same victim, same killer, same type | `KillReadInAnotherGameIsTheSame` |
| Killfeed | Each type of event, with and without a known killer | It has its own line | `EachEventHasItsLine` |
| Killfeed | The same player is downed twice | Two different messages | `TwoDownsOfTheSamePlayerAreTwoMessages` |
| Killfeed | The player is downed 2 s after a rival's hit, and later | Only the first is on the feed | `DownIsOnTheFeedOnlyRightAfterARivalsHit` |
| Killfeed | A character's name has `<`, `>` or `&` | They are taken out | `CharacterNameNeverAddsMarkup` |
| Arena spawn | Teammates spawn | 3 m apart, never on the same spot | `TeammatesSpawnThreeMetersApart` |
| Arena spawn | Free-for-All with 3 to 6 players | Everyone on a different spot, facing the centre | `FreeForAllPlayersSpawnApartAndFaceTheCentre` |
| Arena spawn | The player faces any direction | The camera takes the nearest of 4 directions | `CameraTakesTheNearestOfTheFourDirections` |
| Arena spawn | A match without teams | The host spawns on side A, the guest on side B | `WithoutTeamsTheHostAndTheGuestSpawnApart` |
| Queue owner | A player's party data has not arrived yet | The match does not start | `MatchWaitsForAPlayersPartyData` |
| Queue owner | A party plays against solo players | The leader of the largest party hosts the match | `LeaderOfTheLargestPartyHosts` |
| Queue owner | Free-for-All reaches 3 players | The match starts 40 s later, or at once with 6 | `FreeForAllStartsAfterFortySecondsOrWhenFull` |
| Queue owner | Free-for-All drops below 3 players | The start time is taken back | `FreeForAllWithTwoPlayersHasNoStartTime` |
| Queue owner | A player of a party is missing | The match does not start | `MatchWaitsForEveryPlayerOfAParty` |
| Queue owner | Free-for-All: another player comes before the start | The start time does not change | `FreeForAllStartTimeDoesNotChangeWhenAnotherPlayerComes` |
| Commence button | A party member who is not the host presses it | No search starts | `PartyMemberStartsAndStopsNothing` |
| Commence button | A party of 3 with Duo chosen | Refused | `PartyLargerThanTheTeamIsRefused` |
| Commence button | Pressed while searching | The search stops | `PressWhileSearchingStopsTheSearch` |
| Commence button | Pressed on each card | That card's search starts | `EachCardStartsItsOwnSearch` |
| Commence button | The menu cannot be read | The game's own Commence runs | `UnreadableMenuIsLeftToTheGame` |
| Commence button | The player has saved loadouts | Only the Arena asks which one | `SavedLoadoutsAreAskedOnlyInTheArena` |
| Commence button | Pressed with a match found, or in a custom room | No search starts, the text says why | `PressInAMatchOrARoomOnlySaysSo` |
| Network message | A message of another version | Ignored | `MessageOfAnotherVersionIsIgnored` |
| Network message | A message is sent and read | The same message | `MessageReadInAnotherGameIsTheSame` |
| Network message | A message with the wrong size | Ignored | `MessageWithTheWrongSizeIsIgnored` |
| Room start | The start is written to the lobby and read back | Same round, same teams, same match id | `StartReadFromTheLobbyIsTheSame` |
| Room start | The lobby's text is not a start | Ignored | `TextThatIsNotAStartIsIgnored` |
| Room start | The start has no readable match id | The match still starts | `StartWithoutAMatchIdStillPlays` |
| Loadouts file | A file of version 1 | It loads, with each weapon's default spells | `VersionOneFileGetsTheDefaultSpells` |
| Loadouts file | A slot with an invalid loadout | The file is refused | `FileWithAnInvalidLoadoutIsRefused` |
| Loadouts file | Loadouts are saved and read back | Same loadouts in the same slots | `SavedLoadoutsAreReadBackInTheSameSlots` |
| Loadouts file | There is no file | Every slot is empty | `MissingFileMeansEmptySlots` |
| Loadouts file | The file is broken or too large | The file is refused | `BrokenFileIsRefused` |
| Loadouts file | An invalid loadout is saved | Refused, nothing is written | `InvalidLoadoutIsNotSaved` |
| Match teams | A player of the same team | Teammate, not a rival | `PlayerOfTheSameTeamIsATeammate` |
| Match teams | A player of another team | Rival, not a teammate | `PlayerOfAnotherTeamIsARival` |
| Match teams | The match has no teams | Everyone else is a rival | `WithoutTeamsEveryoneElseIsARival` |
| Match teams | A player whose data has not arrived | Neither teammate nor rival | `PlayerStillLoadingIsNeitherTeammateNorRival` |
| Match teams | The local player | Never their own teammate or rival | `LocalPlayerIsNeverTheirOwnTeammateOrRival` |
| Match teams | Two players of the same team | On the same side, the rivals on another one | `PlayersOfATeamAreOnTheSameSide` |
| Match teams | The match has no teams | Each player is a side | `WithoutTeamsEachPlayerIsASide` |
| Match teams | A player's place | Their number in the team and in the match | `PlayerHasAPlaceInTheirTeamAndInTheMatch` |
| Match teams | A player who is in no team | No place | `PlayerWithoutATeamHasNoPlace` |
| Rival mark | A player of another team in an expedition | Becomes a rival | `PlayerOfAnotherTeamBecomesARival` |
| Rival mark | A teammate | Stays in co-op | `TeammateStaysInCoop` |
| Rival mark | A player whose data has not arrived | Not marked yet | `PlayerStillLoadingIsNotMarkedYet` |
| Rival mark | A player who is already a rival | Not marked again | `RivalIsMarkedOnlyOnce` |
| Rival mark | A player arrives with the Roundtable's team | It is replaced only in the arena | `RoundtableTeamIsReplacedOnlyInTheArena` |
| Rival mark | The Executor's beast and the Revenant's family | They become rivals only when their owner is one | `OnlyARivalsBeastAndFamilyBecomeRivals` |
| Rival mark | The HUD during a match | Only the rivals are hidden | `OnlyRivalsAreHiddenFromTheHud` |
| Rival mark | A rival's marker id is not readable, or is the local player's | No marker is hidden by it | `MarkerIdThatIsNotTheRivalsIsNotHidden` |
| Revive guard | A rival hits the downed player | The bleed-out loses 3 s per hit | `EachRivalHitTakesThreeSecondsOffTheBleedOut` |
| Revive guard | A rival hits with less than 3 s left | The bleed-out stops just above 0 | `BleedOutNeverReachesZeroByAHit` |
| Revive guard | The bleed-out reads below 0 or above 60 s | It is left alone | `BleedOutThatCannotBeReadIsLeftAlone` |
| Revive guard | A hit on the revive bar | Undone only when it is a rival's | `OnlyARivalsHitOnTheReviveBarIsUndone` |
| Revive guard | The revive bar did not go down | It is not a hit | `ReviveBarThatDidNotDropIsNotAHit` |
| Revive guard | The player has a teammate and is revived | Undone only when a rival did it | `WithATeammateOnlyARivalsReviveIsUndone` |
| Revive guard | The player has no teammate and is revived | Always undone | `WithoutATeammateEveryReviveIsUndone` |
| Revive guard | Who revived the player is not known | It is who hit them last | `ReviverThatIsNotKnownIsTheLastAttacker` |
| Revive guard | Who hit the player | The last attacker, else who downed them | `AttackerIsTheLastOneElseWhoDownedThePlayer` |
| Rival hit | The last attacker is a mob | Not a rival's hit | `OnlyARivalIsTakenAsTheAttacker` |
| Rival hit | The player is already downed | The attacker is left for the revive rules | `AttackerOfADownedPlayerIsLeftForTheReviveRules` |
| Rival hit | HP goes down more than 0.2 s after a rival's hit | Not from that hit | `HpLostLongAfterTheHitIsFromSomethingElse` |
| Rival hit | A rival loses HP within 30 m of the player | It counts as the player's hit | `RivalWhoLosesHpCloseByWasHitByThePlayer` |
| Spectate | The player is out | They watch the closest player | `ClosestPlayerIsWatchedFirst` |
| Spectate | Left or right mouse click | The next or the previous player, in a circle | `ClicksGoToTheNextAndThePreviousPlayer` |
| Spectate | The watched player falls | The closest one is watched | `WatchedPlayerWhoFallsGivesPlaceToTheClosest` |
| Spectate | Nobody is left | Nobody is watched | `NobodyIsWatchedWhenNobodyIsLeft` |
| Spectate | The mouse button is held | One click | `HeldMouseButtonIsOneClick` |
| Spectate | Battle Royale: a teammate lives, also when downed | Only the teammates are watched | `BattleRoyaleWatchesTheTeammatesFirst` |
| Spectate | Battle Royale: the whole team is dead | The living rivals are watched | `BattleRoyaleWatchesTheRivalsWhenTheTeamIsDead` |
| Spectate | Arena: the round is over | The last player watched stays | `ArenaKeepsTheLastPlayerWatchedWhenTheRoundIsOver` |
| Hawk respawn | The circle closes to less than 300 m, or there is no land past it | The hawk stops where the circle closes | `HawkStopsWhereTheCircleClosesWhenItIsSmallOrTheLandEnds` |
| Hawk respawn | There is no circle | The whole ride | `WithoutACircleTheHawkFliesTheWholeRide` |
| Hawk respawn | The player respawns inside the small circle | The hawk drops them there | `PlayerAlreadyInTheSmallCircleIsDroppedThere` |
| Hawk respawn | The hawk starts | It faces where it goes | `HawkFacesWhereItGoes` |
| Match mode | Each card's flag | Arena, Battle Royale, Free-for-All, or none | `EachCardHasItsMode` |
| Match mode | The flags cannot be read while loading | The last mode stays | `ModeStaysWhileTheGameLoads` |
| Match mode | Arena and Free-for-All | Both are played in the arena | `ArenaAndFreeForAllArePlayedInTheArena` |
| Match report | The winners, one of them twice and one with no Steam id | Each known winner once | `EachWinnerIsReportedOnce` |
| Match report | The connection is lost before the match ends | The score is not read any more: it could be another player's | `ScoreIsNotReadAfterTheConnectionIsLost` |
| Match report | A downed player gets up | It counts as a revive | `DownedPlayerWhoGetsUpWasRevived` |
| Match report | The player gets up in the Arena | Not a revive: the mod stands them up | `GettingUpInTheArenaIsNotARevive` |
| Match report | Who revived the player | The player who emptied the revive bar | `ReviverIsWhoEmptiedTheReviveBar` |
| Match report | The reviver is not known, or is the player | Nobody | `ReviverThatIsNotKnownIsNobody` |
| Match report | The player searched with a party | The party's leader and its size are reported | `PlayerOfAPartyIsReportedWithItsLeader` |
| Match report | The player searched alone | They are their own leader, size 1 | `PlayerAloneIsTheirOwnParty` |
| Match report | The match came from a custom room | No party, also when an earlier search had one | `RoomsMatchHasNoParties` |
| Match report | The party's leader is not known | No party | `PartyWithNoLeaderIsNotReported` |
| Presence | A search finds its players | Searching becomes in a match | `SearchBecomesAMatchWhenThePlayersAreFound` |
| Presence | A match that did not come from the queue | It counts as in a match | `MatchThePlayerStartedAloneCounts` |
| Presence | The Roundtable, or a normal expedition | The menu | `NormalExpeditionIsTheMenu` |
| Presence | In a custom room | The room's mode and team size | `RoomHasItsModeAndItsTeamSize` |
| Presence | When it is sent | On a change (at most every 5 s), or every 2 minutes | `HeartbeatGoesOnAChangeOrEveryTwoMinutes` |
| Queue search | Arena Solo, Duo and Trio | 2, 4 and 6 players | `ArenaHasTwoFullTeams` |
| Queue search | Battle Royale Solo, Duo and Trio | Always 6 players: 6, 3 and 2 teams | `BattleRoyaleAlwaysHasSixPlayers` |
| Queue search | `mm_need` smaller than the team | There is still place for a rival | `TestMatchAlwaysHasPlaceForARival` |
| Queue search | Free-for-All | 6 players, or a party of 3 or more on its own | `FreeForAllTakesSixPlayersOrAWholeParty` |
| Queue search | Each mode and team size | A queue of its own | `EachQueueMeetsOnlyItself` |
| Queue search | The name of a queue | Mode and split | `QueueHasItsName` |
| Queue search | A mode is turned into a queue and back | The same mode | `QueueOfAModePlaysThatMode` |
| Queue search | A party member who is not the host searches | Refused | `OnlyThePartysHostSearches` |
| Queue search | A party larger than the team searches | Refused, the message says what to choose; Free-for-All takes it | `PartyLargerThanTheTeamIsToldWhatToChoose` |
| Queue search | The host's search is written and read by a party member | The same search | `PartyMemberReadsTheHostsSearch` |
| Queue search | The party's text is not a search | Ignored | `TextThatIsNotASearchIsIgnored` |
| Queue search | The host moves to another lobby | It is still the same search | `SearchIsTheSameInAnotherLobby` |
| Queue search | A lobby has fewer places than the party | The party does not enter | `PartyEntersOnlyALobbyWithPlaceForAll` |
| Queue search | "Searching for players (n of m)" | Each count has its own message | `SearchMessageSaysHowManyPlayersAreThere` |
| Queue search | A count outside 2 to 6 players | No message | `SearchMessageOutsideTheCountsDoesNotExist` |
| Match departure | The queue starts the match | Every game reads the same match id | `StartOfTheQueueCarriesTheMatchId` |
| Match departure | The start has no readable match id | The match still starts | `StartOfTheQueueWithoutAMatchIdStillPlays` |
| Match departure | The lobby's state is not a start | The search goes on | `QueueThatDidNotStartKeepsWaiting` |
| Match departure | Two parties are in the match | Only the host's keeps its lobby | `OnlyTheHostsPartyStaysTogether` |
| Match departure | A player presses Ready before everyone is there | The others are not told yet | `PlayerIsReadyOnlyAfterSeeingEverybody` |
| Match departure | Everybody is there | The match starts when all are ready | `MatchStartsWhenEverybodyIsReady` |
| Match departure | The owner forces the start | It still waits for players on the way | `ForcedStartWaitsOnlyForPlayersOnTheWay` |
| Match departure | An answer from the room's last match | Ignored | `AnswerToAnOlderStartIsIgnored` |
| Match departure | The expedition is loaded, in a session | The match begins | `MatchBeginsWhenTheExpeditionIsLoaded` |
| Match departure | The session is gone, or the host is alone | The match is lost | `MatchIsLostWithoutTheHostOrWithoutEveryPlayer` |
| Match departure | The match is over and the expedition closes | It stays over on the way back, so no "Connection lost" | `MatchStaysEndedOnTheWayBackToTheRoundtable` |
| Room entry | An open room with a free place | The player enters | `PlayerEntersAnOpenRoom` |
| Room entry | The lobby is not a room | Refused | `LobbyThatIsNotARoomIsRefused` |
| Room entry | A room of another version | Refused | `RoomOfAnotherVersionIsRefused` |
| Room entry | The owner left, or gave no sign of life for 20 s | Refused | `RoomWhoseOwnerIsGoneIsRefused` |
| Room entry | The owner removed the player before | Refused | `RemovedPlayerCannotComeBack` |
| Room entry | The room is in a match | Refused | `RoomInAMatchIsRefused` |
| Room entry | A private room | Refused without an invite | `PrivateRoomNeedsAnInvite` |
| Room entry | Every place is taken | Refused | `FullRoomIsRefused` |
| Room entry | The room is full and the player has a place | They stay | `PlayerWithAPlaceStaysInAFullRoom` |
| Room entry | The owner's game sees a new player | No place for another version, or without a valid invite in a private room | `OwnerGivesNoPlaceToAnotherVersionOrWithoutAValidInvite` |
| Room entry | A game gives no sign of life for 20 s | It is gone | `GameWithNoSignOfLifeForTwentySecondsIsGone` |
| Room entry | An invite is written and read | The same room and invite | `InviteReadByAFriendIsTheSame` |
| Room entry | A Steam invite that is not for a room | Ignored | `InviteThatIsNotForARoomIsIgnored` |
| Room choices | A change with no room, during a match, or by a guest | Refused | `RoomChangesOnlyWhenThePlayerCanChangeIt` |
| Room choices | The owner changes the size | One more up to 6, then again from the players who are there | `SizeGoesUpToSixAndStartsAgain` |
| Room choices | The lobby has a size outside 2 to 6 | It is kept inside | `RoomHasTwoToSixPlaces` |
| Room choices | A player changes team | The next team with a free place | `ChangeTeamGoesToTheNextFreeTeam` |
| Room choices | A player's request for a team | The team is read, anything else is ignored | `TeamRequestIsRead` |
| Room choices | A player enters or leaves | The others are told | `EveryoneIsToldWhoCameAndWhoLeft` |
| Room choices | The room has everything for a match | The owner is told, once | `OnlyTheOwnerIsToldThatTheMatchCanStart` |
| Room choices | The owner changes the mode | The guests are told | `OnlyGuestsAreToldTheNewMode` |
| Room choices | A Steam name has `<`, `>` or `&`, or is empty | They are taken out; an empty name is Player | `NameNeverAddsMarkup` |
| Room choices | A name with more than 18 letters | It is cut | `LongNameIsCutInTheRoomsTexts` |
| Room choices | A row of the list of rooms | Owner, mode, players and size | `RowOfTheListSaysWhoseRoomItIsAndHowFull` |
| Room choices | A team's box | The owner has a `*`, each free place says Open | `BoxShowsTheOwnerAndTheOpenPlaces` |
| Loadout menu | The menu of a loadout | Name, number of weapons and pouch slots, Equipped | `HeaderHasTheNameAndWhatTheLoadoutHolds` |
| Loadout menu | A loadout without a name | The default name | `LoadoutWithoutANameHasTheDefaultOne` |
| Loadout menu | The player reviews their changes | How many weapon slots changed, and if the pouch did | `ReviewSaysWhatChanged` |
| Loadout menu | The Arena loadout row | The chosen loadout, or Starting weapons | `ArenaRowSaysTheChosenLoadout` |
| Loadout menu | The chosen loadout is deleted | None is chosen; another slot changes nothing | `DeletedLoadoutIsNoLongerTheChosenOne` |
| Loadout menu | A short and a long name in a row | The row's text has the same length | `RowKeepsItsLengthWhateverTheName` |
| Loadout menu | The backup to our API | Only the slots with a loadout, numbered from 1 | `BackupHasOnlyTheSlotsWithALoadout` |
| Side menu title | One of the game's own menus | Its title stays | `GamesOwnMenuKeepsItsTitle` |
| Side menu title | One of our menus | NIGHTCLASH | `OurMenuIsCalledNightclash` |
| Side menu title | The list of loadouts | LOADOUTS and how many are saved | `ListOfLoadoutsSaysHowManyAreSaved` |
| Side menu title | The menu of a loadout | Its name and summary | `MenuOfALoadoutHasItsName` |
| Number of Players | A player alone, or the host of a party of 2 or 3, opens the menu | The choice follows the party's size | `ChoiceFollowsAPartyOfUpToThree` |
| Number of Players | The first time in a visit to the Roundtable, or the party's size changed | Solo, Duo or Trio as the party's size | `FirstTimeTheChoiceBecomesThePartySize` |
| Number of Players | The player changes it after that | More than the party stays, less is put back | `LaterOnlyLessThanThePartyIsPutBack` |
| Number of Players | A party member, or a search is running | The choice is left alone | `ChoiceIsLeftToAPartyMemberAndToASearch` |
| Console values | A clock time with and without seconds | Read | `ClockTimeIsReadWithAndWithoutSeconds` |
| Console values | A clock time that does not exist | Refused | `ClockTimeThatDoesNotExistIsRefused` |
| Console values | A number of seconds below 0, or a word | Refused | `SecondsAreANumberOfZeroOrMore` |
| Message bus | A message is published | Every other player gets it once, a player still loading does not | `MessageGoesToEveryOtherPlayerOnce` |
| Message bus | A message is published with nobody else there | Dropped, not kept for later | `MessageWithNoOtherPlayerIsDropped` |
| Message bus | A feature takes its messages | Only its topic, each message once | `MessageIsTakenOnceByItsTopic` |
| Message bus | A game says hello | No feature gets it | `HelloIsNotGivenToAFeature` |
| Message bus | More than 256 messages wait | The oldest go | `OldestMessagesGoWhenNobodyTakesThem` |
| Steam clock | Two PCs that started at different moments | Both have the same time: Steam's | `TimeIsSteamsNotThePcs` |
| Steam clock | Steam tells only whole seconds | The time becomes exact when the next second begins | `TimeBecomesExactWhenASecondBegins` |
| Steam clock | Several looks at the clock in the same second | The time never goes back, so the events keep their order | `TimeDoesNotGoBackInsideASecond` |
| Steam clock | Steam corrects its clock | The time follows it | `TimeFollowsSteamWhenItCorrectsItsClock` |
| Steam clock | Steam does not tell the time | The last time known stays | `WithoutSteamTheLastTimeKnownStays` |
| Steam clock | The PC's clock is wrong | The log says by how much and in which direction | `LogSaysHowWrongThePcsClockIs` |

### A new feature

1. Write its scenarios here first, with an empty Test column.
2. Put each rule in a method that receives everything it needs (no calls to the game or to Steam inside) and returns the answer.
3. Write the tests and fill the column. A bug found while playing gets a scenario too, before the fix.

### Coverage

`dotnet test Source/Nightclash.Mod.Tests --collect "XPlat Code Coverage"` measures it. The target is every rule, not every line: most of
the mod is calls to the game and to Steam, which do not run in a test.
