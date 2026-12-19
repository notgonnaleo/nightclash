# GameApi review: task list

Rules we follow (memory "gameapi-review-conventions"): models are data only (class + `init`, one file each), repositories
hold the methods (`GetX(Player)` / `UpdateX(Player, value)`, null or false instead of throwing), Mod services hold mod
rules, constants live inside the function that uses them, comments in game terms, names say what happens in the game.
Step 3 is done and the build compiles again (2026-12-18).

## 1. Done

- [x] `Player`, `Character`, `Stats`, `Ultimate`, `MapLocation` and `PlayerRepository`
- [x] Inventory: `Inventory`, `InventoryItem`, `Weapon`, `PouchItem` and `InventoryRepository`
- [x] Loadout moved to the Mod: `Loadout`, `LoadoutWeapon`, `LoadoutQuickItem`, `LoadoutService`, `LoadoutModule`, `ArenaLoadoutModule`
- [x] `RoundtableMenuTitleService` only shows text the Mod gives it
- [x] `Session` renamed `GameSnapshot`, data only, `Empty` removed
- [x] `DownedState` (with `RevivedBy`) on `Player.Downed`
- [x] Old item 1 (`UpdateLastAttacker`): now `PlayerRepository.ClearLastAttacker(Player)`
- [x] Old item 2 (`UpdateLevel` without a player): now `UpdateLevel(Player, int)`
- [x] Old item 3 (`SendPlayerData`): now `BroadcastLocalPlayerData()`
- [x] Old item 4 (position / yaw): now `UpdatePosition(Player, Vector3)` and `UpdateFacingAngle(Player, float)`
- [x] Old item 5 (`SetLocalControls`): now `UpdateControlsEnabled(Player, bool)`
- [x] Old item 6 (`GetGameData`, `GetGameDataUnchecked`, `GetMapLocation`, `RequireLocal`, `IsLocalPlayerLoaded`): removed; map location is `Player.MapLocation`
- [x] `DownedRepository` (replaces the GameApi `ReviveGuardService`): `UpdateReviveBar`, `UpdateBleedOutClock`, `UpdateBleedOutPause`, `BlockRevivesFrom`, `AllowAllRevives`, `GetReviveBlockCounts` (model `ReviveBlockCounts`)
- [x] `RespawnRepository` (replaces `DeathHoldService` and `RespawnWaitService`): `KeepPlayerDead`, `LetPlayerRespawn`, `GetStoppedRespawnCount`, `KeepBreakpointArmed`, `InstallWaitPatches`, `SkipLoadingWaits`, `WaitForLoadingAgain`, `DescribeSkippedWaits`

## 2. Rest of the GameApi

Same review for each: names, constants inside functions, game-terms comments, no `nint` or Mod concept visible to the Mod.
Each model is reviewed together with the repository that fills it.

Order we follow:
1. ~~`NightTideRepository` + its models~~ (done)
2. ~~`SessionRepository` + `SessionRole`, `TeamType`~~ (done)
3. ~~`ParamRepository`~~ (done)
4. ~~`TextRepository`~~ (done)
5. ~~UI repositories~~ (done)
6. The services: the `GameApi/Services` folder goes away, see "Services" below
7. Root (`GameModule`, `Log`), then the light pass on `Game/`

