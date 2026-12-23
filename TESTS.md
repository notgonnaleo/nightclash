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

### Ready to test

The rule already works without the game. In order, from the easiest.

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
| RoomTeams | Two players enter a room with two teams | One player in each team | `TwoPlayersEnterDifferentTeams` |
| RoomTeams | A player leaves | The others keep their team | `OthersKeepTheirTeamWhenAPlayerLeaves` |
| RoomTeams | More players than places | The extra player has no team | `PlayerWithoutAPlaceHasNoTeam` |
| RoomTeams | A player moves to a team with a free place | The player is in the new team | `PlayerMovesToATeamWithAFreePlace` |
| RoomTeams | A player moves to a full team, without swap | Refused, nobody changes team | `MoveToAFullTeamIsRefused` |
| RoomTeams | A player moves to a full team, with swap | The two players change places | `MoveToAFullTeamWithSwapChangesPlaces` |
| RoomTeams | The teams are written to the lobby and read back | The teams are the same | `TeamsReadFromTheLobbyAreTheSame` |
| CustomRoom | The owner is alone | Cannot start: waiting for a rival | `RoomWithOnlyTheOwnerCannotStart` |
| CustomRoom | Everyone is in the same team | Cannot start | `RoomWithEveryoneInOneTeamCannotStart` |
| CustomRoom | A player is not back from the last match | Cannot start, the message names that player | `RoomWaitsForAPlayerStillInTheLastMatch` |
| CustomRoom | Players in two teams, everyone back | Can start | `RoomWithTwoTeamsCanStart` |
| QueuePacking | Duo: a party of 2 and two solo players | The party is one team, the two solo players are the other | `PartyStaysTogetherAndSoloPlayersFillTheOtherTeam` |
| QueuePacking | The same parties in another order | The same teams | `OrderOfThePartiesDoesNotChangeTheTeams` |
| QueuePacking | Trio: three parties of 2 for two teams | No match: a party is never split | `PartyIsNeverSplit` |
| QueuePacking | A party larger than the team | No match | `PartyLargerThanTheTeamDoesNotFit` |
| QueuePacking | The parties do not fit | The highest party id is sent away, never the queue owner's | `HighestPartyIsSentAwayButNeverTheOwners` |
| IslandMap | Five position reads in a row agree | The island's position is known | `FiveReadsThatAgreeGiveTheIslandsPosition` |
| IslandMap | An old position read in the middle of a match | The island's position does not change | `OldPositionDoesNotMoveTheIsland` |
| Console | A cheat command with `sv_cheats` 0 | The command does not run | |
| Console | A cheat command behind an alias with `sv_cheats` 0 | The command does not run | |
| Console | An argument in quotes | It arrives as one argument, with its spaces | |

The Console is `internal`: its tests need `InternalsVisibleTo` in `Nightclash.Mod.csproj`.

### Needs a small change first

Today the rule is mixed with calls to the game or to Steam. It moves to a method that receives everything it needs, and then it can
be tested.

| Entity | Scenario | Acceptance criteria | Test |
|---|---|---|---|
| Arena round | One player of a team is out, a teammate still fights | The round goes on | |
| Arena round | Every player of a team is out | The other team wins the round | |
| Arena round | Both teams are out within 0.6 s | Draw: nobody scores, the round is played again | |
| Arena round | A player is not seen for 10 s | They left: their team plays on without them | |
| Arena round | Every rival left | The match is won | |
| Arena round | The overtime ends with both teams standing | The team with more HP (average, in percent) wins | |
| Arena round | The overtime ends with less than 0.5% of HP between the teams | Draw | |
| Arena round | Free-for-All: one player still stands | That player wins the round | |
| Arena round | A side wins its second round | That side wins the match | |
| Battle Royale end | One team is left standing for 2 s | That team wins, also its players who fell before | |
| Battle Royale end | Nobody is left standing | Everyone loses | |
| Battle Royale end | The last rival is downed, not dead | The match goes on | |
| Battle Royale end | A rival is not seen for 10 s | They are out | |
| Kill runes | Solo: the player lands the killing blow | Paid | |
| Kill runes | Solo: a rival lands the killing blow | Not paid | |
| Kill runes | Solo: no killing blow seen, the player hit last | Paid | |
| Kill runes | With a teammate: the teammate lands the killing blow | Paid | |
| Death drop | The player dies within 30 s of a rival's hit | The equipment drops | |
| Death drop | The player dies to a mob, a fall or the tide, with no rival hit in the last 30 s | Nothing drops | |
| Death drop | The player has the flask and system goods | They never drop | |
| Death drop | The same stack is in two quick-item slots | It drops once | |
| Death drop | More than 5 talismans or 10 consumables | At most 5 talismans and 10 consumables drop | |
| Battle Royale clock | Day 1 starts | The clock speed takes it to 11:50 in 7 minutes | |
| Battle Royale clock | The deathmatch started less than 2 minutes ago | The circle keeps its size | |
| Battle Royale clock | 30 s after the final circle starts to close | The circle has half its size | |
| Site of Grace | A rival hits the player | Graces are off for 15 s | |
| Site of Grace | No living rival within 100 m for 1.5 s | Graces are on again | |
| Killfeed | The player dies within 30 s of a rival's hit | It counts as that rival's kill | |
| Killfeed | The player dies with no rival hit in the last 30 s | It counts as a death only, with no line on the feed | |
| Killfeed | A kill is sent to another game and read there | Same victim, same killer, same type | |
| Arena spawn | Teammates spawn | 3 m apart, never on the same spot | |
| Arena spawn | Free-for-All with 3 to 6 players | Everyone on a different spot, facing the centre | |
| Queue owner | A player's party data has not arrived yet | The match does not start | |
| Queue owner | A party plays against solo players | The leader of the largest party hosts the match | |
| Queue owner | Free-for-All reaches 3 players | The match starts 40 s later, or at once with 6 | |
| Queue owner | Free-for-All drops below 3 players | The start time is taken back | |
| Commence button | A party member who is not the host presses it | No search starts | |
| Commence button | A party of 3 with Duo chosen | Refused | |
| Commence button | Pressed while searching | The search stops | |
| Network message | A message with the wrong size or version | Ignored | |
| Room start | The start is written to the lobby and read back | Same round, same teams, same match id | |
| Loadouts file | A file of version 1 | It loads, with each weapon's default spells | |
| Loadouts file | A slot with an invalid loadout | The file is refused | |

The loadouts file also needs its path as a parameter. Without that a test writes over the real `loadouts.json` of whoever runs it.