Repositories:
- [x] `EventFlagRepository`: `IsFlagOn` (`bool?`, null = flags not loaded), `UpdateFlag` (`bool`), no exceptions
- [x] `GameLobbyRepository`: `GetGameLobby` (model `GameLobby`), `CreateLobby`, `LeaveLobby`, `SendExpeditionSettings`, `MarkReady`; no exceptions (the log says why)
- [x] `LayoutRepository`: `HasKnownGameFunctions`, `StartLoadingLayout`, `IsLayoutLoaded`, no exception when the menu system is missing
- [x] `NightTideRepository`: `GetNightTide` (model `NightTide`, was `PlayAreaClock`), `GetCircle` (`TideCircle` now a class), `UpdateClockSpeed`, `UpdateFinalCircleRadius`, `RequestClockTime` (all `bool`); `ClockTime` in its own file with `Text`, its parsing moved to the console
- [x] UI block: `EnsureGameFunctions` (throws) -> `HasKnownGameFunctions` (bool, logs) in all 5 UI repositories; `MenuRepository.Ensure` removed. `ScreenService.Init`, `MenuService.Init`, `StatusScoreboardService.Install` still throw on false (their startup contract, reviewed with them)
- [x] `ListWindowRepository`: `HasKnownGameFunctions` (bool, logs), `GetCurrentRow`, `UpdateRowText` (bool, logs instead of throwing; `MenuService` stops that frame as before)
- [x] `MenuRepository`: `HasKnownGameFunctions` (bool, logs), `CanOpenWindow` (its own player-in-world check again), `GetOpenWindows`, `OpenChoiceList`, `IsWindowOpen`, `TakeChosenRow`, `CloseAllWindows`; its `Ensure` is gone too (see the UI block above)
- [x] `ParamRepository`: `GetRow` -> `GetRowAddress` (0 instead of throwing on a bad or unreadable table), `GetWeaponReinforceType` private, constants inside functions
- [x] `SessionRepository` -> `GameSnapshotRepository.GetGameSnapshot()`; `SessionRole` commented; `TeamType` left as it is (game values, unused ones kept as reference)
- [x] `TextInputRepository`: `HasKnownGameFunctions` (bool, logs), `IsWindowIdle`, `OpenTypingBox` (bool, logs instead of throwing), `TakeTypedText`; consts `TypingBoxLayout`, `MaxTypedLength`
- [x] `TextRepository`: `TryRewrite` -> `UpdateText`, `FindText` -> `GetTextAddress`, unused `TryReplace` removed, table and group lookups shared; new `GetWeaponName(weaponId)` and `FindWeaponsByName(text)` (model `WeaponCatalogEntry`) for a later Mod `give` command
- [x] `WindowPartRepository`: `HasKnownGameFunctions` (bool, logs), `UpdatePartText`, `UpdatePartVisible`, `UpdatePartIcon` (void: the game gives no answer, a missing part is ignored)

Services: the `GameApi/Services` folder goes away (Leonardo, 2026-12-18). Each service becomes either a GameApi repository (a
game capability, no mod rule) or a split: the mechanism in a GameApi repository, the rule in a Mod service. One at a time, in
this order (smallest and safest first); Leonardo reviews each.

Rule for the splits: a hook runs on the game thread and must answer the game in that same call (the Commence button, a label,
a rune credit, the side menu's title). It cannot wait for the next mod tick, so the repository holds the hook and the Mod
service gives it the rule as a callback (or a value it keeps up to date), as `DownedRepository` + `ReviveGuardService` do.

| # | Service (lines) | Becomes | Rule that goes to the Mod |
|---|---|---|---|
| 1 | [x] `GameToastsService` (46) | `ToastRepository.UpdateToastShown(row, vanillaText, shown)`: the shared "turn a game toast off" (also used by #8) | "Memory fragment found" off after our match: `MatchModeModule.UpdateMemoryFragmentToast`, no service |
| 2 | [x] `UltrawideService` (47) | `DisplayRepository`: `IsFullWindowPictureOn()` (null = unknown bytes), `UpdateFullWindowPicture(on)` | Mod `UltrawideService`: the log / console lines both callers print (not in the plan: needed for the shared texts) |
| 3 | [x] `ItemDropService` (47) | `InventoryRepository.DropItems(Player, items)` -> `DroppedItems?` (null = no MapItemMan) | none (`BattleRoyaleLootModule` decides what drops) |
| 4 | [x] `MainMenuService` (113) | `MainMenuRepository`: `WatchMainMenuSteps()`, `TakeReturnToMainMenu()` | none |
| 5 | [x] `EnemyScalingService` (124) | `EnemyScalingRepository`: `GetEnemyHpPercent`, `UpdateEnemyHpPercent`, `RestoreVanillaEnemyScaling`; its finder uses the new `ParamRepository.FindParamIndex(row, matches)` overload | none (`BattleRoyaleDifficultyModule` picks the rate) |
| 6 | [x] `LoadoutNameDialog` (194) | `NameEntryRepository.OpenNameEntryBox(text, maxLength)` (its own public class: `TextInputRepository` is internal); its addresses moved to `Offsets` | Mod `LoadoutNameDialog`: the name-request flag, the toast, trim and valid-name check (same API, `LoadoutModule` unchanged) |
| 7 | [x] `ToastService` (206) | `ToastRepository`: `InstallToastHook`, `ShowToast(line)`, `UpdateWaitingToasts`; the row lookup shared with #1 and #8 | none |
| 8 | [x] `RivalHudService` (187) | `HudRepository`: `InstallHudHooks`, `UpdateHiddenPlayers(hide, handles, mapIds)` | `RivalHudModule.UpdateAllyMarkerToasts` (rows 6120 / 6130 through #1) |
| 9 | [x] `StatusScoreboardService` (184) | `StatusPageRepository`: `InstallStatusPageHooks`, `UpdateStatusRows`, `Describe`; model `StatusPageRow` (ready texts + `HideDetails`) | `ScoreboardModule` makes the texts ("kill" / "kills" ...) |
| 10 | [x] `GameThreadService` (271) | `GameThread` beside `Log` at the GameApi root; `Init` -> `InstallFrameHook` | none |
| 11 | [x] `HawkRideService` (354) | `HawkRideRepository`: `StartHawkRide(Player, s)`, `DropFromHawk`, `CancelHawkRide`, `UpdateHawkRides` | none (`BattleRoyaleRespawnModule` decides when) |
| 12 | [x] `RoundtableMenuTitleService` (118) | `SideMenuRepository.InstallSideMenuHooks(whatToShow)` (model `SideMenuText`); its addresses moved to `Offsets` (the duplicates now use `GameFunctions.SetPartText` / `FindWindowPart` / `ReleaseWindowPart`) | Mod `SideMenuTitleService`: `GetSideMenuText` from the flags, `UpdateLoadoutHeaders`, `UpdateReviewSummary` (model `LoadoutMenuHeader`) |
| 13 | [x] `RuneShareService` (197) | `RuneCreditRepository.InstallRuneCreditHooks(shouldPay)`: the killing blows seen, the death and message credits (models `RuneCredit`, `RuneCreditType`) | Mod `RuneShareService`: `UpdateKillRuneFilter`, who is paid (`ShouldPayRunes`), the [RUNES] logs |
| 14 | [x] `CommenceService` (419) + `CommenceLockService` (42) + `NumberOfPlayersLabelService` (224) | `ExpeditionMenuRepository`: `InstallCommencePress(whenPressed)`, `InstallCommenceLock(isLocked)`, `InstallMenuTexts(shownInstead, commenceLabel)`, `GetChosenCards`, `GetNumberOfPlayers`, `UpdateNumberOfPlayers` (model `ExpeditionMenu`); `TextRepository.IsTextLoaded` | Mod `CommenceService` (phases, requests, the dialog lines, label, lock) + `NumberOfPlayersService` (Solo / Duo / Trio texts, party size kept, report) |
| 15 | [x] `MenuService` (347) + `ScreenService` (201) | `UI/MenuHost` (`InstallMenus`, `UpdateMenus`) + `UI/ScreenHost` (`InstallScreens`); the player is held through `PlayerRepository.UpdateControlsEnabled(GetPlayer(0), ...)` | none (each menu's code is the Mod's) |
| 16 | [x] Delete `GameApi/Services` | the folder and the Mod's `global using Nightclash.GameApi.Services` are gone | |

Models left: none outside `UI/`.

UI models (`UI/`): the menu / HUD parts the services build on:
- [ ] `Screen`, `Menu`, `Part`, `Button`, `Icon`

Root:
- [ ] `GameModule`
- [ ] `Log`

Game plumbing (`Game/`): memory access and patching, never seen by the Mod. Light pass only (names, comments), no logic changes:
- [ ] `GameMemory`
- [ ] `CallSitePatcher`
- [ ] `DebugRegisters`, `BreakpointExceptionHandler`, `ThreadContext`
- [ ] `Native`
- [ ] `Offsets` (609 lines): names only where a name says nothing in game terms

## 3. Mod modules (the build compiles again)

The services split (section "Services", rows 1-16) already renamed its callers in the Mod; what is left is this list.
Rules: `Source/CODE_GUIDELINES.md`. No build by the agent (Leonardo's F5): find the old names with grep.

Every module: `LocalPlayer` -> `Player`, `session` variables -> `snapshot` while we are in the file. Every `EventFlagRepository.IsFlagOn` (now `bool?`) decides what "cannot read" means there (usually `== true` / `!= true`), and a `try`/`catch` that was only there for the flag exception goes.

- [x] Mod `ReviveGuardService`: the downed rules (blocked hits shorten the bleed-out, a missed hit is undone, a rival revive is put down again) and the per-down log; the BR combat module only calls `GuardDownedPlayer` and `StopGuarding`
- [x] `BattleRoyaleCombatModule` (rest): `LocalPlayer` -> `Player`; in `TrackHits`: `local.LastAttacker` is `ulong?` now, `local.ForgetLastAttacker()` -> `PlayerRepository.ClearLastAttacker`
- [x] `BattleRoyaleLootModule`: starting loadout through `LoadoutService.GetLoadout`; `SavedEquipment.IsTalisman/IsGoods/IsFlask/IsSystemGoods` -> the `InventoryItem` properties; `GetData`, `GetDataUnchecked`, `GetHandWeapons` -> `InventoryRepository.GetPlayerInventory`
- [x] `BattleRoyaleRespawnModule`: `local.Teleport`, `local.SetYaw` -> `UpdatePosition`, `UpdateFacingAngle`
- [x] `BattleRoyaleSpectateModule`: `local.Teleport`
- [x] `BattleRoyaleEndModule`, `BattleRoyaleModule`, `BattleRoyaleDifficultyModule`: `LocalPlayer`
- [x] `ArenaModule`: `local.Teleport`
- [x] `ArenaRoundModule`: `LocalPlayerData` + `IsSame` for the saved runes (use `Handle` + `WorldId`), `local.SetHealthPoints`, `local.GetUltimate`
- [x] `ArenaSpectateModule`: `local.Teleport`
- [x] `PvpModule`: `SetTeam` -> `UpdateTeamType`
- [x] `KillFeedModule`, `RivalHudModule`: `player.GetData()`
- [x] `ScoreboardModule`, `MatchmakingModule`, `CustomRoomModule`: `LocalPlayer`
- [x] `IslandMapService`: `local.GetMapLocation()` -> `Player.MapLocation`
- [x] `LoadoutRepository` (Mod): still `SavedEquipment` and `with`; rename to `Loadout` (later maybe `LoadoutFileRepository`)
- [x] `DeveloperConsole`: check every command against the new names

## 4. Build and test

- [x] Build (F5) and fix what the compiler finds
- [x] One smoke test in game covering the ported units (2026-12-18): solo loadouts (load, create, rename, delete, save), then 2
  instances (Arena 1v1 by queue and by custom room, Battle Royale to the deathmatch) and 4 instances (Arena Duo). Two bugs: Arena
  Duo never started when the party host did not own the queue lobby (fixed: the start goes through the host's member data), and a
  double death in Battle Royale (section 5)
- [ ] Weapon names: tables 11 / 426 come from the msgbnd file ids (the rule MEMORY_MAP §13 verified for menu texts); first read in game confirms them (with the `give` command, which does not exist yet)

## 5. Double death in Battle Royale (parked 2026-12-18)

**Bug (log 2026-12-18 17:57, instance 2):** HP hit 0 about 1.3 s before the game set the downed state. The death watchers (`IsDead` = HP 0
and not downed, held 0.8 s) took it for a death: the gear dropped, the kill feed said "killed"; the real death 6 s later dropped the same
weapon again. In a session HP 0 only downs a player and death comes when the bleed-out ends (MEMORY_MAP §6), but a fall into a death
zone kills at once with no down (`IsDirectDeath` in `c0000.hks`, `archive/research/M5-8-death.md`; Leonardo: a cliff jump is an instant death).
So "a death needs a down first" would miss falls: we want the game's own death signal instead of a timer.

**Candidates (already in our notes, to confirm):**
- The death handler `exe+0x5C2770`: builds the comeback and picks the "YOU DIED" text (MEMORY_MAP §17). It is the callback of the
  game's Lua event 4006 "death restart" (2026-12-19 Ghidra). If that event fires once per death of the local player whatever the cause,
  that is the signal. Best as a readable value it writes; a code detour otherwise (not a debug register: each apply costs 20-45 ms,
  `[PERF]` lines).
- ~~`exe+0x3D45A0(chr)`~~: not "is dead", it is the game's "no death" flag (MEMORY_MAP §17, 2026-12-19 Ghidra).
- `PlayerIns+0x1F4`: bit 0 is set by the death `exe+0x3CE6D0` (force death and a remote copy's death); do the down's bleed-out end and
  a fall go through it too? (bit 0x40 = respawn begun, about 4.5 s after death: too late for the drop.)

**Steps:**
- [x] `PlayerRepository.KillPlayer(Player)`: the game's force death, to cause an instant death on demand; console `kill [slot]`
- [ ] Leonardo: `kill` standing, `kill` while downed, `kill` in a 2-instance Battle Royale (one death, one drop at most, the respawn starts)
- [ ] Ghidra (headless, read-only): what `exe+0x5C2770` writes, whether the bleed-out end in `exe+0x674EB0` and a fall reach
  `exe+0x3CE6D0`; find which value flips once at every death and never during a down
- [ ] Dev-only console command `death_trace`, port of the Rust `game/deathtrace.rs`: one log line per change of HP, `+0x710`, `+0x1F4`,
  `+0x1F9` and the candidates found above
- [ ] Leonardo, 2 instances, Battle Royale (~10 min): a rival kills you (down, then bleed-out), jump off a cliff, die to an enemy, a
  deathmatch defeat; then send the two logs
- [ ] Add the signal to the GameApi (`Player` property filled by `PlayerRepository`); one Mod service owns "the local player died"; the four
  watchers (`BattleRoyaleLootModule`, `KillFeedModule`, `BattleRoyaleRespawnModule`, `BattleRoyaleEndModule`) use it instead of their
  own 0.8 s timers
- [ ] Re-test: the same four deaths, each logs one death and one drop at most

## Open points (decide when we get there)

- [ ] `UpdateLevel` calls two game functions without checking their first bytes (every other game function call does)
- [ ] `Stats.Flasks` exists but nothing fills it (no offset yet)
- [ ] `Stats.MarkerOwnerId`: keep or drop
- [ ] `GetCurrentLoadout` is written twice (`LoadoutModule` and `ArenaLoadoutModule`): one place
- [ ] `PublishMenuTitles` / `PublishReviewSummary` names (`SetMenuTitles`?)
- [ ] An `IModule { Update(GameSnapshot) }` interface once the build compiles (REFACTOR_PLAN §2.2)
- [ ] God mode: a `PlayerService` method + the `god 1|0` console command
- [ ] `CSHARP_PORT.md` §1 still describes the old model rule
- [ ] The "first bytes match game 1.03.3?" check is copied in ~7 files (Inventory, Downed, Respawn, GameLobby, Menu...): one helper in `Game/` (e.g. `GameMemory.HasExpectedBytes`) when we get to `Game/`
- [ ] `LoadoutFile` (Mod) is still an inline `record` (CODE_GUIDELINES rule 7: traditional class form)
- [ ] `PlayerRepository.UpdateRunes` was added in step 3 for the Arena clock (the rune counter shows the round's seconds): not part of the reviewed API yet, review it
- [ ] `BattleRoyaleLootModule.GiveStartingLoadoutBack` removes dropped talismans by their list position used as the game's inventory index (as before the rework); the 2026-12-18 test had no talisman, so watch it in the next Battle Royale test with talismans
- [ ] `EventFlagRepository.UpdateFlag` reads the byte, changes one bit and writes it back: a change the game makes to another flag of the same byte in between is lost (rare; the Rust build did the same)
